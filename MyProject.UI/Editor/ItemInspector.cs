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
    /// "Parametreler" sekmesi: seçili efekt öğesinin ortak ayarları + ParamPanel (parametreler ve zarf), üç kart olarak.
    /// İş mantığı yok: her değişiklik bir EditorSession komutu (setParam / setItem).
    ///
    /// GERİ BESLEME DÖNGÜSÜ: kendi komutumuz Session.Changed'i tetikler; o da paneli yeniden kurarsa sürüklenen kaydırıcı
    /// elimizden kayar. Bu yüzden komut çalışırken (_executing) belge değişimi YOK sayılır; panel yalnız seçim değişince,
    /// geri al/yinele ya da öğe başka yoldan değişince (değerler panelinkinden farklıysa) yeniden kurulur.
    ///
    /// KARTLAR: "Ortak ayarlar", "Parametreler", "Zarf" kalıcıdır (seçim değişince yeniden yaratılmaz) → açık/kapalı durumları
    /// oturum boyunca korunur. Kart yükseklikleri içerikten hesaplanır (LayoutCards); dikey kaydırma çubuğu gerekirse görünür.
    ///
    /// G38: sayı alanları ScrubSlider ("Başlangıç", "Güç", "Görünürlük %" — görünürlük 0–100 gösterilir, belgeye 0–1 yazılır);
    /// tohum "Gelişmiş" katlanır bölümünde (varsayılan kapalı) zar düğmesiyle. Parametre satırlarındaki "Göster" (▷) ParamSweep'i
    /// çalıştırır: belgeye dokunmadan yalnız önizlemede değeri gezdirir.
    ///
    /// G70: her sayı satırında (parametreler, Güç, Görünürlük) ◀ ◆ ▶ (KeyframeRow); anahtarlı satır oynatma çizgisindeki değeri gösterir ve
    /// kaydırıcı oradaki anahtarı günceller / ekler (PropertyEdit kuralı). "Güç" kaydırıcısının üst sınırı efektin intensityMax'ıdır.
    /// Ortak ayarlarda "Süre" + "Sona kadar", ayrı "Maske" kartı (MaskCard), klip efektinde "← Klip ayarlarına dön".
    /// </summary>
    public class ItemInspector : UserControl
    {
        private const double ValueTolerance = 0.0001;
        private const double MixTolerance = 0.0051;   // görünürlük % tamsayı gösterilir: belgede 0,855 → satırda 86 (yuvarlama farkı ≤ 0,005 sayılmaz)
        private const double PercentScale = 100.0;
        private const int StartSoftRangeMs = 60000;   // video yokken "Başlangıç" sürükleme ölçeği
        public const string EyedropperText = "Damlalık";
        public const string EyedropperActiveText = "Damlalık açık — iptal: Esc";
        public const string EyedropperHintText = "Önizlemede zemine tıklayın";
        public const string KeyDefaultHint = "Zemin rengini önizlemeden damlalıkla seçin ya da kenardan otomatik bulun.";

        private readonly Label _emptyLabel = new Label();
        private readonly Panel _content = new Panel();
        private readonly HeaderStrip _header = new HeaderStrip();
        private readonly Label _warning = new Label();
        private readonly Panel _scroll = new Panel();
        private readonly Panel _buttons = new Panel();
        private readonly Panel _buttonGap = new Panel();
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
        private bool _clipBackOnly;   // klip efekti (renk anahtarı değil): yalnız "← Klip ayarlarına dön" görünür
        private readonly ScrubSlider _seed = new ScrubSlider();
        private readonly IconButton _newSeed = new IconButton();
        private readonly DisclosureRow _advanced = new DisclosureRow();
        private Control _seedRow;
        private ParamSweep _sweep;
        private readonly RoundInputBox _label = new RoundInputBox();
        private readonly RoundButton _savePreset = new RoundButton();
        private readonly RoundButton _defaults = new RoundButton();
        private readonly Label _noParams = new Label();
        private readonly ToolTip _tips = new ToolTip();

        // G57-B: karışım modu (Karışım/Görünürlük satırının altında), hazır stiller şeridi ve metinli "Rastgele" düğmesi (ParamPanel'e dokunmadan, burada)
        private readonly RoundComboBox _blendBox = new RoundComboBox();
        private readonly StyleStrip _strip = new StyleStrip();
        private readonly RoundButton _random = new RoundButton { Text = "Rastgele (zar)", Kind = ButtonKind.Secondary };
        private readonly CardPanel _stylesCard = new CardPanel();
        private readonly Panel _stylesHost = new Panel();
        private int _diceSeed;
        private bool _stylesShown;
        private long _playhead;
        private Func<long> _playheadMs = () => 0;

        private readonly CardPanel _commonCard = new CardPanel();
        private readonly CardPanel _paramsCard = new CardPanel();
        private readonly CardPanel _envelopeCard;
        private readonly List<Control> _commonItems = new List<Control>();   // ortak ayarlar kartının satırları (görsel sırayla)
        private readonly Panel _commonHost = new Panel();
        private readonly Panel _paramsHost = new Panel();
        private readonly Panel _envelopeHost = new Panel();
        // G60 modülatör: "Müziğe bağla" kısayolu + "Modülasyon" kartı (her sayı için yazılı "Bağla ▾")
        private readonly Panel _musicHost = new Panel();
        private readonly RoundButton _musicButton = new RoundButton { Text = "Müziğe bağla", Kind = ButtonKind.Secondary };
        private readonly CardPanel _modCard = new CardPanel();
        private readonly Panel _modHost = new Panel();
        // G63: renk anahtarı (colorkey) öğesi seçiliyken parametrelerin üstünde: Damlalık, Otomatik renk, klip ayarlarına dönüş
        private readonly Panel _keyHost = new Panel();
        private readonly TableLayoutPanel _keyRow = new TableLayoutPanel();
        private readonly RoundButton _eyedropper = new RoundButton { Text = EyedropperText, Kind = ButtonKind.Secondary };
        private readonly RoundButton _autoColor = new RoundButton { Text = "Otomatik renk", Kind = ButtonKind.Secondary };
        private readonly RoundButton _keyBack = new RoundButton { Text = "← Klip ayarlarına dön", Kind = ButtonKind.Secondary };
        private readonly Label _keyHint = new Label();
        private bool _keyShown;
        private readonly ModulationSection _modSection = new ModulationSection();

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
            UiTheme.Apply(this);
            HoverWheel.Register(this);   // imleç inspector'ın üstündeyken tekerlek, odak başka yerde (ör. zaman çizgisi) olsa da kartları kaydırır

            _emptyLabel.Text = "Bir efekt seçin";
            _emptyLabel.Dock = DockStyle.Fill;
            _emptyLabel.ForeColor = UiTheme.MutedText;
            _emptyLabel.Padding = new Padding(UiTheme.Space2);

            _header.Dock = DockStyle.Top;

            _warning.Dock = DockStyle.Top;
            _warning.ForeColor = UiTheme.Danger;
            _warning.Height = UiTheme.ControlHeight * 3;
            _warning.Padding = new Padding(0, UiTheme.Space1, 0, UiTheme.Space1);
            _warning.Visible = false;

            _start.Label = "Başlangıç";
            _start.Description = "Efektin başladığı an (ms).";
            _start.Minimum = 0;
            _start.Maximum = int.MaxValue;
            _start.SoftMaximum = StartSoftRangeMs;
            _start.IsInteger = true;
            _start.Step = 10;
            _start.Unit = "ms";
            _duration.Label = "Süre";
            _duration.Description = "Efektin toplam süresi (yükseliş + tutma + sönüm). Değiştirince tutma süresi buna göre ayarlanır.";
            _duration.Minimum = 1;
            _duration.Maximum = MaxDurationMs;
            _duration.SoftMaximum = DurationSoftMaxMs;
            _duration.IsInteger = true;
            _duration.Step = 100;
            _duration.Unit = "ms";
            _duration.Value = 1000;
            _untilEnd.AccessibleName = UntilEndText;
            _intensity.Label = "Güç";
            _intensity.Description = "Genel şiddet çarpanı: 0 = etkisiz, 1 = normal, 4 = en güçlü.";
            _intensity.Decimals = 2;
            _intensity.Step = 0.05;
            _intensity.Minimum = 0;
            _intensity.Maximum = 4;
            _intensity.DefaultValue = 1;
            _mix.Label = "Görünürlük";
            _mix.Description = "Efektin ne kadar görüneceği: 0 = efekt yok (orijinal görüntü), 100 = tam efekt.";
            _mix.Decimals = 0;
            _mix.Step = 5;
            _mix.Minimum = 0;
            _mix.Maximum = PercentScale;
            _mix.DefaultValue = PercentScale;
            _mix.Unit = "%";
            _seed.Label = "Tohum";
            _seed.Description = "Rastgelelik tohumu: aynı tohum her seferinde aynı sonucu verir.";
            _seed.Minimum = 1;
            _seed.Maximum = 16777215;
            _seed.SoftMaximum = 1000;
            _seed.IsInteger = true;
            _seed.DefaultValue = 1;
            _newSeed.Small = true;
            _newSeed.Glyph = IconGlyphs.Dice;
            _newSeed.ToolTipText = "Yeni rastgele tohum";
            _newSeed.TabStop = false;
            _advanced.Text = "Gelişmiş";
            _advanced.AccessibleName = "Gelişmiş ayarlar (tohum)";
            _savePreset.Text = "Preset olarak kaydet…";
            _savePreset.Kind = ButtonKind.Primary;
            _defaults.Text = "Varsayılanlara dön";
            _defaults.Kind = ButtonKind.Secondary;
            _label.AccessibleName = "Etiket";
            _label.MaxLength = 100;
            _tips.SetToolTip(_savePreset, UiTerms.PresetVsComboItemTip);
            _tips.SetToolTip(_defaults, "Parametreleri ve zarfı efektin varsayılanlarına çeker (tek Geri Al adımı).");

            // Parametre paneli kart içinde durur: kendi içinde kaydırmaz, yüksekliğini içeriğe eşitler; zarf kartı ayrı kart olur
            _panel.EnvelopeExternal = true;
            _panel.FitToContent = true;
            _panel.SweepButtons = true;
            _panel.ShowKeyframes = true;   // G70
            _panel.Dock = DockStyle.Top;
            _envelopeCard = _panel.EnvelopeCard;

            BuildCommonCard();

            _noParams.Text = "Bu efektin ayarlanabilir parametresi yok.";
            _noParams.ForeColor = UiTheme.MutedText;
            _noParams.Dock = DockStyle.Top;
            _noParams.Height = UiTheme.ControlHeight;
            _noParams.TextAlign = ContentAlignment.MiddleLeft;
            _noParams.Visible = false;
            _paramsCard.HeaderText = "Parametreler";
            _paramsCard.Collapsible = true;
            _paramsCard.Controls.Add(_noParams);
            _paramsCard.Controls.Add(_panel);

            _envelopeCard.HeaderText = "Zarf";
            _envelopeCard.Collapsible = true;

            // Kartlar birer sarmalayıcıda durur: sarmalayıcının alt dolgusu kartlar arası boşluktur (Space2)
            WrapCard(_commonHost, _commonCard);
            WrapCard(_paramsHost, _paramsCard);
            WrapCard(_envelopeHost, _envelopeCard);
            _modCard.HeaderText = "Modülasyon (müziğe bağla)";
            _modCard.Collapsible = true;
            _modCard.Controls.Add(_modSection);
            WrapCard(_modHost, _modCard);
            _musicButton.Dock = DockStyle.Fill;
            _musicHost.Dock = DockStyle.Top;
            _musicHost.Padding = new Padding(0, 0, 0, UiTheme.Space2);
            _musicHost.Height = UiTheme.ControlHeight + UiTheme.Space2;
            _musicHost.Controls.Add(_musicButton);
            _tips.SetToolTip(_musicButton, "Efektin ana parametresini müziğin vuruşlarına bağlar: her vuruşta tepe yapıp sönen bir etki (miktar = aralığın yarısı, sönüm 180 ms). Ayrıntı: Modülasyon kartı.");
            BuildStylesCard();
            WrapCard(_stylesHost, _stylesCard);
            // Dock = Top: SON eklenen en üstte → görsel sıranın tersiyle ekle
            _scroll.Controls.Add(_envelopeHost);
            _scroll.Controls.Add(_modHost);
            _scroll.Controls.Add(_maskCard);   // G70
            _scroll.Controls.Add(_paramsHost);
            _scroll.Controls.Add(_stylesHost);
            _scroll.Controls.Add(_commonHost);
            _scroll.Controls.Add(_musicHost);
            BuildKeyHost();
            _scroll.Controls.Add(_keyHost);   // en üstte: Damlalık / Otomatik renk
            _scroll.Dock = DockStyle.Fill;
            _scroll.AutoScroll = true;

            // Alt düğmeler alt alta: "Preset olarak kaydet…" (birincil) üstte, "Varsayılanlara dön" altta; araları Space2
            _buttons.Dock = DockStyle.Bottom;
            _buttons.Padding = new Padding(0, UiTheme.Space2, 0, 0);
            _savePreset.Dock = DockStyle.Top;
            _defaults.Dock = DockStyle.Top;
            _buttonGap.Dock = DockStyle.Top;
            _buttonGap.Height = UiTheme.Space2;
            _savePreset.Height = UiTheme.ControlHeight;
            _defaults.Height = UiTheme.ControlHeight;
            _buttons.Controls.Add(_defaults);       // Dock = Top: son eklenen en üstte
            _buttons.Controls.Add(_buttonGap);
            _buttons.Controls.Add(_savePreset);
            UpdateButtonsHeight();

            // Dock sırası: Fill önce, kenarlar sonra (son eklenen en üstte)
            _content.Dock = DockStyle.Fill;
            _content.Controls.Add(_scroll);
            _content.Controls.Add(_buttons);
            _content.Controls.Add(_warning);
            _content.Controls.Add(_header);
            Controls.Add(_content);
            Controls.Add(_emptyLabel);
            Padding = new Padding(UiTheme.Space1);

            _panel.ValuesChanged += OnPanelValuesChanged;
            _panel.ContentHeightChanged += (s, e) => LayoutCards();
            // Kart açılırken CardPanel çocukları "daraltmadan önceki" görünürlüğe döndürür; o sırada değişen ipuçlarını yeniden eşle
            _commonCard.CollapsedChanged += (s, e) =>
            {
                if (!_commonCard.Collapsed) { _mixHint.Visible = _mixHintOn; _intensityHint.Visible = _intensityHintOn; _seedRow.Visible = _advanced.Expanded; ApplyGeneratorRows(); }
                LayoutCards();
            };
            _paramsCard.CollapsedChanged += (s, e) => { if (!_paramsCard.Collapsed) _noParams.Visible = _noParamsOn; LayoutCards(); };
            _envelopeCard.CollapsedChanged += (s, e) => LayoutCards();
            _modCard.CollapsedChanged += (s, e) => LayoutCards();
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
            _intensityRow.PrevButton.Click += (s, e) => GoToKey("intensity", false);
            _intensityRow.NextButton.Click += (s, e) => GoToKey("intensity", true);
            _mixRow.KeyButton.Click += (s, e) => ToggleKey("mix");
            _mixRow.PrevButton.Click += (s, e) => GoToKey("mix", false);
            _mixRow.NextButton.Click += (s, e) => GoToKey("mix", true);
            _panel.ValueStarted += (s, e) => { _gesture = NewGesture(); };
            _panel.ValueCommitted += (s, e) => { _gesture = null; };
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
            _stylesCard.CollapsedChanged += (s, e) => LayoutCards();
            _advanced.Click += (s, e) => SetAdvancedExpanded(!_advanced.Expanded);
            _panel.SweepRequested += OnSweepRequested;
            _panel.UserInteraction += (s, e) => StopSweep();
            foreach (ScrubSlider c in new[] { _start, _duration, _intensity, _mix, _seed }) c.InteractionStarted += (s, e) => StopSweep();
            _label.InnerTextBox.Validated += (s, e) => SendLabel();
            _label.InnerTextBox.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SendLabel(); } };
            _defaults.Click += (s, e) => ResetDefaults();
            _savePreset.Click += (s, e) => SavePreset();

            ShowEmpty();
        }

        /// <summary>G63: Damlalık + Otomatik renk (yan yana), ipucu satırı, "← Klip ayarlarına dön". Dock = Top: son eklenen en üstte.</summary>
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
            _tips.SetToolTip(_eyedropper, "Önizlemede zemin rengine tıklayın: anahtar rengi o pikselin (efektsiz) rengi olur. Esc iptal eder.");
            _tips.SetToolTip(_autoColor, "Karenin kenar şeridinde en sık görülen rengi bulup anahtar rengi yapar (oynatma çizgisindeki kare).");
            _tips.SetToolTip(_keyBack, "Klibin katman ayarlarına (konum, ölçek, Arka plan kartı) geri dön.");
            _eyedropper.Click += (s, e) => { var h = EyedropperRequested; if (h != null && _itemId != null) h(_itemId); };
            _autoColor.Click += (s, e) => { var h = AutoKeyColorRequested; if (h != null && _itemId != null) h(_itemId); };
            _keyBack.Click += (s, e) => { var h = BackToClipRequested; if (h != null && _itemId != null) h(_itemId); };
        }

        /// <summary>
        /// Üstteki satır: renk anahtarında Damlalık + Otomatik renk + ipucu + dönüş; başka bir KLİP efektinde yalnız "← Klip ayarlarına dön"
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

        /// <summary>G59-b: "Başlangıç" satırı gösteriliyor mu (üretici öğesinde hayır).</summary>
        public bool StartRowShown { get { return !_isGenerator; } }
        /// <summary>G59-b: "Karışım modu" satırı gösteriliyor mu (üretici öğesinde hayır).</summary>
        public bool BlendRowShown { get { return !_isGenerator; } }
        /// <summary>G59-b: "Zarf" kartı gösteriliyor mu (üretici öğesinde hayır).</summary>
        public bool EnvelopeCardShown { get { return _paramsShown && !_isGenerator; } }
        /// <summary>Test/tanı: gizlenen satırların denetimleri.</summary>
        public Control StartRow { get { return _startRow; } }
        public Control BlendRow { get { return _blendRow; } }
        public Panel EnvelopeHost { get { return _envelopeHost; } }

        private void ApplyGeneratorRows()
        {
            if (!_commonCard.Collapsed) { _startRow.Visible = _blendRow.Visible = _durationRow.Visible = _untilEndRow.Visible = !_isGenerator; }
        }

        /// <summary>G63: renk anahtarı kartı görünür mü (seçili öğe colorkey ise).</summary>
        public bool KeyCardShown { get { return _keyShown; } }
        public RoundButton EyedropperButton { get { return _eyedropper; } }
        public RoundButton AutoColorButton { get { return _autoColor; } }
        public RoundButton BackToClipButton { get { return _keyBack; } }
        public string KeyHintText { get { return _keyShown ? _keyHint.Text : null; } }
        /// <summary>G63: Damlalık düğmesine basıldı (efekt öğesi kimliği); EditorForm önizleme kipini açar.</summary>
        public event Action<string> EyedropperRequested;
        /// <summary>G63: "Otomatik renk" (efekt öğesi kimliği); EditorForm kenardan rengi bulup setParam gönderir.</summary>
        public event Action<string> AutoKeyColorRequested;
        /// <summary>G63: "← Klip ayarlarına dön" (efekt öğesi kimliği).</summary>
        public event Action<string> BackToClipRequested;

        /// <summary>G63: EditorForm damlalığı açınca/kapatınca düğme metni ve ipucu (hint null = varsayılan).</summary>
        public void SetEyedropperActive(bool active, string hint = null)
        {
            _eyedropper.Text = active ? EyedropperActiveText : EyedropperText;
            _keyHint.Text = hint ?? (active ? EyedropperHintText : KeyDefaultHint);
        }

        // ---------------------------------------------------------------- Dış yüz (form + sandbox)

        /// <summary>Başlık şeridindeki metin: "fx_2 · Flaş" (kimlik + efekt adı).</summary>
        public string TitleText { get { return _titleText; } }
        /// <summary>G64: başlıktaki maliyet rozetinin dikdörtgeni (ölçülmediyse boş) ve ms değeri (-1 = yok). Test/tanı için.</summary>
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
        /// <summary>G57-B: "Karışım modu" kutusu (0 = Efektin kendi, 1..8 = BlendModes.Names).</summary>
        public RoundComboBox BlendBox { get { return _blendBox; } }
        /// <summary>G57-B: "Hazır stiller" kartının stil kartları (efektin stili yoksa boş).</summary>
        public IList<Control> StyleCards { get { var l = new List<Control>(); foreach (StyleCard c in _strip.Cards) l.Add(c); return l; } }
        /// <summary>G57-B: metinli "Rastgele (zar)" düğmesi.</summary>
        public RoundButton RandomButton { get { return _random; } }
        /// <summary>G57-B: "Hazır stiller" kartı görünüyor mu?</summary>
        public bool StylesShown { get { return _stylesShown; } }
        public CardPanel StylesCard { get { return _stylesCard; } }
        /// <summary>"Güç" (belgede intensity).</summary>
        public ScrubSlider IntensityBox { get { return _intensity; } }
        /// <summary>"Görünürlük %" (0–100 gösterilir; belgede mix = değer / 100).</summary>
        public ScrubSlider MixBox { get { return _mix; } }
        public ScrubSlider SeedBox { get { return _seed; } }
        // ---- G70
        /// <summary>G70: "Süre (ms)" (efektin toplam süresi; "Sona kadar" açıkken pasif).</summary>
        public ScrubSlider DurationBox { get { return _duration; } }
        /// <summary>G70: "Sona kadar" anahtarı (belgede untilEnd).</summary>
        public ToggleSwitch UntilEndSwitch { get { return _untilEnd; } }
        /// <summary>G70: "Güç" satırının ipucu (üst sınır 4'ten küçükse); görünmüyorsa null.</summary>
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
        /// <summary>G70: "← Klip ayarlarına dön" satırı görünüyor mu (klip efekti ya da renk anahtarı).</summary>
        public bool ClipBackShown { get { return _clipBackOnly || _keyShown; } }
        public RoundInputBox LabelBox { get { return _label; } }
        public RoundButton DefaultsButton { get { return _defaults; } }
        public RoundButton SavePresetButton { get { return _savePreset; } }
        public IconButton NewSeedButton { get { return _newSeed; } }
        /// <summary>"Gelişmiş" bölümü (tohum) açık mı? Varsayılan kapalı.</summary>
        public bool AdvancedExpanded { get { return _advanced.Expanded; } set { SetAdvancedExpanded(value); } }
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
            _savePreset.Visible = _canSavePreset;
            UpdateButtonsHeight();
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
            bool same = _sweep.IsRunning && _sweep.ParamName == e.ParamName && _sweep.ItemId == _itemId;
            _sweep.Stop();
            if (same) return;   // aynı satırın Göster'ine yeniden basıldı: yalnız durdur
            string name = e.ParamName;
            _sweep.Start(_itemId, name, e.Minimum, e.Maximum, v => _panel.SetSweepVisual(name, true, v));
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
            if (itemId != _itemId) { StopSweep(); _gesture = null; }
            _itemId = itemId;
            LoadFromDocument();
        }

        /// <summary>Belge değişti (Session.Changed). Kendi komutumuzsa yok sayılır; değilse yalnız farklıysa yeniden kurulur.</summary>
        public void OnDocumentChanged()
        {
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

        /// <summary>"Müziğe bağla": efektin ana parametresine vuruş modülatörü (setModulator komutu; tek geri al adımı).</summary>
        public void ConnectToMusic()
        {
            string target = _modSection.ConnectToMusic();
            if (target != null) _report("Müziğe bağlandı: " + target + " her vuruşta tepe yapıyor (ses analizi gerekir: vfxcli analyze).", false);
        }

        // ---------------------------------------------------------------- Yükleme

        private void ShowEmpty()
        {
            _maskCard.Bind(null);
            _content.Visible = false;
            _emptyLabel.Visible = true;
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
            _savePreset.Visible = _canSavePreset && !_isGenerator;   // üretici "hazır ayar" olamaz (efekt olarak eklenemez)
            UpdateButtonsHeight();
            EffectDescriptor desc = _effects.Resolve(item.Effect);
            string name = desc != null ? desc.Meta.Name : item.Effect;
            _titleText = item.Id + " · " + name;
            _header.SetContent(name, ownerClip != null ? item.Id + " · " + ownerClip.Id + " klibi" : item.Id, UiTheme.CategoryColor(desc != null ? desc.Meta.Category : null));
            _header.SetCost(_effects, item.Effect);   // G64: maliyet rozeti (ilk gösterimde arka planda ölçülür)
            _modSection.Attach(_session, _effects, () => _playheadMs(), (t, err) => _report(t, err));
            if (_modSection.OwnerId == _itemId) _modSection.Reload(); else _modSection.Bind(_itemId);

            _loading = true;
            try
            {
                MediaRef media = _session.Document.Media;
                _start.Maximum = media != null ? Math.Max(0, media.DurationMs - 1) : int.MaxValue;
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
                _warning.Text = "Bu öğenin efekti ('" + item.Effect + "') kaynakta yok (silinmiş kullanıcı efekti olabilir). Parametreler salt okunur; öğeyi silebilir ya da başka efekt ekleyebilirsiniz.";
                _warning.Visible = true;
                _paramsShown = false;
                _paramsHost.Visible = false;
                _maskShown = false;
                _maskCard.Visible = false;
                _maskCard.Bind(null);
                _stylesShown = false;
                _stylesHost.Visible = false;
                _envelopeHost.Visible = false;
                _defaults.Enabled = false;
                _savePreset.Enabled = false;
                _lastValues = null;
                LayoutCards();
                return;
            }

            _warning.Visible = false;
            _paramsShown = true;
            _paramsHost.Visible = true;
            _envelopeHost.Visible = !_isGenerator;
            _defaults.Enabled = true;
            _savePreset.Enabled = true;
            _maskShown = !_isGenerator;   // üreticide maske KLİBİN alanıdır (katman denetçisi)
            _maskCard.Visible = _maskShown;
            _maskCard.Bind(_maskShown ? _itemId : null);
            BindPanel(desc, item);
            BindStyles(desc);
            _lastHead = long.MinValue;
            RefreshKeyframeUi();
            LayoutCards();
        }

        // ---------------------------------------------------------------- G70: Güç sınırı, süre, keyframe

        public const string UntilEndText = "Sona kadar";
        private const int MaxDurationMs = 60000;
        private const int DurationSoftMaxMs = 10000;
        private static readonly Regex IntensityUniformRegex = new Regex(@"^\s*uniform\s+float\s+uIntensity\s*;", RegexOptions.Multiline);

        /// <summary>"Güç" kaydırıcısının üst sınırı = efektin intensityMax'ı; sınır 4'ten küçükse (ya da shader Güç'ü hiç okumuyorsa) yazılı ipucu.</summary>
        private void ApplyIntensityLimit(EffectDescriptor desc, EffectItem item)
        {
            double max = desc != null ? desc.IntensityMax : EffectDescriptor.DefaultIntensityMax;
            bool dead = desc != null && !IntensityUniformRegex.IsMatch(desc.Sksl);   // ör. gradyan üreticisi: Güç görüntüye hiç girmiyor
            _intensity.Maximum = max;
            _intensity.Enabled = !dead;
            _intensity.Description = "Genel şiddet çarpanı: 0 = etkisiz, 1 = normal, " + max.ToString("0.##", CultureInfo.CurrentCulture) + " = en güçlü.";
            _intensityHintOn = dead || max < EffectDescriptor.DefaultIntensityMax;
            if (dead)
                _intensityHint.Text = (_isGenerator ? "Bu üreticide" : "Bu efektte") + " Güç etkisi yok. Görünüm için parametreleri ya da Görünürlük'ü kullan.";
            else if (_intensityHintOn)
                _intensityHint.Text = "Bu efektte Güç en çok %" + Math.Round(max * PercentScale).ToString(CultureInfo.InvariantCulture) + ". Daha güçlü etki için parametreleri artır.";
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
            else Report((command == "setKeyframe" ? "Keyframe eklendi: " : "Keyframe kaldırıldı: ") + KeyLabel(path) + " (efektin " + local.ToString(CultureInfo.InvariantCulture) + " ms'si).", false);
            LoadFromDocument();
        }

        private string KeyLabel(string path)
        {
            if (path == "intensity") return "Güç";
            if (path == "mix") return "Görünürlük";
            string name = path.StartsWith("params.", StringComparison.Ordinal) ? path.Substring(7) : path;
            return _panel.GetLabelText(name) ?? name;
        }

        /// <summary>◀ ▶: o yolun önceki / sonraki anahtarına oynatma çizgisini taşır.</summary>
        private void GoToKey(string path, bool next)
        {
            EffectItem item = CurrentItem;
            List<Keyframe> keys;
            if (item == null || !item.Animations.TryGetValue(path, out keys) || keys.Count == 0) { Report("Bu alanda keyframe yok: ◆ ile ekleyin.", false); return; }
            long local = LocalMs(item);
            Keyframe target = next ? keys.FirstOrDefault(k => k.TMs > local) : keys.LastOrDefault(k => k.TMs < local);
            if (target == null) { Report(next ? "Sonraki keyframe yok." : "Önceki keyframe yok.", false); return; }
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

            if (commands.Count == 0) { Report("Bütün parametreler anahtarlı: değişiklik yok.", false); return; }

            // Tek Batch = tek Geri Al. Tek komutluysa (parametresiz efekt) ExecuteBatch yine tek adımdır.
            _executing = true;
            CommandResult result;
            try { result = _session.ExecuteBatch(commands); }
            finally { _executing = false; }

            if (!result.Ok) { Report(EffectListView.ErrorText(result), true); return; }
            LoadFromDocument();
            Report(skipped == 0 ? "Varsayılanlara dönüldü." : "Varsayılanlara dönüldü (" + skipped + " anahtarlı parametre değişmedi).", false);
        }

        // ---------------------------------------------------------------- Preset olarak kaydet

        private void SavePreset()
        {
            if (_itemId == null || _library == null) return;
            EffectItem item = _session.Document.FindItem(_itemId);
            if (item == null) return;
            EffectDescriptor desc = _effects.Resolve(item.Effect);
            string suggestion = !string.IsNullOrEmpty(item.Label) ? item.Label : (desc != null ? desc.Meta.Name : item.Effect);

            string name = AskName(suggestion);
            if (name == null) return;

            try
            {
                var result = _library.SaveItemAsPreset(item, name);
                string message = (result.Message ?? "").Replace("\r", "").Replace("\n", " ");
                Report(result.Success ? (message.Length > 0 ? message : "Preset kaydedildi.") : message, !result.Success);
                if (result.Success)
                {
                    var handler = PresetSaved;
                    if (handler != null) handler(this, EventArgs.Empty);
                }
            }
            catch (Exception ex)
            {
                Report("Preset kaydedilemedi: " + ex.Message, true);
            }
        }

        /// <summary>Küçük ad diyaloğu (InputBox yerine kodla kurulmuş; yalnız UiTheme değerleri).</summary>
        private string AskNameDialog(string suggestion)
        {
            using (var dlg = new Form())
            {
                UiTheme.Apply(dlg);
                dlg.Text = "Preset olarak kaydet";
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.MinimizeBox = false;
                dlg.MaximizeBox = false;
                dlg.ShowInTaskbar = false;
                dlg.Padding = new Padding(UiTheme.Space3);
                dlg.ClientSize = new Size(UiTheme.SidePanelWidth, UiTheme.ControlHeight * 3 + UiTheme.Space3 * 2 + UiTheme.Space2);

                var prompt = new Label { Text = "Preset adı:", Dock = DockStyle.Top, Height = UiTheme.ControlHeight, TextAlign = ContentAlignment.MiddleLeft };
                var box = new RoundInputBox { Text = suggestion, Dock = DockStyle.Top, MaxLength = 100, AccessibleName = "Preset adı" };
                var ok = new RoundButton { Text = "Kaydet", Kind = ButtonKind.Primary, DialogResult = DialogResult.OK, Dock = DockStyle.Right, Width = UiTheme.ButtonWidth };
                var cancel = new RoundButton { Text = "Vazgeç", Kind = ButtonKind.Secondary, DialogResult = DialogResult.Cancel, Dock = DockStyle.Right, Width = UiTheme.ButtonWidth };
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

        /// <summary>"Hazır stiller" kartı: efektin stil kartları (StyleStrip, yazılı başlıkla) + metinli "Rastgele (zar)" düğmesi. Tek tık = tek komut = tek Ctrl+Z.</summary>
        private void BuildStylesCard()
        {
            _stylesCard.HeaderText = "Hazır stiller";
            _stylesCard.Collapsible = true;
            _random.Dock = DockStyle.Top;
            _random.Height = UiTheme.ControlHeight;
            _strip.Dock = DockStyle.Top;
            _tips.SetToolTip(_random, "Efektin zar işaretli ayarlarına yeni rastgele değerler verir; aynı sıradaki basış aynı sonucu verir. Tek Geri Al adımı.");
            var gap = new Panel { Dock = DockStyle.Top, Height = UiTheme.Space2 };
            // Dock = Top: son eklenen en üstte → görsel sıra: şerit, boşluk, düğme
            _stylesCard.Controls.Add(_random);
            _stylesCard.Controls.Add(gap);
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
            bool hasDice = false;
            foreach (EffectParam p in desc.Params) if (p.HasDice) hasDice = true;
            _strip.Bind(desc, s =>
            {
                var o = new JObject { ["params"] = s.ParamsJson(desc) };
                if (s.Envelope != null) o["envelope"] = (JObject)s.Envelope.DeepClone();
                return o.ToString(Newtonsoft.Json.Formatting.None);
            });
            _strip.DiceButton.Visible = false;   // simge-düğme yerine metinli "Rastgele (zar)" kullanılır
            _random.Visible = hasDice;
            _stylesShown = desc.Styles.Count > 0 || hasDice;
            _stylesHost.Visible = _stylesShown;
        }

        private void BuildCommonCard()
        {
            _blendBox.AccessibleName = "Karışım modu";
            _blendBox.Items.Add("Efektin kendi");
            foreach (string n in BlendModes.Names) _blendBox.Items.Add(BlendModes.Label(n));
            _commonCard.HeaderText = "Ortak ayarlar";
            _commonCard.Collapsible = true;

            // Tohum satırı "Gelişmiş" bölümünde: kaydırma alanı + zar düğmesi yan yana (varsayılan kapalı)
            _seedRow = new ParamPanel.ScrubLine(_seed, _newSeed);
            _seedRow.Visible = false;

            _mixHint.Text = "Görünürlük 0 = efekt görünmez";
            _mixHint.ForeColor = UiTheme.Warning;
            _mixHint.Dock = DockStyle.Top;
            _mixHint.Height = UiTheme.CardTextLineHeight;
            _mixHint.Visible = false;
            _mix.ValueChanged += (s, e) => { SetMixHint(); LayoutCards(); };

            _startRow = new ParamPanel.ScrubLine(_start, null);
            _durationRow = new ParamPanel.ScrubLine(_duration, null);
            _untilEndRow = new ParamRow(UntilEndText, "Açık: efekt videonun (klip efektinde klibin) sonuna kadar sürer; süre uzayıp kısaldıkça kendiliğinden uyar.", _untilEnd, _untilEnd.Width, null);
            _intensityRow = new KeyframeRow(_intensity, null, _tips);
            _mixRow = new KeyframeRow(_mix, null, _tips);
            _intensityHint.ForeColor = UiTheme.MutedText;
            _intensityHint.Dock = DockStyle.Top;
            _intensityHint.Height = UiTheme.CardTextLineHeight * 2 + UiTheme.Space2;
            _intensityHint.Visible = false;
            _blendRow = new ParamRow("Karışım modu", "Efektin sonucunun altındaki görüntüyle birleşme biçimi. 'Efektin kendi' = efektin varsayılanı (ışık efektleri Topla/Ekran kullanır).", _blendBox, 0, null);
            var items = new List<Control>
            {
                _startRow,
                _durationRow,
                _untilEndRow,
                _intensityRow,
                _intensityHint,
                _mixRow,
                _mixHint,
                _blendRow,
                new ParamRow("Etiket", "Zaman çizgisinde ve listede görünen kısa ad.", _label, 0, null),
                _advanced,
                _seedRow
            };
            _commonItems.AddRange(items);
            for (int i = items.Count - 1; i >= 0; i--) _commonCard.Controls.Add(items[i]);
        }

        private void SetMixHint()
        {
            _mixHintOn = _mix.Value == 0;
            _mixHint.Visible = _mixHintOn;
        }

        private void SetAdvancedExpanded(bool expanded)
        {
            _advanced.Expanded = expanded;
            _seedRow.Visible = expanded;
            LayoutCards();
        }

        private void SetNoParams()
        {
            _noParamsOn = _panel.FloatRowCount + _panel.ColorRowCount == 0;
            _noParams.Visible = _noParamsOn;
        }

        private static void WrapCard(Panel host, CardPanel card)
        {
            host.Dock = DockStyle.Top;
            host.Padding = new Padding(0, 0, 0, UiTheme.Space2);
            card.Dock = DockStyle.Fill;
            host.Controls.Add(card);
        }

        private void UpdateButtonsHeight()
        {
            bool save = _canSavePreset && !_isGenerator;
            _buttonGap.Visible = save;
            int rows = save ? 2 : 1;
            _buttons.Height = _buttons.Padding.Vertical + rows * UiTheme.ControlHeight + (rows - 1) * UiTheme.Space2;
        }

        /// <summary>Kart yüksekliği: açıksa kart dolgusu + içerik, kapalıysa yalnız başlık şeridi.</summary>
        private static int CardHeight(CardPanel card, int contentHeight)
        {
            return card.Collapsed ? card.HeaderHeight + UiTheme.Space1 : card.Padding.Vertical + contentHeight;
        }

        /// <summary>Üç kartın yüksekliğini içerikten hesaplar ve kaydırma alanını ayarlar.</summary>
        private void LayoutCards()
        {
            DockOrder.Keep(_commonCard, _commonItems);   // G70: ilk kez gösterilen gizli satır sırayı bozmasın
            int commonContent = 0;
            foreach (Control c in _commonItems)
            {
                if (ReferenceEquals(c, _mixHint) && !_mixHintOn) continue;
                if (ReferenceEquals(c, _seedRow) && !_advanced.Expanded) continue;
                if (ReferenceEquals(c, _intensityHint) && !_intensityHintOn) continue;
                if (_isGenerator && (ReferenceEquals(c, _startRow) || ReferenceEquals(c, _blendRow) || ReferenceEquals(c, _durationRow) || ReferenceEquals(c, _untilEndRow))) continue;
                commonContent += c.Height;
            }
            int paramsContent = _panel.ParamsHeight + (_noParamsOn ? _noParams.Height : 0);

            int total = 0;
            total += SetHostHeight(_commonHost, CardHeight(_commonCard, commonContent));
            int stylesContent = _stylesShown ? _strip.HeightForWidth(Math.Max(1, _stylesCard.Width - _stylesCard.Padding.Horizontal)) + UiTheme.Space2 + (_random.Visible ? _random.Height : 0) : 0;
            if (_stylesShown) total += SetHostHeight(_stylesHost, CardHeight(_stylesCard, stylesContent));
            total += SetHostHeight(_paramsHost, CardHeight(_paramsCard, paramsContent));
            total += SetHostHeight(_modHost, CardHeight(_modCard, _modSection.Height));
            if (!_isGenerator) total += SetHostHeight(_envelopeHost, CardHeight(_envelopeCard, _panel.EnvelopeCardHeight - _envelopeCard.Padding.Vertical));
            if (_paramsShown) total += _musicHost.Height;
            if (_maskShown) total += _maskCard.Height;
            if (_keyShown || _clipBackOnly) total += _keyHost.Height;
            _scroll.AutoScrollMinSize = new Size(0, total);
        }

        private int SetHostHeight(Panel host, int cardHeight)
        {
            if (!ReferenceEquals(host, _commonHost) && !_paramsShown) return 0;
            int h = cardHeight + host.Padding.Vertical;
            if (host.Height != h) host.Height = h;
            return h;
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

        // ---------------------------------------------------------------- "Gelişmiş" açılır başlığı

        /// <summary>Tıklanınca altındaki bölümü açan/kapatan ince satır: "▸ Gelişmiş" / "▾ Gelişmiş" (MutedText, sola yaslı).</summary>
        private sealed class DisclosureRow : Control, IThemeAware
        {
            private bool _expanded;
            private bool _hover;

            public DisclosureRow()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                         | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
                Dock = DockStyle.Top;
                Height = UiTheme.ControlHeight;
                Cursor = Cursors.Hand;
                TabStop = true;
                AccessibleRole = AccessibleRole.OutlineButton;
            }

            public bool Expanded
            {
                get { return _expanded; }
                set { _expanded = value; Invalidate(); }
            }

            public void ApplyTheme() { Invalidate(); }

            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }
            protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
            protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                base.OnKeyDown(e);
                if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { OnClick(EventArgs.Empty); e.Handled = true; }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(RoundRect.ParentBack(this));
                const TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding
                    | TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis;
                string text = (_expanded ? "▾ " : "▸ ") + Text;
                Color color = _hover || (Focused && ShowFocusCues) ? UiTheme.Text : UiTheme.MutedText;
                TextRenderer.DrawText(g, text, UiTheme.BoldFont, new Rectangle(0, 0, Width, Height), color, flags);
            }
        }

        // ---------------------------------------------------------------- Başlık şeridi

        /// <summary>
        /// Seçili öğenin başlığı: solda kategori renginde ince şerit, efekt adı (kalın), sağda "fx_2" (soluk).
        /// Renk anlamlıdır: zaman çizgisindeki çubukla aynı kategori rengi.
        /// </summary>
        private sealed class HeaderStrip : Control, IThemeAware
        {
            private string _name = string.Empty;
            private string _id = string.Empty;
            private Color _color = Color.Empty;
            // G64: efekt maliyet rozeti (ölçülene kadar yok)
            private IEffectSource _costSource;
            private string _costCode;
            private readonly ToolTip _costTip = new ToolTip();

            /// <summary>Rozetin gösterildiği dikdörtgen (ölçülmediyse boş). Test/tanı için.</summary>
            public Rectangle BadgeRect { get; private set; }
            public double CostMs { get; private set; } = -1;

            public void SetCost(IEffectSource source, string code)
            {
                _costSource = source;
                _costCode = code;
                EffectCost.Measured -= OnMeasured;
                EffectCost.Measured += OnMeasured;
                EffectCost.Request(source, code);
                Invalidate();
            }

            private void OnMeasured(string code)
            {
                if (!IsDisposed && code == _costCode) Invalidate();
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) { EffectCost.Measured -= OnMeasured; _costTip.Dispose(); }
                base.Dispose(disposing);
            }

            public HeaderStrip()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                         | ControlStyles.ResizeRedraw, true);
                Height = UiTheme.ControlHeight + UiTheme.Space1;
            }

            public void SetContent(string name, string id, Color categoryColor)
            {
                _name = name ?? string.Empty;
                _id = id ?? string.Empty;
                _color = categoryColor;
                AccessibleName = _id + " · " + _name;
                Invalidate();
            }

            public void ApplyTheme() { Invalidate(); }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(RoundRect.ParentBack(this));
                RoundRect.Smooth(g);

                float stripTop = UiTheme.Space1, stripHeight = Height - UiTheme.Space1 - UiTheme.Space1;
                if (!_color.IsEmpty)
                    RoundRect.Fill(g, new RectangleF(0, stripTop, UiTheme.CardStripWidth, stripHeight), UiTheme.CardStripWidth / 2f, _color);

                const TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding
                    | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
                int left = UiTheme.CardStripWidth + UiTheme.Space2;
                int idWidth = TextRenderer.MeasureText(_id, UiTheme.BodyFont, new Size(int.MaxValue, Height), flags & ~TextFormatFlags.EndEllipsis).Width;
                var idRect = new Rectangle(Width - idWidth, 0, idWidth, Height);
                int nameRight = idRect.Left - UiTheme.Space2;
                double ms;
                BadgeRect = Rectangle.Empty;
                CostMs = -1;
                if (_costCode != null && EffectCost.TryGet(_costSource, _costCode, out ms))
                {
                    Rectangle badge = CostBadge.DrawRight(g, new Rectangle(0, 0, nameRight, Height), ms);
                    BadgeRect = badge;
                    CostMs = ms;
                    nameRight = badge.Left - UiTheme.Space2;
                    if (_costTip.GetToolTip(this) != CostBadge.Tooltip) _costTip.SetToolTip(this, CostBadge.Tooltip);
                }
                var nameRect = new Rectangle(left, 0, Math.Max(0, nameRight - left), Height);
                TextRenderer.DrawText(g, _name, UiTheme.HeaderFont, nameRect, UiTheme.Text, flags | TextFormatFlags.Left);
                TextRenderer.DrawText(g, _id, UiTheme.BodyFont, idRect, UiTheme.MutedText, flags | TextFormatFlags.Right);
            }
        }
    }
}
