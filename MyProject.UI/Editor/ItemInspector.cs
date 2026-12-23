using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.Engine.Gizmo;
using MyProject.UI.Controls;
using MyProject.UI.Presets;
using MyProject.UI.Theme;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// UiText.T("insp.params") sekmesi: seçili efekt öğesinin ortak ayarları + ParamPanel (parametreler ve zarf), üç kart olarak.
    /// İş mantığı yok: her değişiklik bir EditorSession komutu (setParam / setItem).
    ///
    /// GERİ BESLEME DÖNGÜSÜ: kendi komutumuz Session.Changed'i tetikler; o da paneli yeniden kurarsa sürüklenen kaydırıcı
    /// elimizden kayar. Bu yüzden komut çalışırken (_executing) belge değişimi YOK sayılır; panel yalnız seçim değişince,
    /// geri al/yinele ya da öğe başka yoldan değişince (değerler panelinkinden farklıysa) yeniden kurulur.
    ///
    /// SEKMELER (G98 Aşama 2): Ayarlar (güç, görünürlük, efektin ayarları, düğmeler, kapalı "Gelişmiş") · Zaman (başlangıç, süre, zarf) · Müzik · Bölge (maske).
    /// Bölümler kalıcıdır (seçim değişince yeniden yaratılmaz) → açık/kapalı durumları oturum boyunca korunur. Yükseklikleri içerikten hesaplanır (LayoutCards).
    ///
    /// G38: sayı alanları ScrubSlider (UiText.T("insp.start"), UiText.T("insp.strength"), "Görünürlük %" — görünürlük 0–100 gösterilir, belgeye 0–1 yazılır);
    /// tohum, karışım modu ve etiket "Gelişmiş" bölümünde (varsayılan kapalı). Parametre satırlarındaki "Göster" (▷) ParamSweep'i
    /// çalıştırır: belgeye dokunmadan yalnız önizlemede değeri gezdirir.
    ///
    /// G70: her sayı satırında (parametreler, Güç, Görünürlük) ◀ ◆ ▶ (KeyframeRow); anahtarlı satır oynatma çizgisindeki değeri gösterir ve
    /// kaydırıcı oradaki anahtarı günceller / ekler (PropertyEdit kuralı). UiText.T("insp.strength") kaydırıcısının üst sınırı efektin intensityMax'ıdır.
    /// Ortak ayarlarda UiText.T("common.duration") + "Sona kadar", ayrı "Maske" kartı (MaskCard), klip efektinde UiText.T("insp.backToClip").
    /// </summary>
    public class ItemInspector : UserControl, ITabbedInspector
    {
        private const double ValueTolerance = 0.0001;
        private const double MixTolerance = 0.0051;   // görünürlük % tamsayı gösterilir: belgede 0,855 → satırda 86 (yuvarlama farkı ≤ 0,005 sayılmaz)
        private const double PercentScale = 100.0;
        private const int StartSoftRangeMs = 60000;   // video yokken UiText.T("insp.start") sürükleme ölçeği
        public static string EyedropperText { get { return UiText.T("insp.eyedropper"); } }
        public static string EyedropperActiveText { get { return UiText.T("insp.eyedropperActive"); } }
        public static string EyedropperHintText { get { return UiText.T("insp.eyedropperHint"); } }
        public static string KeyDefaultHint { get { return UiText.T("insp.keyDefaultHint"); } }

        private readonly Label _emptyLabel = new Label();
        private readonly Panel _content = new Panel();
        private readonly InspectorHeader _header = new InspectorHeader();
        private readonly Label _warning = new Label();
        private readonly ReachNote _reach = new ReachNote { Dock = DockStyle.Top, Visible = false };   // G96: "Altındakileri etkiler: …"
        private readonly Panel _scroll = new SmoothScrollPanel();   // G98: ince kaydırma tutamağı
        private readonly Panel _buttons = new Panel();
        private readonly ParamPanel _panel = new ParamPanel();
        private readonly ScrubSlider _start = new ScrubSlider();
        private readonly ScrubSlider _intensity = new ScrubSlider();
        private readonly ScrubSlider _mix = new ScrubSlider();
        private readonly Label _mixHint = new Label();
        // G70: keyframe satırları, Güç ipucu, süre, maske
        private KeyframeRow _intensityRow, _mixRow;
        private readonly Label _intensityHint = new Label();
        private readonly ScrubSlider _duration = new ScrubSlider();
        private readonly ToggleSwitch _untilEnd = new ToggleSwitch { Text = "" };
        private Control _durationRow, _untilEndRow;
        private readonly MaskCard _maskCard = new MaskCard();
        private readonly Timer _headTimer = new Timer { Interval = 80 };
        private Action<long> _seekMs = ms => { };
        private long _lastHead = long.MinValue;
        private string _gesture;
        private int _gestureCounter;
        private bool _intensityHintOn;
        private bool _maskShown;
        private bool _clipBackOnly;   // klip efekti (renk anahtarı değil): yalnız UiText.T("insp.backToClip") görünür
        private readonly ScrubSlider _seed = new ScrubSlider();
        private readonly IconButton _newSeed = new IconButton();
        private Control _seedRow;
        private ParamSweep _sweep;
        private readonly RoundInputBox _label = new RoundInputBox();
        private readonly RoundButton _savePreset = new RoundButton();
        private readonly RoundButton _defaults = new RoundButton();
        private readonly Label _noParams = new Label();
        private readonly ToolTip _tips = new ToolTip();

        // G57-B: karışım modu (Karışım/Görünürlük satırının altında), hazır stiller şeridi ve metinli "Rastgele" düğmesi (ParamPanel'e dokunmadan, burada)
        private readonly RoundComboBox _blendBox = new RoundComboBox();
        private readonly StyleStrip _strip = new StyleStrip { Compact = true };
        private readonly RoundButton _random = new RoundButton { Text = UiText.T("insp.random"), Kind = ButtonKind.Secondary };
        private readonly CardPanel _stylesCard = new CardPanel();
        private readonly Panel _stylesHost = new Panel();
        private int _diceSeed;
        private bool _stylesShown, _hasDice;
        private long _playhead;
        private Func<long> _playheadMs = () => 0;

        private readonly CardPanel _commonCard = new CardPanel();
        private readonly CardPanel _paramsCard = new CardPanel();
        private readonly CardPanel _envelopeCard;
        // Bölümlerin satırları (görsel sırayla)
        private readonly List<Control> _commonItems = new List<Control>(), _timeItems = new List<Control>(), _advancedItems = new List<Control>();
        private readonly CardPanel _timeCard = new CardPanel(), _advancedCard = new CardPanel();
        private readonly Panel _commonHost = new Panel(), _timeHost = new Panel(), _advancedHost = new Panel();
        private readonly Panel _paramsHost = new Panel();
        private readonly Panel _envelopeHost = new Panel();
        // G60 modülatör: UiText.T("insp.linkMusic") kısayolu + "Modülasyon" kartı (her sayı için yazılı "Bağla ▾")
        private readonly Panel _musicHost = new Panel();
        private readonly RoundButton _musicButton = new RoundButton { Text = UiText.T("insp.linkMusic"), Kind = ButtonKind.Secondary };
        private readonly CardPanel _modCard = new CardPanel();
        private readonly Panel _modHost = new Panel();
        // G63: renk anahtarı (colorkey) öğesi seçiliyken parametrelerin üstünde: Damlalık, Otomatik renk, klip ayarlarına dönüş
        private readonly Panel _keyHost = new Panel();
        private readonly TableLayoutPanel _keyRow = new TableLayoutPanel();
        private readonly RoundButton _eyedropper = new RoundButton { Text = EyedropperText, Kind = ButtonKind.Secondary };
        private readonly RoundButton _autoColor = new RoundButton { Text = UiText.T("insp.autoColor"), Kind = ButtonKind.Secondary };
        private readonly RoundButton _keyBack = new RoundButton { Text = UiText.T("insp.backToClip"), Kind = ButtonKind.Secondary };
        private readonly Label _keyHint = new Label();
        private bool _keyShown;
        private readonly ModulationSection _modSection = new ModulationSection();

        // G98 Aşama 2: sekmeler
        public const string TabSettings = "ayarlar", TabTime = "zaman", TabMusic = "muzik", TabRegion = "bolge";
        private readonly InspectorTabs _tabs = new InspectorTabs(UiText.T("insp.tabsName"));

        private sealed class Page
        {
            public Control Host;
            public string Tab;
            public Func<bool> Shown;
            public Func<int> Height;    // null = yüksekliğini kendi belirler
        }

        private readonly List<Page> _pages = new List<Page>();   // görsel sırayla

        private EditorSession _session;
        private IEffectSource _effects;
        private IEditorLibrary _library;
        private Action<string, bool> _report;
        private string _itemId;
        private string _titleText = string.Empty;
        private JObject _lastValues;   // panelin bildiği son değerler (hangi parametrenin değiştiğini bulmak için)
        private bool _executing;
        private bool _loading;
        private int _rebinds;
        // Control.Visible üst kontrol gizliyken false döner; düzen hesabı kendi bayraklarını kullanır
        private bool _canSavePreset;
        private bool _mixHintOn;
        private bool _noParamsOn;
        private bool _paramsShown = true;

        public ItemInspector()
        {
            BackColor = UiTheme.Surface;   // sağ kartın yüzeyi (G98)
            UiTheme.Apply(this);
            HoverWheel.Register(this);   // imleç inspector'ın üstündeyken tekerlek, odak başka yerde (ör. zaman çizgisi) olsa da kartları kaydırır

            _emptyLabel.Text = UiText.T("insp.pickEffect");
            _emptyLabel.Dock = DockStyle.Fill;
            _emptyLabel.ForeColor = UiTheme.MutedText;
            _emptyLabel.Padding = new Padding(UiTheme.Space2);

            _header.Dock = DockStyle.Top;

            _warning.Dock = DockStyle.Top;
            _warning.ForeColor = UiTheme.Danger;
            _warning.Height = UiTheme.ControlHeight * 3;
            _warning.Padding = new Padding(0, UiTheme.Space1, 0, UiTheme.Space1);
            _warning.Visible = false;

            _start.Label = UiText.T("insp.start");
            _start.Description = UiText.T("insp.startTip");
            _start.Minimum = 0;
            _start.Maximum = int.MaxValue;
            _start.SoftMaximum = StartSoftRangeMs;
            _start.IsInteger = true;
            _start.Step = 10;
            _start.Unit = "ms";
            _duration.Label = UiText.T("common.duration");
            _duration.Description = UiText.T("insp.durationTip");
            _duration.Minimum = 1;
            _duration.Maximum = MaxDurationMs;
            _duration.SoftMaximum = DurationSoftMaxMs;
            _duration.IsInteger = true;
            _duration.Step = 100;
            _duration.Unit = "ms";
            _duration.Value = 1000;
            _untilEnd.AccessibleName = UntilEndText;
            _intensity.Label = UiText.T("insp.strength");
            _intensity.Description = UiText.T("insp.strengthTip");
            _intensity.Decimals = 2;
            _intensity.Step = 0.05;
            _intensity.Minimum = 0;
            _intensity.Maximum = 4;
            _intensity.DefaultValue = 1;
            _intensity.Percent = true;   // 1 = %100, çizgide çentikle işaretli
            _intensity.Mark = 1;
            _mix.Label = UiText.T("insp.visibility");
            _mix.Description = UiText.T("insp.visibilityTip");
            _mix.Decimals = 0;
            _mix.Step = 5;
            _mix.Minimum = 0;
            _mix.Maximum = PercentScale;
            _mix.DefaultValue = PercentScale;
            _mix.Unit = "%";
            _seed.Label = UiText.T("common.seed");
            _seed.Description = UiText.T("insp.seedTip");
            _seed.Minimum = 1;
            _seed.Maximum = 16777215;
            _seed.SoftMaximum = 1000;
            _seed.IsInteger = true;
            _seed.DefaultValue = 1;
            _newSeed.Small = true;
            _newSeed.Glyph = IconGlyphs.Dice;
            _newSeed.ToolTipText = UiText.T("insp.newSeedTip");
            _newSeed.TabStop = false;
            _savePreset.Text = UiText.T("insp.savePreset");
            _savePreset.Kind = ButtonKind.Secondary;   // ekranda tek mavi düğme: Dışa aktar
            _defaults.Text = UiText.T("insp.defaults");
            _defaults.Kind = ButtonKind.Secondary;
            _label.AccessibleName = UiText.T("insp.label");
            _label.MaxLength = 100;
            _tips.SetToolTip(_savePreset, UiTerms.PresetVsComboItemTip);
            _tips.SetToolTip(_defaults, UiText.T("insp.defaultsTip"));

            // Parametre paneli kart içinde durur: kendi içinde kaydırmaz, yüksekliğini içeriğe eşitler; zarf kartı ayrı kart olur
            _panel.EnvelopeExternal = true;
            _panel.FitToContent = true;
            _panel.SweepButtons = true;
            _panel.ShowKeyframes = true;   // G70
            _panel.Dock = DockStyle.Top;
            _envelopeCard = _panel.EnvelopeCard;

            BuildCommonCard();

            _noParams.Text = UiText.T("insp.noParams");
            _noParams.ForeColor = UiTheme.MutedText;
            _noParams.Dock = DockStyle.Top;
            _noParams.Height = UiTheme.ControlHeight;
            _noParams.TextAlign = ContentAlignment.MiddleLeft;
            _noParams.Visible = false;
            _paramsCard.HeaderText = UiText.T("insp.params");
            _paramsCard.ShowHeader = false;
            _paramsCard.Controls.Add(_noParams);
            _paramsCard.Controls.Add(_panel);

            _envelopeCard.HeaderText = UiText.T("insp.envelope");
            _envelopeCard.Collapsible = true;
            _modCard.HeaderText = UiText.T("common.modulationMusic");
            _modCard.Controls.Add(_modSection);
            _musicButton.Dock = DockStyle.Fill;
            _musicHost.Padding = new Padding(0, 0, 0, UiTheme.Space2);
            _musicHost.Height = UiTheme.ControlHeight + UiTheme.Space2;
            _musicHost.Controls.Add(_musicButton);
            _tips.SetToolTip(_musicButton, UiText.T("insp.musicTip"));
            BuildStylesCard();
            BuildKeyHost();
            WrapCard(_commonHost, _commonCard);
            WrapCard(_paramsHost, _paramsCard);
            WrapCard(_advancedHost, _advancedCard);
            WrapCard(_timeHost, _timeCard);
            WrapCard(_envelopeHost, _envelopeCard);
            WrapCard(_modHost, _modCard);
            WrapCard(_stylesHost, _stylesCard);
            _buttons.Padding = new Padding(0, UiTheme.Space1, 0, UiTheme.Space2);
            foreach (RoundButton b in new[] { _random, _defaults, _savePreset }) _buttons.Controls.Add(b);
            _buttons.Resize += (s, e) => LayoutButtons();

            AddPage(null, _keyHost, () => _keyShown || _clipBackOnly, null);   // her sekmenin en üstünde: Damlalık / Otomatik renk / klibe dönüş
            AddPage(TabSettings, _stylesHost, () => _paramsShown && _stylesShown, () => CardHeight(_stylesCard, _strip.HeightForWidth(Math.Max(1, _stylesCard.Width - _stylesCard.Padding.Horizontal))));
            AddPage(TabSettings, _commonHost, () => true, () => CardHeight(_commonCard, RowsHeight(_commonItems)));
            AddPage(TabSettings, _paramsHost, () => _paramsShown, () => CardHeight(_paramsCard, _panel.ParamsHeight + (_noParamsOn ? _noParams.Height : 0)));
            AddPage(TabSettings, _buttons, () => _paramsShown, null);
            AddPage(TabSettings, _advancedHost, () => true, () => CardHeight(_advancedCard, RowsHeight(_advancedItems)));
            AddPage(TabTime, _timeHost, () => !_isGenerator, () => CardHeight(_timeCard, RowsHeight(_timeItems)));
            AddPage(TabTime, _envelopeHost, () => EnvelopeCardShown, () => CardHeight(_envelopeCard, _panel.EnvelopeCardHeight - _envelopeCard.Padding.Vertical));
            AddPage(TabMusic, _musicHost, () => _paramsShown, null);
            AddPage(TabMusic, _modHost, () => _paramsShown, () => CardHeight(_modCard, _modSection.Height));
            AddPage(TabRegion, _maskCard, () => _maskShown, null);
            // Dock = Top: SON eklenen en üstte → görsel sıranın tersiyle ekle
            for (int i = _pages.Count - 1; i >= 0; i--) _scroll.Controls.Add(_pages[i].Host);
            _scroll.Dock = DockStyle.Fill;
            _scroll.AutoScroll = true;

            // Dock sırası: Fill önce, kenarlar sonra (son eklenen en üstte)
            _content.Dock = DockStyle.Fill;
            _content.Controls.Add(_scroll);
            _content.Controls.Add(_warning);
            _content.Controls.Add(_reach);
            _content.Controls.Add(_tabs.Host);
            _content.Controls.Add(_header);
            Controls.Add(_content);
            Controls.Add(_emptyLabel);
            Padding = new Padding(UiTheme.Space2, UiTheme.Space1, UiTheme.Space1, 0);
            _tabs.Changed += (s, e) => { StopSweep(); ScrollToTop(); UpdateReach(); LayoutCards(); };

            _panel.ValuesChanged += OnPanelValuesChanged;
            _panel.ContentHeightChanged += (s, e) => LayoutCards();
            // Bölüm açılırken CardPanel çocukları "daraltmadan önceki" görünürlüğe döndürür; o sırada değişen satırları yeniden eşle
            _advancedCard.CollapsedChanged += (s, e) => { ApplyGeneratorRows(); LayoutCards(); };
            _envelopeCard.CollapsedChanged += (s, e) => LayoutCards();
            _modSection.ContentHeightChanged += (s, e) => LayoutCards();
            _maskCard.SizeChanged += (s, e) => LayoutCards();
            _musicButton.Click += (s, e) => ConnectToMusic();
            _start.ValueChanged += (s, e) => SendCommon("startMs", (long)_start.Value);
            _intensity.ValueChanged += (s, e) => SendAnimatable("intensity", _intensity.Value);
            _mix.ValueChanged += (s, e) => SendAnimatable("mix", _mix.Value / PercentScale);
            _duration.ValueChanged += (s, e) => SendDuration();
            _untilEnd.CheckedChanged += (s, e) => SendUntilEnd();
            foreach (ScrubSlider c in new[] { _intensity, _mix, _duration })
            {
                c.InteractionStarted += (s, e) => { _gesture = NewGesture(); };
                c.ValueCommitted += (s, e) => { _gesture = null; };
            }
            _intensityRow.KeyButton.Click += (s, e) => ToggleKey("intensity");
            _intensityRow.ClearKeysRequested += (s, e) => ClearKeys("intensity");
            _intensityRow.PrevButton.Click += (s, e) => GoToKey("intensity", false);
            _intensityRow.NextButton.Click += (s, e) => GoToKey("intensity", true);
            _mixRow.KeyButton.Click += (s, e) => ToggleKey("mix");
            _mixRow.ClearKeysRequested += (s, e) => ClearKeys("mix");
            _mixRow.PrevButton.Click += (s, e) => GoToKey("mix", false);
            _mixRow.NextButton.Click += (s, e) => GoToKey("mix", true);
            _panel.ValueStarted += (s, e) => { _gesture = NewGesture(); };
            _panel.ValueCommitted += (s, e) => { _gesture = null; };
            _panel.ClearKeysRequested += name => ClearKeys("params." + name);
            _panel.KeyRequested += (s, e) =>
            {
                if (e.Direction == 0) ToggleKey("params." + e.ParamName); else GoToKey("params." + e.ParamName, e.Direction > 0);
            };
            _headTimer.Tick += (s, e) => OnPlayheadChanged();
            _seed.ValueChanged += (s, e) => SendCommon("seed", (int)_seed.Value);
            _newSeed.Click += (s, e) => _seed.Value = NewSeed();
            _blendBox.SelectedIndexChanged += (s, e) => { if (!_loading && _blendBox.SelectedIndex >= 0) SendCommon("blend", _blendBox.SelectedIndex == 0 ? "default" : BlendModes.Names[_blendBox.SelectedIndex - 1]); };
            _strip.StyleRequested += (s, e) => RunStyleCommand("applyStyle", new JObject { ["id"] = _itemId, ["style"] = e.StyleName });
            _random.Click += (s, e) => RunStyleCommand("randomizeParams", new JObject { ["id"] = _itemId, ["seed"] = ++_diceSeed });
            _panel.SweepRequested += OnSweepRequested;
            _panel.UserInteraction += (s, e) => StopSweep();
            foreach (ScrubSlider c in new[] { _start, _duration, _intensity, _mix, _seed }) c.InteractionStarted += (s, e) => StopSweep();
            _label.InnerTextBox.Validated += (s, e) => SendLabel();
            _label.InnerTextBox.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SendLabel(); } };
            _defaults.Click += (s, e) => ResetDefaults();
            _savePreset.Click += (s, e) => SavePreset();

            ShowEmpty();
        }

        /// <summary>G63: Damlalık + Otomatik renk (yan yana), ipucu satırı, UiText.T("insp.backToClip"). Dock = Top: son eklenen en üstte.</summary>
        private void BuildKeyHost()
        {
            _keyHost.Dock = DockStyle.Top;
            _keyHost.Padding = new Padding(0, 0, 0, UiTheme.Space2);
            _keyBack.Dock = DockStyle.Top;
            _keyBack.Height = UiTheme.ControlHeight;
            _keyHint.Dock = DockStyle.Top;
            _keyHint.Height = UiTheme.ControlHeight * 2;
            _keyHint.ForeColor = UiTheme.MutedText;
            _keyHint.Padding = new Padding(0, UiTheme.Space1, 0, UiTheme.Space1);
            _keyHint.Text = KeyDefaultHint;
            _keyRow.Dock = DockStyle.Top;
            _keyRow.Height = UiTheme.ControlHeight;
            _keyRow.ColumnCount = 2;
            _keyRow.RowCount = 1;
            _keyRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            _keyRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            _eyedropper.Dock = DockStyle.Fill;
            _autoColor.Dock = DockStyle.Fill;
            _eyedropper.Margin = new Padding(0, 0, UiTheme.Space1, 0);
            _autoColor.Margin = new Padding(UiTheme.Space1, 0, 0, 0);
            _keyRow.Controls.Add(_eyedropper, 0, 0);
            _keyRow.Controls.Add(_autoColor, 1, 0);
            _keyHost.Height = UiTheme.ControlHeight * 4 + UiTheme.Space2;
            _keyHost.Controls.Add(_keyBack);
            _keyHost.Controls.Add(_keyHint);
            _keyHost.Controls.Add(_keyRow);
            _keyHost.Visible = false;
            _tips.SetToolTip(_eyedropper, UiText.T("insp.eyedropperTip"));
            _tips.SetToolTip(_autoColor, UiText.T("insp.autoColorTip"));
            _tips.SetToolTip(_keyBack, UiText.T("insp.backTip"));
            _eyedropper.Click += (s, e) => { var h = EyedropperRequested; if (h != null && _itemId != null) h(_itemId); };
            _autoColor.Click += (s, e) => { var h = AutoKeyColorRequested; if (h != null && _itemId != null) h(_itemId); };
            _keyBack.Click += (s, e) => { var h = BackToClipRequested; if (h != null && _itemId != null) h(_itemId); };
        }

        /// <summary>
        /// Üstteki satır: renk anahtarında Damlalık + Otomatik renk + ipucu + dönüş; başka bir KLİP efektinde yalnız UiText.T("insp.backToClip")
        /// (G70: zaman çizgisi klip efektini seçemediği için klip ayarlarına buradan dönülür); diğerlerinde gizli.
        /// </summary>
        private void ApplyKeyHost()
        {
            _keyRow.Visible = _keyShown;
            _keyHint.Visible = _keyShown;
            _keyHost.Height = (_keyShown ? UiTheme.ControlHeight * 4 : UiTheme.ControlHeight) + UiTheme.Space2;
            _keyHost.Visible = _keyShown || _clipBackOnly;
            DockOrder.Keep(_keyHost, new Control[] { _keyRow, _keyHint, _keyBack });
        }

        // G59-b: üretici öğesinde başlangıç, karışım modu ve zarf anlamsız (süre ve karışım KLİBİN alanları): gizlenir
        private bool _isGenerator;
        private Control _startRow, _blendRow;

        /// <summary>G59-b: UiText.T("insp.start") satırı gösteriliyor mu (üretici öğesinde hayır).</summary>
        public bool StartRowShown { get { return !_isGenerator; } }
        /// <summary>G59-b: UiText.T("common.blendMode") satırı gösteriliyor mu (üretici öğesinde hayır).</summary>
        public bool BlendRowShown { get { return !_isGenerator; } }
        /// <summary>G59-b: UiText.T("insp.envelope") kartı gösteriliyor mu (üretici öğesinde hayır).</summary>
        public bool EnvelopeCardShown { get { return _paramsShown && !_isGenerator; } }
        /// <summary>Test/tanı: gizlenen satırların denetimleri.</summary>
        public Control StartRow { get { return _startRow; } }
        public Control BlendRow { get { return _blendRow; } }
        public Panel EnvelopeHost { get { return _envelopeHost; } }

        private void ApplyGeneratorRows()
        {
            _startRow.Visible = _durationRow.Visible = _untilEndRow.Visible = !_isGenerator;
            if (!_advancedCard.Collapsed) _blendRow.Visible = !_isGenerator;
        }

        /// <summary>G63: renk anahtarı kartı görünür mü (seçili öğe colorkey ise).</summary>
        public bool KeyCardShown { get { return _keyShown; } }
        public RoundButton EyedropperButton { get { return _eyedropper; } }
        public RoundButton AutoColorButton { get { return _autoColor; } }
        public RoundButton BackToClipButton { get { return _keyBack; } }
        public string KeyHintText { get { return _keyShown ? _keyHint.Text : null; } }
        /// <summary>G63: Damlalık düğmesine basıldı (efekt öğesi kimliği); EditorForm önizleme kipini açar.</summary>
        public event Action<string> EyedropperRequested;
        /// <summary>G63: UiText.T("insp.autoColor") (efekt öğesi kimliği); EditorForm kenardan rengi bulup setParam gönderir.</summary>
        public event Action<string> AutoKeyColorRequested;
        /// <summary>G63: UiText.T("insp.backToClip") (efekt öğesi kimliği).</summary>
        public event Action<string> BackToClipRequested;

        /// <summary>G63: EditorForm damlalığı açınca/kapatınca düğme metni ve ipucu (hint null = varsayılan).</summary>
        public void SetEyedropperActive(bool active, string hint = null)
        {
            _eyedropper.Text = active ? EyedropperActiveText : EyedropperText;
            _keyHint.Text = hint ?? (active ? EyedropperHintText : KeyDefaultHint);
        }

        // ---------------------------------------------------------------- Dış yüz (form + sandbox)

        /// <summary>Başlıktaki metin: "Flaş · Efekt · 8,00 – 9,00 sn". İç kimlik (fx_2) kullanıcıya gösterilmez (G98).</summary>
        public string TitleText { get { return _titleText; } }
        /// <summary>G64: başlıktaki maliyet rozetinin dikdörtgeni (ölçülmediyse boş) ve ms değeri (-1 = yok). Test/tanı için.</summary>
        /// <summary>Efektin küçük resmini veren işlev (form verir: kütüphane kartının resmi).</summary>
        public Func<string, Bitmap> ThumbOf { get; set; }
        internal InspectorHeader Header { get { return _header; } }
        internal StyleStrip StyleStrip { get { return _strip; } }
        public Rectangle HeaderBadgeRect { get { return _header.BadgeRect; } }
        public double HeaderCostMs { get { return _header.CostMs; } }
        public Control HeaderControl { get { return _header; } }
        public string WarningText { get { return _warning.Visible ? _warning.Text : null; } }
        public string EmptyText { get { return _emptyLabel.Visible ? _emptyLabel.Text : null; } }
        public ParamPanel ParamPanel { get { return _panel; } }
        public string ItemId { get { return _itemId; } }
        /// <summary>Panelin baştan kurulma sayısı (geri besleme döngüsü testi için).</summary>
        public int RebindCount { get { return _rebinds; } }
        public ScrubSlider StartBox { get { return _start; } }
        /// <summary>G57-B: UiText.T("common.blendMode") kutusu (0 = Efektin kendi, 1..8 = BlendModes.Names).</summary>
        public RoundComboBox BlendBox { get { return _blendBox; } }
        /// <summary>G57-B: UiText.T("common.readyStyles") kartının stil kartları (efektin stili yoksa boş).</summary>
        public IList<Control> StyleCards { get { var l = new List<Control>(); foreach (StyleCard c in _strip.Cards) l.Add(c); return l; } }
        /// <summary>G57-B: metinli UiText.T("insp.random") düğmesi.</summary>
        public RoundButton RandomButton { get { return _random; } }
        /// <summary>G57-B: UiText.T("common.readyStyles") kartı görünüyor mu?</summary>
        public bool StylesShown { get { return _stylesShown; } }
        public CardPanel StylesCard { get { return _stylesCard; } }
        /// <summary>UiText.T("insp.strength") (belgede intensity).</summary>
        public ScrubSlider IntensityBox { get { return _intensity; } }
        /// <summary>"Görünürlük %" (0–100 gösterilir; belgede mix = değer / 100).</summary>
        public ScrubSlider MixBox { get { return _mix; } }
        public ScrubSlider SeedBox { get { return _seed; } }
        // ---- G70
        /// <summary>G70: "Süre (ms)" (efektin toplam süresi; "Sona kadar" açıkken pasif).</summary>
        public ScrubSlider DurationBox { get { return _duration; } }
        /// <summary>G70: "Sona kadar" anahtarı (belgede untilEnd).</summary>
        public ToggleSwitch UntilEndSwitch { get { return _untilEnd; } }
        /// <summary>G70: UiText.T("insp.strength") satırının ipucu (üst sınır 4'ten küçükse); görünmüyorsa null.</summary>
        public string IntensityHintText { get { return _intensityHintOn ? _intensityHint.Text : null; } }
        /// <summary>G70: Güç ve Görünürlük satırlarının ◀ ◆ ▶ düğmeleri.</summary>
        public EditStripButton IntensityKeyButton { get { return _intensityRow.KeyButton; } }
        public EditStripButton IntensityPrevKeyButton { get { return _intensityRow.PrevButton; } }
        public EditStripButton IntensityNextKeyButton { get { return _intensityRow.NextButton; } }
        public EditStripButton MixKeyButton { get { return _mixRow.KeyButton; } }
        public string IntensityKeyStatus { get { return _intensityRow.StatusText; } }
        /// <summary>G70: efekt maskesi kartı (üretici öğesinde gizli).</summary>
        public MaskCard Mask { get { return _maskCard; } }
        public bool MaskCardShown { get { return _maskShown; } }
        /// <summary>G70: UiText.T("insp.backToClip") satırı görünüyor mu (klip efekti ya da renk anahtarı).</summary>
        public bool ClipBackShown { get { return _clipBackOnly || _keyShown; } }
        public RoundInputBox LabelBox { get { return _label; } }
        public RoundButton DefaultsButton { get { return _defaults; } }
        public RoundButton SavePresetButton { get { return _savePreset; } }
        public IconButton NewSeedButton { get { return _newSeed; } }
        /// <summary>UiText.T("params.advanced") bölümü (tohum) açık mı? Varsayılan kapalı.</summary>
        public bool AdvancedExpanded { get { return !_advancedCard.Collapsed; } set { _advancedCard.Collapsed = !value; } }
        public CardPanel AdvancedCard { get { return _advancedCard; } }
        /// <summary>Zaman sekmesinin satırları (başlangıç, süre, sona kadar).</summary>
        public CardPanel TimeCard { get { return _timeCard; } }

        // ---- G98 Aşama 2: sekmeler
        public SegmentedTabs TabBar { get { return _tabs.Bar; } }
        public bool SelectTab(string key) { return _tabs.Select(key); }
        /// <summary>Açık sekmenin anahtarı (TabSettings, TabTime, TabMusic, TabRegion).</summary>
        public string CurrentTab { get { return _tabs.Current; } }
        public int TabIndexOf(Control c)
        {
            for (; c != null; c = c.Parent)
                foreach (Page p in _pages) if (ReferenceEquals(p.Host, c)) return _tabs.IndexOf(p.Tab);
            return -1;
        }
        /// <summary>"Göster" süpürmesi (AttachPreview çağrılmadıysa null).</summary>
        public ParamSweep Sweep { get { return _sweep; } }
        public CardPanel CommonCard { get { return _commonCard; } }
        public CardPanel ParametersCard { get { return _paramsCard; } }
        public CardPanel EnvelopeCard { get { return _envelopeCard; } }

        /// <summary>Karışım 0 iken görünen ipucu satırı görünüyor mu (test).</summary>
        public bool MixHintVisible { get { return _mixHintOn; } }

        /// <summary>Otomatik keyframe açık mı (EditorForm verir; verilmezse kapalı).</summary>
        public Func<bool> AutoKeyframe;

        /// <summary>Preset kaydedilince (ad, başarılı mı): form preset listesini yeniler.</summary>
        public event EventHandler PresetSaved;

        /// <summary>Ad sorusu; null dönerse vazgeçildi. Varsayılan: küçük diyalog (sandbox değiştirir).</summary>
        public Func<string, string> AskName;

        public void Attach(EditorSession session, IEffectSource effects, IEditorLibrary library, Action<string, bool> report)
        {
            _session = session;
            _effects = effects;
            _library = library;
            _report = report;
            _canSavePreset = library != null;
            LayoutButtons();
            if (AskName == null) AskName = AskNameDialog;
            // G70: tuval denetleyicisi formdan istenir (maske kartı "Maskeyi tuvalde düzenle" için)
            _maskCard.Attach(session, effects, () => _playheadMs(), ms => _seekMs(ms), () => AutoKeyframe != null && AutoKeyframe(),
                () => { var f = FindForm() as EditorForm; return f != null ? f.Gizmo : null; }, Report);
        }

        /// <summary>
        /// "Göster" süpürmesi için önizleme bağlantısı (EditorForm verir): oynatıcı, oynatma kafası (ms) ve kafayı taşıma.
        /// Verilmezse Göster düğmeleri bir şey yapmaz.
        /// </summary>
        public void AttachPreview(PreviewPlayer player, Func<long> playheadMs, Action<long> seekMs)
        {
            _playheadMs = playheadMs ?? (() => 0);
            _seekMs = seekMs ?? (ms => { });
            _headTimer.Enabled = playheadMs != null;   // G70: anahtarlı satırlar oynatma çizgisini izler
            if (_sweep != null) { _sweep.Stop(); _sweep.Dispose(); _sweep = null; }
            if (player == null || _session == null) return;
            _sweep = new ParamSweep(_session, player, playheadMs, seekMs);
            _sweep.Stopped += (s, e) => { foreach (string n in _panel.FloatParamNames) _panel.SetSweepVisual(n, false, double.NaN); };
        }

        /// <summary>Süren "Göster"i durdurur (Esc, seçim değişimi, kullanıcı satıra dokununca). Sürmüyorsa false.</summary>
        public bool StopSweep()
        {
            return _sweep != null && _sweep.Stop();
        }

        private void OnSweepRequested(object sender, ParamSweepRequestEventArgs e)
        {
            if (_sweep == null || _itemId == null) return;
            string name = e.ParamName;
            // aynı satırın Göster'ine yeniden basmak yalnız durdurur (Toggle)
            _sweep.Toggle(SweepTarget.EffectParam(_itemId, name, e.Minimum, e.Maximum), v => _panel.SetSweepVisual(name, true, v));
        }

        /// <summary>Kartların durduğu kaydırma alanı (test ve dış kullanım: AutoScrollPosition).</summary>
        public Panel ScrollHost { get { return _scroll; } }

        /// <summary>Kart listesini en üste kaydırır (yeni öğe seçilince ya da görüntü alırken).</summary>
        public void ScrollToTop()
        {
            _scroll.AutoScrollPosition = new Point(0, 0);
        }

        /// <summary>Seçili öğe değişti (EffectListView.SelectedItemChanged).</summary>
        public void SetSelection(string itemId)
        {
            bool changed = itemId != _itemId;
            if (changed) { StopSweep(); _gesture = null; }
            _itemId = itemId;
            LoadFromDocument();
            // Önceki denetçi gizlenirken odak bu panele geçip onu aşağı kaydırabiliyor: yerleşim bitince başa
            if (changed && IsHandleCreated) BeginInvoke(new Action(() => { if (!IsDisposed) ScrollToTop(); }));
        }

        /// <summary>Belge değişti (Session.Changed). Kendi komutumuzsa yok sayılır; değilse yalnız farklıysa yeniden kurulur.</summary>
        public void OnDocumentChanged()
        {
            UpdateCurrentStyle();
            UpdateReach();   // başka klip taşınınca ya da kendi başlangıcı değişince de
            if (_executing || _itemId == null) return;
            EffectItem item = _session.Document.FindItem(_itemId);
            if (item == null) { _itemId = null; ShowEmpty(); return; }
            _modSection.Reload();   // G60: geri al / yinele modülasyonu da değiştirebilir
            if (!MatchesDocument(item)) LoadFromDocument();
            else { RefreshKeyframeUi(); _maskCard.Reload(); }
        }

        /// <summary>
        /// G70: oynatma çizgisi oynadı (kendi zamanlayıcımız; test de çağırır): anahtarlı satırlar o andaki değeri gösterir, ◆ durumları
        /// güncellenir. Oynatma çizgisi aynı yerdeyse bir şey yapmaz.
        /// </summary>
        public void OnPlayheadChanged()
        {
            if (_executing || _itemId == null || _session == null || !_paramsShown || _playheadMs() == _lastHead) return;
            if (_session.Document.FindItem(_itemId) == null) return;
            RefreshKeyframeUi();
            _maskCard.Reload();
        }

        /// <summary>G60 "Modülasyon" bölümü (test/tanı).</summary>
        public ModulationSection Modulation { get { return _modSection; } }
        public RoundButton MusicButton { get { return _musicButton; } }
        public CardPanel ModulationCard { get { return _modCard; } }

        /// <summary>UiText.T("insp.linkMusic"): efektin ana parametresine vuruş modülatörü (setModulator komutu; tek geri al adımı).</summary>
        public void ConnectToMusic()
        {
            string target = _modSection.ConnectToMusic();
            if (target != null) _report(UiText.F("insp.musicLinked", target), false);
        }

        // ---------------------------------------------------------------- Yükleme

        private void ShowEmpty()
        {
            _maskCard.Bind(null);
            _content.Visible = false;
            _emptyLabel.Visible = true;
        }

        /// <summary>G96: seçili efektin kimi etkilediğini anlatan cümleyi veren (zaman çizgisi verir); efekt bir katmanda değilse null döner.</summary>
        public Func<string, string> DescribeReach { get; set; }
        /// <summary>Test/tanı: panelin üstündeki etki cümlesi; yoksa null.</summary>
        public string ReachText { get { return _reachText.Length == 0 ? null : _reachText; } }
        private string _reachText = "";

        private void UpdateReach()
        {
            string text = _itemId == null || DescribeReach == null ? null : DescribeReach(_itemId);
            _reachText = text ?? "";
            _reach.SetText(_tabs.Current == TabSettings || _tabs.Current == null ? _reachText : "");   // yalnız ilk sekmede: ötekiler sakin kalsın
        }

        private void LoadFromDocument()
        {
            EffectItem item = _itemId != null && _session != null ? _session.Document.FindItem(_itemId) : null;
            if (item == null) { ShowEmpty(); return; }

            _emptyLabel.Visible = false;
            _content.Visible = true;
            _keyShown = item.Effect == "colorkey";   // G63
            ClipItem ownerClip = _session.Document.Tracks.SelectMany(t => t.Clips).FirstOrDefault(c => c.Effects != null && c.Effects.Any(x => x.Id == item.Id));
            _clipBackOnly = !_keyShown && ownerClip != null;   // G70
            ApplyKeyHost();
            _isGenerator = _session.Document.FindGeneratorClip(_itemId) != null;   // G59-b
            ApplyGeneratorRows();
            SetTabs();
            UpdateReach();
            EffectDescriptor desc = _effects.Resolve(item.Effect);
            string name = desc != null ? EffectText.Name(desc) : item.Effect;
            string caption;
            if (_isGenerator) caption = UiText.T("layer.generator");
            else if (ownerClip != null) caption = UiText.F("insp.captionInClip", InspectorHeader.ClipName(_session.Document, ownerClip));
            else caption = InspectorHeader.Range(UiText.T("shell.effect"), item.StartMs, item.StartMs + (item.Envelope != null ? item.Envelope.TotalMs : 0));
            _titleText = name + " · " + caption;
            _header.SetContent(name, caption, UiTheme.CategoryColor(desc != null ? desc.Meta.Category : null));
            string code = item.Effect;
            _header.SetThumb(ThumbOf == null || _isGenerator ? (Func<Bitmap>)null : () => ThumbOf(code));
            _header.SetCost(_effects, item.Effect);   // G64: maliyet rozeti (ilk gösterimde arka planda ölçülür)
            _modSection.Attach(_session, _effects, () => _playheadMs(), (t, err) => _report(t, err));
            if (_modSection.OwnerId == _itemId) _modSection.Reload(); else _modSection.Bind(_itemId);

            _loading = true;
            try
            {
                MediaRef media = _session.Document.Media;
                // Motorun sınırı: iz efektinde zaman çizgisinin, klip efektinde klibin sonu (G94: ilk videonun süresi değil). Şimdiki değer hiç kırpılmaz.
                long startLimit = ownerClip != null ? MyProject.Engine.Timeline.ClipLengthMs(ownerClip) : MyProject.Engine.Timeline.EffectStartLimitMs(_session.Document);
                _start.Maximum = Math.Min(int.MaxValue, Math.Max(Math.Max(0, startLimit - 1), item.StartMs));
                _start.SoftMaximum = media != null ? double.NaN : Math.Max(StartSoftRangeMs, item.StartMs);
                _start.Value = item.StartMs;
                ApplyIntensityLimit(desc, item);
                _intensity.Value = item.Intensity;   // sınırın üstündeyse kaydırıcı sınırda görünür; belge değişmez
                _mix.Value = item.Mix * PercentScale;
                LoadDuration(item);
                _seed.Value = item.Seed;
                _blendBox.SelectedIndex = item.Blend == null ? 0 : 1 + Array.IndexOf(BlendModes.Names, item.Blend);
                _label.Text = item.Label ?? "";
            }
            finally
            {
                _loading = false;
            }
            SetMixHint();

            if (desc == null)
            {
                _warning.Text = UiText.F("insp.effectMissing", item.Effect);
                _warning.Visible = true;
                _paramsShown = false;
                _maskShown = false;
                _maskCard.Bind(null);
                _stylesShown = false;
                _lastValues = null;
                SetTabs();
                LayoutCards();
                return;
            }

            _warning.Visible = false;
            _paramsShown = true;
            _maskShown = !_isGenerator;   // üreticide maske KLİBİN alanıdır (katman denetçisi)
            _maskCard.Bind(_maskShown ? _itemId : null);
            SetTabs();
            BindPanel(desc, item);
            BindStyles(desc);
            _lastHead = long.MinValue;
            RefreshKeyframeUi();
            LayoutCards();
        }

        // ---------------------------------------------------------------- G70: Güç sınırı, süre, keyframe

        public static string UntilEndText { get { return UiText.T("insp.untilEnd"); } }
        private const int MaxDurationMs = 60000;
        private const int DurationSoftMaxMs = 10000;
        private const double IntensitySoftMax = 2;
        private static readonly Regex IntensityUniformRegex = new Regex(@"^\s*uniform\s+float\s+uIntensity\s*;", RegexOptions.Multiline);

        /// <summary>UiText.T("insp.strength") kaydırıcısının üst sınırı = efektin intensityMax'ı; sınır 4'ten küçükse (ya da shader Güç'ü hiç okumuyorsa) yazılı ipucu.</summary>
        private void ApplyIntensityLimit(EffectDescriptor desc, EffectItem item)
        {
            double max = desc != null ? desc.IntensityMax : EffectDescriptor.DefaultIntensityMax;
            bool dead = desc != null && !IntensityUniformRegex.IsMatch(desc.Sksl);   // ör. gradyan üreticisi: Güç görüntüye hiç girmiyor
            _intensity.Maximum = max;
            // Çizgi olağan aralığı gösterir (%0–200, ortası = %100); daha fazlası yazarak ya da sürüklemeye devam ederek (üst sınır değişmedi)
            _intensity.SoftMaximum = Math.Max(IntensitySoftMax, item.Intensity);
            _intensity.Enabled = !dead;
            _intensity.Description = UiText.F("insp.strengthTipMax", UiText.Number(max, "0.##"));
            _intensityHintOn = dead || max < EffectDescriptor.DefaultIntensityMax;
            if (dead)
                _intensityHint.Text = _isGenerator ? UiText.T("insp.noStrengthGenerator") : UiText.T("insp.noStrengthEffect");
            else if (_intensityHintOn)
                _intensityHint.Text = UiText.F("insp.strengthMax", UiText.F("common.percent", Math.Round(max * PercentScale).ToString(CultureInfo.InvariantCulture)));
            _intensityHint.Visible = _intensityHintOn;
        }

        private void LoadDuration(EffectItem item)
        {
            EnvelopeData env = item.Envelope;
            int total = env.AttackMs + env.HoldMs + env.DecayMs;
            if (!_duration.IsDragging && !_duration.IsEditing)
            {
                _duration.Maximum = Math.Max(MaxDurationMs, total);
                _duration.Minimum = Math.Max(1, env.AttackMs + env.DecayMs);   // bundan kısası motorda hata olurdu
                _duration.Value = total;
            }
            _untilEnd.Checked = item.UntilEnd;
            _duration.Enabled = !item.UntilEnd;
        }

        private EffectItem CurrentItem { get { return _session == null || _itemId == null ? null : _session.Document.FindItem(_itemId); } }

        private long LocalMs(EffectItem item) { return Math.Max(0, _playheadMs() - _session.Document.OriginOf(item)); }

        private static bool Keyed(EffectItem item, string path)
        {
            List<Keyframe> keys;
            return item.Animations.TryGetValue(path, out keys) && keys.Count > 0;
        }

        private string NewGesture() { return "fx-" + (++_gestureCounter).ToString(CultureInfo.InvariantCulture); }

        /// <summary>Güç, Görünürlük ve anahtarlı parametreler oynatma çizgisindeki değeri gösterir; ◆ / ◀ ▶ durumları belgeden.</summary>
        private void RefreshKeyframeUi()
        {
            EffectItem item = CurrentItem;
            if (item == null || !_paramsShown) return;
            long local = LocalMs(item);
            _lastHead = _playheadMs();
            var names = new List<string>(_panel.FloatParamNames);
            names.AddRange(_panel.ChoiceParamNames);
            bool was = _loading;
            _loading = true;
            try
            {
                if (Keyed(item, "intensity") && !_intensity.IsDragging && !_intensity.IsEditing) _intensity.Value = Animatable.ValueAt(item, "intensity", local);
                if (Keyed(item, "mix") && !_mix.IsDragging && !_mix.IsEditing) _mix.Value = Animatable.ValueAt(item, "mix", local) * PercentScale;
                foreach (string name in names)
                    if (Keyed(item, "params." + name)) _panel.ShowValue(name, Animatable.ValueAt(item, "params." + name, local));
                LoadDuration(item);
            }
            finally { _loading = was; }
            SetMixHint();
            if (_lastValues != null) _lastValues = _panel.GetValues();
            foreach (string name in _panel.FloatParamNames) _panel.SetKeyState(name, KeyframeState.Of(item, "params." + name, local));
            _intensityRow.SetState(KeyframeState.Of(item, "intensity", local));
            _mixRow.SetState(KeyframeState.Of(item, "mix", local));
            LayoutCards();
        }

        /// <summary>◆: kafadaki anahtarı koy (o anki değerle) ya da kaldır. Tek geri al adımı.</summary>
        private void ToggleKey(string path)
        {
            EffectItem item = CurrentItem;
            if (item == null) return;
            StopSweep();
            long local = LocalMs(item);
            var args = new JObject { ["id"] = _itemId, ["path"] = path, ["tMs"] = local };
            string command = "removeKeyframe";
            if (!KeyframeState.Of(item, path, local).Here)
            {
                command = "setKeyframe";
                args["v"] = PropertyEdit.Clamp(_session.Document, _effects, item, path, Animatable.ValueAt(item, path, local));
            }
            CommandResult r = Run(new JArray(Command(command, args)), NewGesture());
            if (!r.Ok) Report(EffectListView.ErrorText(r), true);
            else Report(command == "setKeyframe"
                ? UiText.F("insp.keyAdded", KeyLabel(path), local.ToString(CultureInfo.InvariantCulture))
                : UiText.F("insp.keyRemoved", KeyLabel(path), local.ToString(CultureInfo.InvariantCulture)), false);
            LoadFromDocument();
        }

        private void ClearKeys(string path)
        {
            if (CurrentItem == null) return;
            StopSweep();
            CommandResult r = Run(new JArray(Command("clearKeyframes", new JObject { ["id"] = _itemId, ["path"] = path })), NewGesture());
            if (!r.Ok) Report(EffectListView.ErrorText(r), true);
            LoadFromDocument();
        }

        private string KeyLabel(string path)
        {
            if (path == "intensity") return UiText.T("insp.strength");
            if (path == "mix") return UiText.T("insp.visibility");
            string name = path.StartsWith("params.", StringComparison.Ordinal) ? path.Substring(7) : path;
            return _panel.GetLabelText(name) ?? name;
        }

        /// <summary>◀ ▶: o yolun önceki / sonraki anahtarına oynatma çizgisini taşır.</summary>
        private void GoToKey(string path, bool next)
        {
            EffectItem item = CurrentItem;
            List<Keyframe> keys;
            if (item == null || !item.Animations.TryGetValue(path, out keys) || keys.Count == 0) { Report(UiText.T("common.noKeyframe"), false); return; }
            long local = LocalMs(item);
            Keyframe target = next ? keys.FirstOrDefault(k => k.TMs > local) : keys.LastOrDefault(k => k.TMs < local);
            if (target == null) { Report(next ? UiText.T("common.noNextKeyframe") : UiText.T("common.noPrevKeyframe"), false); return; }
            StopSweep();
            _seekMs(_session.Document.OriginOf(item) + target.TMs);
            _lastHead = long.MinValue;
            OnPlayheadChanged();
        }

        /// <summary>Güç / Görünürlük kaydırıcısı: anahtar varsa kafadaki anahtar, yoksa düz değer (PropertyEdit kuralı).</summary>
        private void SendAnimatable(string path, double value)
        {
            if (_loading || _itemId == null) return;
            JArray commands = PropertyEdit.Build(_session.Document, _effects, _itemId, path, value, _playheadMs(), AutoKeyframe != null && AutoKeyframe());
            if (commands.Count == 0) return;
            CommandResult result = Run(commands, _gesture);
            if (result.Ok) { RefreshKeyframeUi(); return; }
            Report(EffectListView.ErrorText(result), true);
            ResyncLater();
        }

        private void SendDuration()
        {
            if (_loading || _itemId == null) return;
            SendTiming(new JObject { ["id"] = _itemId, ["durationMs"] = (long)_duration.Value }, _gesture);
        }

        private void SendUntilEnd()
        {
            if (_loading || _itemId == null) return;
            SendTiming(new JObject { ["id"] = _itemId, ["untilEnd"] = _untilEnd.Checked }, NewGesture());
        }

        // Süre / Sona kadar zarfın tutma süresini de değiştirir: panel (zarf kartı) belgeden yeniden okunur
        private void SendTiming(JObject args, string gesture)
        {
            CommandResult result = Run(new JArray(Command("setItem", args)), gesture);
            if (!result.Ok) Report(EffectListView.ErrorText(result), true);
            ResyncLater();
        }

        private void BindPanel(EffectDescriptor desc, EffectItem item)
        {
            var values = new JObject { ["schemaVersion"] = 1, ["params"] = item.Params.DeepClone(), ["envelope"] = EnvelopeToJson(item.Envelope) };
            _loading = true;
            try { _panel.Bind(desc, values); }
            finally { _loading = false; }
            _rebinds++;
            _lastValues = _panel.GetValues();
            SetNoParams();
            LayoutCards();
        }

        private static JObject EnvelopeJsonOf(EnvelopeSpec s)
        {
            var o = new JObject { ["attackMs"] = s.AttackMs, ["holdMs"] = s.HoldMs, ["decayMs"] = s.DecayMs, ["curve"] = s.Curve };
            s.WriteExtras(o);
            return o;
        }

        private static JObject EnvelopeToJson(EnvelopeData e)
        {
            return e.ToJson();   // yükseliş eğrisi + nabız dahil (varsayılandan farklıysa)
        }

        /// <summary>
        /// setItem'e gidecek zarf: komut "verilmeyen alan değişmez" der; panel varsayılana (outQuad / nabız yok) dönmüşse bunu AÇIKÇA söylemeliyiz.
        /// Panelin kanonik JSON'unda (yalnız varsayılandan farklı alanlar) eksik olan attackCurve = outQuad, holdPulse = depth 0 olur.
        /// </summary>
        internal static JObject EnvelopeForCommand(JObject canonical)
        {
            var o = (JObject)canonical.DeepClone();
            if (o["attackCurve"] == null) o["attackCurve"] = EnvelopeSpec.DefaultAttackCurve;
            if (o["holdEndLevel"] == null) o["holdEndLevel"] = EnvelopeSpec.DefaultHoldEndLevel;
            if (o["holdCurve"] == null) o["holdCurve"] = EnvelopeSpec.DefaultHoldCurve;
            if (o["holdPulse"] == null) o["holdPulse"] = new JObject { ["depth"] = 0 };
            return o;
        }

        /// <summary>Paneldeki/kutulardaki değerler belgedekiyle aynı mı?</summary>
        private bool MatchesDocument(EffectItem item)
        {
            if (_start.Value != item.StartMs || _seed.Value != item.Seed) return false;
            // G70: anahtarlı alanlar oynatma çizgisindeki değeri gösterir (RefreshKeyframeUi tazeler); sınır üstü Güç sınırda görünür
            if (!Keyed(item, "intensity") && Math.Abs(_intensity.Value - Math.Min(item.Intensity, _intensity.Maximum)) > MixTolerance) return false;
            if (!Keyed(item, "mix") && Math.Abs(_mix.Value / PercentScale - item.Mix) > MixTolerance) return false;
            if (_untilEnd.Checked != item.UntilEnd || (long)_duration.Value != (long)item.Envelope.AttackMs + item.Envelope.HoldMs + item.Envelope.DecayMs) return false;
            if (_label.Text != (item.Label ?? "")) return false;
            if (_blendBox.SelectedIndex != (item.Blend == null ? 0 : 1 + Array.IndexOf(BlendModes.Names, item.Blend))) return false;
            if (!_paramsShown) return true;

            JObject now = _panel.GetValues();
            var nowParams = (JObject)now["params"];
            foreach (JProperty p in item.Params.Properties())
            {
                if (Keyed(item, "params." + p.Name)) continue;
                JToken mine = nowParams[p.Name];
                if (mine == null || !SameValue(mine, p.Value)) return false;
            }
            return SameEnvelope((JObject)now["envelope"], item.Envelope);
        }

        private static bool SameValue(JToken a, JToken b)
        {
            if (a.Type == JTokenType.String || b.Type == JTokenType.String)
                return string.Equals((string)a, (string)b, StringComparison.OrdinalIgnoreCase);
            return Math.Abs((double)a - (double)b) <= ValueTolerance;
        }

        private static bool SameEnvelope(JObject a, EnvelopeData b)
        {
            if (!((int)a["attackMs"] == b.AttackMs && (int)a["holdMs"] == b.HoldMs && (int)a["decayMs"] == b.DecayMs
                && (string)a["curve"] == b.Curve)) return false;
            if (((string)a["attackCurve"] ?? EnvelopeSpec.DefaultAttackCurve) != b.AttackCurve) return false;
            double endLevel = a["holdEndLevel"] == null ? EnvelopeSpec.DefaultHoldEndLevel : (double)a["holdEndLevel"];
            if (Math.Abs(endLevel - b.HoldEndLevel) > ValueTolerance) return false;
            if (((string)a["holdCurve"] ?? EnvelopeSpec.DefaultHoldCurve) != b.HoldCurve) return false;
            JObject pa = a["holdPulse"] as JObject;
            if (pa == null || b.HoldPulse == null) return pa == null && b.HoldPulse == null;
            return Math.Abs((double)pa["hz"] - b.HoldPulse.Hz) <= ValueTolerance && Math.Abs((double)pa["depth"] - b.HoldPulse.Depth) <= ValueTolerance
                && (string)pa["shape"] == b.HoldPulse.Shape;
        }

        // ---------------------------------------------------------------- Komutlar

        private void OnPanelValuesChanged(object sender, EventArgs e)
        {
            if (_loading || _itemId == null || _lastValues == null) return;
            JObject now = _panel.GetValues();

            // Yalnız değişenler için komut: her kaydırıcı tikinde TEK komut (birleştirme bunu tek Geri Al adımı yapar)
            var commands = new JArray();
            var nowParams = (JObject)now["params"];
            var oldParams = (JObject)_lastValues["params"];
            foreach (JProperty p in nowParams.Properties())
            {
                JToken old = oldParams[p.Name];
                if (old != null && SameValue(old, p.Value)) continue;
                if (p.Value.Type == JTokenType.Integer || p.Value.Type == JTokenType.Float)
                {
                    // G57-B: keyframe değer düzenleme kuralı (anahtar varsa kafadaki anahtar güncellenir; yoksa ve Otomatik açıksa eklenir; değilse düz değer)
                    foreach (JToken c in PropertyEdit.Build(_session.Document, _effects, _itemId, "params." + p.Name, (double)p.Value, _playheadMs(), AutoKeyframe != null && AutoKeyframe()))
                        commands.Add(c);
                }
                else commands.Add(Command("setParam", new JObject { ["id"] = _itemId, ["name"] = p.Name, ["value"] = p.Value.DeepClone() }));
            }
            if (!JToken.DeepEquals(now["envelope"], _lastValues["envelope"]))
                commands.Add(Command("setItem", new JObject { ["id"] = _itemId, ["envelope"] = EnvelopeForCommand((JObject)now["envelope"]) }));
            if (commands.Count == 0) return;

            CommandResult result = Run(commands, _gesture);
            if (result.Ok) { _lastValues = now; RefreshKeyframeUi(); return; }

            Report(EffectListView.ErrorText(result), true);
            ResyncLater();
        }

        /// <summary>Panel belgedeki değere dönsün. Komut kaydırıcının olay işleyicisinin içinde çalıştığından yeniden kurma olay bitince yapılır.</summary>
        private void ResyncLater()
        {
            string id = _itemId;
            Action resync = () => { if (_itemId == id) LoadFromDocument(); };
            if (IsHandleCreated) BeginInvoke(resync); else resync();
        }

        private static JObject Command(string name, JObject args)
        {
            return new JObject { ["command"] = name, ["args"] = args };
        }

        /// <summary>Tek komutsa doğrudan (birleştirme anahtarı çalışsın), birden çoksa atomik Batch (tek Geri Al).</summary>
        /// <param name="gesture">Doluysa (bir sürükleme / bir düğme basışı) aynı kimlikli art arda komutlar TEK geri al adımında birleşir.</param>
        private CommandResult Run(JArray commands, string gesture = null)
        {
            _executing = true;
            try
            {
                if (gesture != null) return _session.ExecuteGesture(gesture, commands);
                if (commands.Count == 1)
                    return _session.Execute((string)commands[0]["command"], (JObject)commands[0]["args"]);
                return _session.ExecuteBatch(commands);
            }
            finally
            {
                _executing = false;
            }
        }

        private void SendCommon(string field, object value)
        {
            if (_loading || _itemId == null) return;
            var args = new JObject { ["id"] = _itemId, [field] = JToken.FromObject(value) };
            CommandResult result = Run(new JArray(Command("setItem", args)));
            if (result.Ok) return;
            Report(EffectListView.ErrorText(result), true);
            ResyncLater();
        }

        private void SendLabel()
        {
            if (_loading || _itemId == null) return;
            EffectItem item = _session.Document.FindItem(_itemId);
            if (item == null || _label.Text == (item.Label ?? "")) return;
            SendCommon("label", _label.Text);
        }

        private static readonly Random SeedRandom = new Random();

        /// <summary>Kullanıcının zar (yeni tohum) düğmesi: yalnız arayüz seçimi; değer belgeye yazılır (render yolunda rastgelelik yok).</summary>
        private static int NewSeed()
        {
            return SeedRandom.Next(1, 16777216);
        }

        private void ResetDefaults()
        {
            if (_itemId == null) return;
            EffectItem item = _session.Document.FindItem(_itemId);
            EffectDescriptor desc = item != null ? _effects.Resolve(item.Effect) : null;
            if (desc == null) return;

            PresetValues defaults = PresetValues.FromDefaults(desc);
            var commands = new JArray();
            int skipped = 0;
            foreach (EffectParam p in desc.Params)
            {
                if (Keyed(item, "params." + p.Name)) { skipped++; continue; }   // G70: animasyonlu parametreye dokunulmaz (zar ile aynı kural)
                JToken value = p.Type == "color" ? (JToken)defaults.Colors[p.Name] : (JToken)defaults.Floats[p.Name];
                commands.Add(Command("setParam", new JObject { ["id"] = _itemId, ["name"] = p.Name, ["value"] = value }));
            }
            if (!_isGenerator) commands.Add(Command("setItem", new JObject   // üreticinin zarfı yok
            {
                ["id"] = _itemId,
                ["envelope"] = EnvelopeForCommand(EnvelopeJsonOf(defaults.Envelope))
            }));

            if (commands.Count == 0) { Report(UiText.T("insp.allKeyed"), false); return; }

            // Tek Batch = tek Geri Al. Tek komutluysa (parametresiz efekt) ExecuteBatch yine tek adımdır.
            _executing = true;
            CommandResult result;
            try { result = _session.ExecuteBatch(commands); }
            finally { _executing = false; }

            if (!result.Ok) { Report(EffectListView.ErrorText(result), true); return; }
            LoadFromDocument();
            Report(skipped == 0 ? UiText.T("insp.defaultsDone") : UiText.F("insp.defaultsDoneSkipped", skipped), false);
        }

        // ---------------------------------------------------------------- Preset olarak kaydet

        private void SavePreset()
        {
            if (_itemId == null || _library == null) return;
            EffectItem item = _session.Document.FindItem(_itemId);
            if (item == null) return;
            EffectDescriptor desc = _effects.Resolve(item.Effect);
            string suggestion = !string.IsNullOrEmpty(item.Label) ? item.Label : (desc != null ? EffectText.Name(desc) : item.Effect);

            string name = AskName(suggestion);
            if (name == null) return;

            try
            {
                var result = _library.SaveItemAsPreset(item, name);
                string message = (result.Message ?? "").Replace("\r", "").Replace("\n", " ");
                Report(result.Success ? (message.Length > 0 ? message : UiText.T("insp.presetSaved")) : message, !result.Success);
                if (result.Success)
                {
                    var handler = PresetSaved;
                    if (handler != null) handler(this, EventArgs.Empty);
                }
            }
            catch (Exception ex)
            {
                Report(UiText.F("insp.presetSaveFailed", ex.Message), true);
            }
        }

        /// <summary>Küçük ad diyaloğu (InputBox yerine kodla kurulmuş; yalnız UiTheme değerleri).</summary>
        private string AskNameDialog(string suggestion)
        {
            using (var dlg = new Form())
            {
                UiTheme.Apply(dlg);
                dlg.Text = UiText.T("insp.savePresetTitle");
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.MinimizeBox = false;
                dlg.MaximizeBox = false;
                dlg.ShowInTaskbar = false;
                dlg.Padding = new Padding(UiTheme.Space3);
                dlg.ClientSize = new Size(UiTheme.SidePanelWidth, UiTheme.ControlHeight * 3 + UiTheme.Space3 * 2 + UiTheme.Space2);

                var prompt = new Label { Text = UiText.T("insp.presetNamePrompt"), Dock = DockStyle.Top, Height = UiTheme.ControlHeight, TextAlign = ContentAlignment.MiddleLeft };
                var box = new RoundInputBox { Text = suggestion, Dock = DockStyle.Top, MaxLength = 100, AccessibleName = UiText.T("insp.presetName") };
                var ok = new RoundButton { Text = UiText.T("common.save"), Kind = ButtonKind.Primary, DialogResult = DialogResult.OK, Dock = DockStyle.Right, Width = UiTheme.ButtonWidth };
                var cancel = new RoundButton { Text = UiText.T("common.cancel"), Kind = ButtonKind.Secondary, DialogResult = DialogResult.Cancel, Dock = DockStyle.Right, Width = UiTheme.ButtonWidth };
                var gap = new Panel { Dock = DockStyle.Right, Width = UiTheme.Space2 };
                var bar = new Panel { Dock = DockStyle.Bottom, Height = UiTheme.ControlHeight };
                bar.Controls.Add(ok);       // Dock = Right: son eklenen en sağda → Kaydet · Vazgeç
                bar.Controls.Add(gap);
                bar.Controls.Add(cancel);
                dlg.Controls.Add(box);
                dlg.Controls.Add(prompt);
                dlg.Controls.Add(bar);
                dlg.AcceptButton = ok;
                dlg.CancelButton = cancel;
                box.SelectAll();
                return dlg.ShowDialog(this) == DialogResult.OK ? box.Text : null;
            }
        }

        private void Report(string text, bool isError)
        {
            if (_report != null) _report(text, isError);
        }

        // ---------------------------------------------------------------- Düzen

        // ---------------------------------------------------------------- G57-B: hazır stiller + rastgele

        /// <summary>Efektin hazır stilleri. Tek tık = tek komut = tek Ctrl+Z.</summary>
        private void BuildStylesCard()
        {
            _stylesCard.HeaderText = UiText.T("common.readyStyles");
            _stylesCard.ShowHeader = false;   // şeridin kendi başlığı var
            _strip.Dock = DockStyle.Top;
            _tips.SetToolTip(_random, UiText.T("insp.randomTip"));
            _stylesCard.Controls.Add(_strip);
        }

        private void RunStyleCommand(string command, JObject args)
        {
            if (_itemId == null) return;
            StopSweep();
            _executing = true;
            CommandResult result;
            try { result = _session.Execute(command, args); }
            finally { _executing = false; }
            if (!result.Ok) { Report(EffectListView.ErrorText(result), true); return; }
            LoadFromDocument();   // panel yeni değerleri göstersin
        }

        private void BindStyles(EffectDescriptor desc)
        {
            _hasDice = desc.Params.Any(p => p.HasDice);
            _strip.Bind(desc, s =>
            {
                var o = new JObject { ["params"] = s.ParamsJson(desc) };
                if (s.Envelope != null) o["envelope"] = (JObject)s.Envelope.DeepClone();
                return o.ToString(Newtonsoft.Json.Formatting.None);
            });
            UpdateCurrentStyle();
            _strip.DiceButton.Visible = false;   // simge-düğme yerine metinli UiText.T("insp.random") kullanılır
            _stylesShown = desc.Styles.Count > 0;
            LayoutButtons();
        }

        /// <summary>Değerleri şu an efektinkiyle birebir aynı olan stil dolu görünür; kullanıcı bir ayarı değiştirince hiçbiri.</summary>
        private void UpdateCurrentStyle()
        {
            EffectItem item = _itemId == null || _session == null ? null : _session.Document.FindItem(_itemId);
            EffectDescriptor desc = item == null ? null : _effects.Resolve(item.Effect);
            if (desc == null || desc.Styles.Count == 0) return;
            EffectStyle match = desc.Styles.FirstOrDefault(s => s.ParamsJson(desc).Properties().All(p => item.Params[p.Name] != null && SameValue(p.Value, item.Params[p.Name])));
            _strip.Current = match == null ? null : match.Name;
        }

        private void BuildCommonCard()
        {
            _blendBox.AccessibleName = UiText.T("common.blendMode");
            _blendBox.Items.Add(UiText.T("insp.blendOwn"));
            foreach (string n in BlendModes.Names) _blendBox.Items.Add(EffectText.Blend(n));
            _commonCard.HeaderText = UiText.T("insp.common");
            _commonCard.ShowHeader = false;
            _timeCard.HeaderText = UiText.T("insp.tabTime");
            _timeCard.ShowHeader = false;
            _advancedCard.HeaderText = UiText.T("params.advanced");
            _advancedCard.HeaderNote = UiText.T("insp.advancedNote");
            _advancedCard.AccessibleName = UiText.T("insp.advancedName");
            _advancedCard.Collapsible = true;
            _seedRow = new ParamPanel.ScrubLine(_seed, _newSeed);   // kaydırma alanı + zar düğmesi yan yana

            _mixHint.Text = UiText.T("common.visibilityZero");
            _mixHint.ForeColor = UiTheme.Warning;
            _mixHint.Dock = DockStyle.Top;
            _mixHint.Height = UiTheme.CardTextLineHeight;
            _mixHint.Visible = false;
            _mix.ValueChanged += (s, e) => { SetMixHint(); LayoutCards(); };

            _startRow = new ParamPanel.ScrubLine(_start, null);
            _durationRow = new ParamPanel.ScrubLine(_duration, null);
            _untilEndRow = new ParamRow(UntilEndText, UiText.T("insp.untilEndTip"), _untilEnd, _untilEnd.Width, null);
            _intensityRow = new KeyframeRow(_intensity, null, _tips);
            _mixRow = new KeyframeRow(_mix, null, _tips);
            _intensityHint.ForeColor = UiTheme.MutedText;
            _intensityHint.Dock = DockStyle.Top;
            _intensityHint.Height = UiTheme.CardTextLineHeight * 2 + UiTheme.Space2;
            _intensityHint.Visible = false;
            _blendRow = new ParamRow(UiText.T("common.blendMode"), UiText.T("insp.blendTip"), _blendBox, 0, null);
            FillCard(_commonCard, _commonItems, _intensityRow, _intensityHint, _mixRow, _mixHint);   // G98: en sık değişen iki ayar önde
            FillCard(_timeCard, _timeItems, _startRow, _durationRow, _untilEndRow);
            FillCard(_advancedCard, _advancedItems, _blendRow, new ParamRow(UiText.T("insp.label"), UiText.T("insp.labelTip"), _label, 0, null), _seedRow);
            _advancedCard.Collapsed = true;
        }

        /// <summary>Kartın satırlarını görsel sırayla koyar (Dock = Top: ters sırayla eklenir).</summary>
        private static void FillCard(CardPanel card, List<Control> items, params Control[] rows)
        {
            items.AddRange(rows);
            for (int i = rows.Length - 1; i >= 0; i--) card.Controls.Add(rows[i]);
        }

        private void AddPage(string tab, Control host, Func<bool> shown, Func<int> height)
        {
            host.Dock = DockStyle.Top;
            _pages.Add(new Page { Host = host, Tab = tab, Shown = shown, Height = height });
        }

        /// <summary>Üreticide zaman ve bölge klibin alanıdır; efekti bulunamayan öğede yalnız Ayarlar ve Zaman kalır.</summary>
        private void SetTabs()
        {
            var tabs = new List<KeyValuePair<string, string>> { InspectorTabs.Tab(TabSettings, UiText.T("insp.tabSettings")) };
            if (!_isGenerator) tabs.Add(InspectorTabs.Tab(TabTime, UiText.T("insp.tabTime")));
            if (_paramsShown) tabs.Add(InspectorTabs.Tab(TabMusic, UiText.T("insp.tabMusic")));
            if (_paramsShown && !_isGenerator) tabs.Add(InspectorTabs.Tab(TabRegion, UiText.T("insp.tabRegion")));
            _tabs.Set(tabs.ToArray());
        }

        private void SetMixHint()
        {
            _mixHintOn = _mix.Value == 0;
            _mixHint.Visible = _mixHintOn;
        }

        private void SetNoParams()
        {
            _noParamsOn = _panel.FloatRowCount + _panel.ColorRowCount == 0;
            _noParams.Visible = _noParamsOn;
        }

        private static void WrapCard(Panel host, CardPanel card)
        {
            host.Padding = new Padding(0, 0, 0, UiTheme.Space1);
            card.Flat = true;
            card.Dock = DockStyle.Fill;
            host.Controls.Add(card);
        }

        /// <summary>Rastgele · Varsayılana dön · Preset olarak kaydet: ikişer yan yana, tek kalan bütün satırı kaplar.</summary>
        private void LayoutButtons()
        {
            _random.Visible = _hasDice;
            _savePreset.Visible = _canSavePreset && !_isGenerator;   // üretici "hazır ayar" olamaz (efekt olarak eklenemez)
            var on = new List<RoundButton>();
            if (_hasDice) on.Add(_random);
            on.Add(_defaults);
            if (_canSavePreset && !_isGenerator) on.Add(_savePreset);
            int gap = UiTheme.Space2, half = Math.Max(1, (_buttons.Width - gap) / 2), y = _buttons.Padding.Top;
            for (int i = 0; i < on.Count; i++)
            {
                bool alone = i % 2 == 0 && i == on.Count - 1;
                on[i].SetBounds(i % 2 * (half + gap), y, alone ? _buttons.Width : half, UiTheme.ControlHeight);
                if (i % 2 == 1 || alone) y += UiTheme.ControlHeight + gap;
            }
            int h = y - gap + _buttons.Padding.Bottom;
            if (_buttons.Height != h) _buttons.Height = h;
        }

        /// <summary>Bölüm yüksekliği: açıksa dolgu + içerik, kapalıysa yalnız başlık şeridi.</summary>
        private static int CardHeight(CardPanel card, int contentHeight)
        {
            return card.Collapsed ? card.HeaderHeight + (card.Flat ? 0 : UiTheme.Space1) : card.Padding.Vertical + contentHeight;
        }

        private int RowsHeight(IEnumerable<Control> rows)
        {
            int h = 0;
            foreach (Control c in rows)
            {
                if (ReferenceEquals(c, _mixHint) && !_mixHintOn) continue;
                if (ReferenceEquals(c, _intensityHint) && !_intensityHintOn) continue;
                if (ReferenceEquals(c, _blendRow) && _isGenerator) continue;
                h += c.Height;
            }
            return h;
        }

        /// <summary>Açık sekmenin bölümlerini gösterir, yüksekliklerini içerikten hesaplar ve kaydırma alanını ayarlar.</summary>
        private void LayoutCards()
        {
            DockOrder.Keep(_commonCard, _commonItems);   // G70: ilk kez gösterilen gizli satır sırayı bozmasın
            DockOrder.Keep(_advancedCard, _advancedItems);
            int total = 0;
            string tab = _tabs.Current ?? TabSettings;
            foreach (Page p in _pages)
            {
                bool on = (p.Tab == null || p.Tab == tab) && p.Shown();
                p.Host.Visible = on;
                if (!on) continue;
                if (p.Height != null)
                {
                    int h = p.Height() + p.Host.Padding.Vertical;
                    if (p.Host.Height != h) p.Host.Height = h;
                }
                total += p.Host.Height;
            }
            DockOrder.Keep(_scroll, _pages.ConvertAll(p => p.Host));
            _scroll.AutoScrollMinSize = new Size(0, total);
        }

        /// <summary>Gizliyken yapılan sekme değişimi satırlara işlemez (WinForms): görününce yeniden dizilir.</summary>
        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible && _itemId != null) LayoutCards();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _tips.Dispose();
                _headTimer.Dispose();
                if (_sweep != null) { _sweep.Stop(); _sweep.Dispose(); }
            }
            base.Dispose(disposing);
        }

        // ---------------------------------------------------------------- Etki cümlesi (G96)

        /// <summary>Solunda, zaman çizgisindeki çerçeveyle aynı sarı ince şerit olan cümle; genişliğe göre satırlara bölünür.</summary>
        private sealed class ReachNote : Control, IThemeAware
        {
            private const TextFormatFlags Flags = TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.Left | TextFormatFlags.Top;

            public ReachNote()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                SetStyle(ControlStyles.Selectable, false);
                TabStop = false;
                AccessibleRole = AccessibleRole.StaticText;
            }

            public void ApplyTheme() { Invalidate(); }

            public void SetText(string text)
            {
                if (text == Text && Visible == (text.Length > 0)) return;
                Text = text;
                AccessibleName = text;
                FitHeight();
                Visible = text.Length > 0;
                Invalidate();
            }

            private Rectangle TextArea { get { return new Rectangle(UiTheme.Space2, UiTheme.Space1, Math.Max(1, Width - UiTheme.Space2 - UiTheme.Space1), Math.Max(1, Height - UiTheme.Space1 * 2)); } }

            private void FitHeight()
            {
                int h = TextRenderer.MeasureText(Text, UiTheme.BodyFont, new Size(TextArea.Width, int.MaxValue), Flags).Height + UiTheme.Space1 * 2;
                if (Height != h) Height = h;
            }

            protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); if (Text.Length > 0) FitHeight(); }

            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.Clear(RoundRect.ParentBack(this));
                using (var b = new SolidBrush(UiTheme.TimelineReach)) e.Graphics.FillRectangle(b, 0, UiTheme.Space1, 3, Height - UiTheme.Space1 * 2);
                TextRenderer.DrawText(e.Graphics, Text, UiTheme.BodyFont, TextArea, UiTheme.Text, Flags);
            }
        }
    }
}
