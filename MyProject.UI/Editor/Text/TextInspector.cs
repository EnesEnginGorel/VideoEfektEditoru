using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI.Controls;
using MyProject.UI.Presets;
using MyProject.UI.Theme;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// Yazı denetçisi (G44): seçili yazı öğesinin metni, konumu, hazır stilleri ve biçimi. ItemInspector'ın (efekt) yerine EditorForm gösterir.
    /// İŞ MANTIĞI YOK: her değişiklik bir EditorSession komutu (setText / setTransform / setKeyframe / setTextStyle / applyTextStyle / splitWords / importSrt).
    ///
    /// G71: konum, boyut ve döndürme satırlarında ◀ ◆ ▶ vardır ve LayerInspector ile aynı yazma kuralını (PropertyEdit) kullanır; satırlar oynatma
    /// çizgisindeki değeri gösterir. "Gelişmiş" kartı (başta kapalı) stilin kalan alanlarını taşır (Bkz. TextInspector.Advanced.cs, Keys.cs).
    ///
    /// GERİ BESLEME DÖNGÜSÜ (ItemInspector ile aynı): kendi komutumuz Session.Changed'i tetikler; denetçi komut çalışırken (_executing) değişimi YOK sayar,
    /// yoksa sürüklenen kaydırıcı elimizden kayar. Geri al/yinele ya da başka yoldan değişince değerler belgeden yeniden okunur.
    /// Metin kutusu: yazdıkça değil, 300 ms durulunca TEK komut (setText); komut zaten art arda yazımı tek geri al adımında birleştirir.
    /// </summary>
    public partial class TextInspector : UserControl, ITabbedInspector
    {
        private const int TextDebounceMs = 300;

        private static readonly string[] FontNames = TextStyleSpec.Fonts;
        private static string[] FontLabels { get { return new[] { "Inter", "Noto Sans", UiText.T("textInsp.fontAnton"), UiText.T("textInsp.fontBebas") }; } }
        private static string[] AnimLabels { get { return new[] { UiText.T("common.none"), UiText.T("textInsp.animFade"), "Pop", UiText.T("textInsp.animSlideUp"), UiText.T("textInsp.animSlideDown"), UiText.T("textInsp.animType"), UiText.T("textInsp.animWordPop"), UiText.T("textInsp.animPopShake") }; } }
        private static readonly string[] AnimKinds = { null, "fade", "pop", "slideUp", "slideDown", "typewriter", "wordPop", "popShake" };

        private readonly Label _emptyLabel = new Label();
        private readonly Panel _content = new Panel();
        private readonly InspectorHeader _header = new InspectorHeader();
        private readonly Panel _scroll = new SmoothScrollPanel();   // G98: ince kaydırma tutamağı

        private readonly RoundInputBox _text = new RoundInputBox { Multiline = true };
        private readonly ScrubSlider _x = new ScrubSlider();
        private readonly ScrubSlider _y = new ScrubSlider();
        private readonly ScrubSlider _scaleBox = new ScrubSlider();
        private readonly TextStyleStrip _strip = new TextStyleStrip();
        private readonly RoundComboBox _font = new RoundComboBox();
        private readonly SegmentedTabs _weight = new SegmentedTabs();
        private readonly ScrubSlider _size = new ScrubSlider();
        private readonly ColorSwatch _color = new ColorSwatch();
        private readonly SegmentedTabs _align = new SegmentedTabs();
        private readonly SegmentedTabs _case = new SegmentedTabs();
        private readonly ToggleSwitch _strokeOn = new ToggleSwitch();
        private readonly ScrubSlider _strokeWidth = new ScrubSlider();
        private readonly ColorSwatch _strokeColor = new ColorSwatch();
        private readonly ToggleSwitch _shadowOn = new ToggleSwitch();
        private readonly ScrubSlider _shadowBlur = new ScrubSlider();
        private readonly ToggleSwitch _boxOn = new ToggleSwitch();
        private readonly ScrubSlider _boxOpacity = new ScrubSlider();
        private readonly RoundComboBox _inKind = new RoundComboBox();
        private readonly ScrubSlider _inMs = new ScrubSlider();
        private readonly RoundComboBox _outKind = new RoundComboBox();
        private readonly ScrubSlider _outMs = new ScrubSlider();
        private readonly Label _wordsInfo = new Label();
        private readonly RoundButton _split = new RoundButton();
        private readonly RoundButton _splitByLength = new RoundButton { Text = UiText.T("textInsp.splitByLength"), Kind = ButtonKind.Secondary };   // G107
        private readonly RoundButton _srt = new RoundButton();
        private readonly ColorSwatch _hlColor = new ColorSwatch();
        private readonly ScrubSlider _hlScale = new ScrubSlider();
        private readonly ScrubSlider _upcoming = new ScrubSlider();
        private readonly System.Windows.Forms.Timer _textTimer = new System.Windows.Forms.Timer { Interval = TextDebounceMs };
        private readonly ToolTip _tips = new ToolTip();

        private readonly List<Section> _sections = new List<Section>();
        private EditorSession _session;
        private Action<string, bool> _report;
        private string _itemId;
        private bool _executing;
        private bool _loading;
        private bool _textDirty;

        private sealed class Section
        {
            public readonly CardPanel Card = new CardPanel();
            public readonly Panel Host = new Panel();
            public readonly List<Control> Rows = new List<Control>();
            public string Tab;
        }

        public TextInspector()
        {
            BackColor = UiTheme.Surface;   // sağ kartın yüzeyi (G98)
            UiTheme.Apply(this);
            HoverWheel.Register(this);

            _emptyLabel.Text = UiText.T("textInsp.pick");
            _emptyLabel.Dock = DockStyle.Fill;
            _emptyLabel.ForeColor = UiTheme.MutedText;
            _emptyLabel.Padding = new Padding(UiTheme.Space2);

            ConfigureControls();

            // Kartlar: Dock = Top, SON eklenen en üstte → görsel sıranın tersiyle ekle
            _strip.Dock = DockStyle.Top;
            var secText = NewSection(UiText.T("textInsp.text"), new ParamRow(string.Empty, null, null, 0, _text));
            var secPlace = NewSection(UiText.T("textInsp.place"),
                // G71: ◀ ◆ ▶ satırları (değer çarpanı: ekrandaki % = belgedeki 0–1)
                AddKeyRow("transform.x", _x, 100), AddKeyRow("transform.y", _y, 100), AddKeyRow("transform.scale", _scaleBox, 1), AddKeyRow("transform.rotationDeg", _rotation, 1));
            var secStyles = NewSection(UiText.T("common.readyStyles"), _strip);
            var secFont = NewSection(UiText.T("textInsp.format"),
                new ParamRow(UiText.T("textInsp.font"), UiText.T("textInsp.fontTip"), _font, 0, null),
                new ParamRow(UiText.T("textInsp.weight"), null, _weight, 0, null),
                new ParamPanel.ScrubLine(_size, ShowStyle(_size, 32, 200, v => new JObject { ["sizePx"] = v })),
                new ParamRow(UiText.T("textInsp.color"), null, _color, UiTheme.ButtonWidth, null),
                new ParamRow(UiText.T("textInsp.align"), null, _align, 0, null),
                new ParamRow(UiText.T("textInsp.case"), UiText.T("textInsp.caseTip"), _case, 0, null));
            var secFx = NewSection(UiText.T("textInsp.effects"),
                new ParamRow(UiText.T("textInsp.stroke"), UiText.T("textInsp.strokeTip"), _strokeOn, ToggleWidth(), null),
                new ParamPanel.ScrubLine(_strokeWidth, ShowStyle(_strokeWidth, 0, 16, v => new JObject { ["stroke"] = new JObject { ["widthPx"] = v } })),
                new ParamRow(UiText.T("textInsp.strokeColor"), null, _strokeColor, UiTheme.ButtonWidth, null),
                new ParamRow(UiText.T("textInsp.shadow"), null, _shadowOn, ToggleWidth(), null),
                new ParamPanel.ScrubLine(_shadowBlur, ShowStyle(_shadowBlur, 0, 40, v => new JObject { ["shadow"] = new JObject { ["blurPx"] = v } })),
                new ParamRow(UiText.T("textInsp.box"), UiText.T("textInsp.boxTip"), _boxOn, ToggleWidth(), null),
                new ParamPanel.ScrubLine(_boxOpacity, ShowStyle(_boxOpacity, 0, 100, v => new JObject { ["box"] = new JObject { ["opacity"] = v / 100.0 } })));
            var secAnim = NewSection(UiText.T("textInsp.inOut"),
                new ParamRow(UiText.T("common.intro"), null, _inKind, 0, null),
                new ParamPanel.ScrubLine(_inMs, ShowStyle(_inMs, 100, 1000, v => Anim("in", _inKind.SelectedIndex, v), () => _inKind.SelectedIndex > 0, MoveIntoEntry)),
                new ParamRow(UiText.T("common.outro"), null, _outKind, 0, null),
                new ParamPanel.ScrubLine(_outMs, ShowStyle(_outMs, 100, 1000, v => Anim("out", _outKind.SelectedIndex, v), () => _outKind.SelectedIndex > 0, MoveIntoExit)),
                new ParamRow(UiText.T("textInsp.introCurve"), UiText.T("textInsp.introCurveTip"), _inCurve, 0, null),
                new ParamRow(UiText.T("textInsp.outroCurve"), UiText.T("textInsp.outroCurveTip"), _outCurve, 0, null));
            _strip.Dock = DockStyle.Top;
            _wordsInfo.ForeColor = UiTheme.MutedText;
            _wordsInfo.Height = UiTheme.CardTextLineHeight * 2;
            _wordsInfo.Dock = DockStyle.Top;
            _split.Text = UiText.T("textInsp.split");
            _split.Kind = ButtonKind.Secondary;
            _split.Height = UiTheme.ControlHeight;
            _srt.Text = UiText.T("textInsp.srt");
            _srt.Kind = ButtonKind.Secondary;
            _srt.Height = UiTheme.ControlHeight;
            Control[] word = BuildWordRows();   // G107: tek kelimenin yazısı ve zamanı
            var secWords = NewSection(UiText.T("textInsp.wordSubs"),
                _wordsInfo,
                word[0], word[1], word[2], word[3],
                new ButtonRow(new Beats.ButtonPair(_split, _splitByLength)),
                new ParamRow(UiText.T("textInsp.highlightColor"), UiText.T("textInsp.highlightColorTip"), _hlColor, UiTheme.ButtonWidth, null),
                new ParamPanel.ScrubLine(_hlScale, ShowStyle(_hlScale, 1, 1.6, v => new JObject { ["highlight"] = new JObject { ["scale"] = v } }, () => HasWords)),
                new ParamPanel.ScrubLine(_upcoming, ShowStyle(_upcoming, 0, 100, v => new JObject { ["upcomingOpacity"] = v / 100.0 }, () => HasWords)),
                new ParamRow(UiText.T("textInsp.hlBox"), UiText.T("textInsp.hlBoxTip"), _hlBoxOn, ToggleWidth(), null),
                new ParamRow(UiText.T("textInsp.hlBoxColor"), null, _hlBoxColor, UiTheme.ButtonWidth, null),
                Line(_hlBoxOpacity, 0, 100, v => HighlightBox("opacity", v / 100.0), () => HasWords),
                new ButtonRow(_srt));

            Section secAdvanced = BuildAdvanced();   // G71: "Gelişmiş" (başta kapalı)

            _scroll.Dock = DockStyle.Fill;
            _scroll.AutoScroll = true;
            // G98 Aşama 2: Metin (yazı, stil, biçim) · Görünüm (yer, kontur/gölge/kutu, ayrıntılar) · Hareket (giriş/çıkış) · Kelime.
            // Görünüm ve Hareket'in altına katman ayarları gelir (EmbedLayer: saydamlık, karışım, hareket, müzik).
            foreach (Section s in new[] { secText, secStyles, secFont }) s.Tab = TabText;
            foreach (Section s in new[] { secPlace, secFx, secAdvanced }) s.Tab = TabLook;
            secAnim.Tab = TabMotion;
            secWords.Tab = TabWords;
            foreach (Section s in new[] { secText, secWords }) { s.Card.ShowHeader = false; s.Card.Collapsible = false; }   // sekmenin adı zaten söylüyor
            _order = new[] { secText, secStyles, secFont, secPlace, secFx, secAdvanced, secAnim, secWords };
            for (int i = _order.Length - 1; i >= 0; i--) _scroll.Controls.Add(_order[i].Host);   // son eklenen en üstte
            _tabs.Set(InspectorTabs.Tab(TabText, UiText.T("textInsp.tabText")), InspectorTabs.Tab(TabLook, UiText.T("textInsp.tabLook")),
                InspectorTabs.Tab(TabMotion, UiText.T("layer.tabMotion")), InspectorTabs.Tab(TabWords, UiText.T("textInsp.tabWords")));
            _tabs.Changed += (s, e) => { _sweeps.Stop(); _scroll.AutoScrollPosition = Point.Empty; ShowLayerPage(); LayoutCards(); };

            _content.Dock = DockStyle.Fill;
            _content.Controls.Add(_scroll);
            _content.Controls.Add(_tabs.Host);
            _content.Controls.Add(_header);
            _header.TextTile = true;
            Controls.Add(_content);
            Controls.Add(_emptyLabel);
            Padding = new Padding(UiTheme.Space2, UiTheme.Space1, UiTheme.Space1, 0);

            WireEvents();
            ShowEmpty();
        }

        // ---------------------------------------------------------------- Sekmeler (G98 Aşama 2)

        public const string TabText = "metin", TabLook = "gorunum", TabMotion = "hareket", TabWords = "kelime";
        private readonly InspectorTabs _tabs = new InspectorTabs(UiText.T("textInsp.tabsName"));
        private Section[] _order;
        private LayerInspector _layer;

        public SegmentedTabs TabBar { get { return _tabs.Bar; } }
        /// <summary>Açık sekmenin anahtarı (TabText, TabLook, TabMotion, TabWords).</summary>
        public string CurrentTab { get { return _tabs.Current; } }

        public int TabIndexOf(Control c)
        {
            for (; c != null; c = c.Parent)
            {
                foreach (Section s in _sections) if (ReferenceEquals(s.Host, c)) return _tabs.IndexOf(s.Tab);
                var card = c as CardPanel;
                if (card != null && _layer != null && _layer.Contains(card)) return _tabs.IndexOf(_layer.TabOf(card) == LayerInspector.TabPicture ? TabLook : TabMotion);
            }
            return -1;
        }

        /// <summary>Yazının katman ayarları (saydamlık, karışım, hareket, müzik) aynı kaydırma alanının sonunda durur.</summary>
        public void EmbedLayer(LayerInspector layer)
        {
            _layer = layer;
            layer.EmbedIn(_scroll);
            layer.EmbeddedHeightChanged += (s, e) => LayoutCards();
            _scroll.Controls.Add(layer);
            layer.BringToFront();   // Dock = Top: ön sıradaki en altta durur
            ShowLayerPage();
        }

        private void ShowLayerPage()
        {
            if (_layer != null) _layer.Page = _tabs.Current == TabLook ? LayerInspector.TabPicture : _tabs.Current == TabMotion ? LayerInspector.TabMotion : null;
        }

        internal static int ToggleWidth() { return UiTheme.ToggleWidth + 2 * (UiTheme.FocusRingWidth + UiTheme.FocusRingGap); }

        /// <summary>Düğmeyi satıra tam genişlikte oturtan sarmalayıcı (Dock = Top satırı).</summary>
        private sealed class ButtonRow : Panel
        {
            public ButtonRow(Control button)
            {
                Dock = DockStyle.Top;
                Height = UiTheme.ControlHeight + UiTheme.Space2;
                Padding = new Padding(0, 0, 0, UiTheme.Space2);
                button.Dock = DockStyle.Fill;
                Controls.Add(button);
            }
        }

        private Section NewSection(string title, params Control[] rows)
        {
            var s = new Section();
            s.Card.HeaderText = title;
            s.Card.Collapsible = true;
            s.Card.Flat = true;
            for (int i = rows.Length - 1; i >= 0; i--) s.Card.Controls.Add(rows[i]);
            s.Rows.AddRange(rows);
            s.Host.Dock = DockStyle.Top;
            s.Host.Padding = new Padding(0, 0, 0, UiTheme.Space2);
            s.Card.Dock = DockStyle.Fill;
            s.Host.Controls.Add(s.Card);
            s.Card.CollapsedChanged += (o, e) => LayoutCards();
            _sections.Add(s);
            return s;
        }

        private void ConfigureControls()
        {
            _text.AccessibleName = UiText.T("textInsp.textName");
            _text.Height = UiTheme.ControlHeight * 2;
            _text.PlaceholderText = UiText.T("textInsp.placeholder");
            _text.MaxLength = 2000;

            // G71: konum/boyut aralıkları katman denetçisiyle aynı (anahtarlı yazı tuvalin dışından girebilir); sürükleme yine yakın aralıkta gezer
            Slider(_x, UiText.T("textInsp.x"), UiText.T("textInsp.xTip"), -200, 300, 1, 1, "%", 50);
            Slider(_y, UiText.T("textInsp.y"), UiText.T("textInsp.yTip"), -200, 300, 1, 1, "%", 85);
            Slider(_scaleBox, UiText.T("textInsp.blockScale"), UiText.T("textInsp.blockScaleTip"), 0.01, 20, 0.05, 2, "x", 1);
            _scaleBox.SoftMaximum = 5;
            Slider(_rotation, UiText.T("textInsp.rotation"), UiText.T("textInsp.rotationTip"), -3600, 3600, 1, 1, "", 0);
            Slider(_size, UiText.T("textInsp.size"), UiText.T("textInsp.sizeTip"), 4, 1000, 2, 0, "px", 64);
            _size.SoftMaximum = 400;
            Slider(_strokeWidth, UiText.T("textInsp.strokeWidth"), UiText.T("textInsp.strokeWidthTip"), 0, 40, 0.5, 1, "px", 4);
            Slider(_shadowBlur, UiText.T("textInsp.shadowBlur"), UiText.T("textInsp.shadowBlurTip"), 0, 80, 1, 0, "px", 8);
            Slider(_boxOpacity, UiText.T("textInsp.boxOpacity"), UiText.T("textInsp.boxOpacityTip"), 0, 100, 5, 0, "%", 70);
            Slider(_inMs, UiText.T("textInsp.inMs"), UiText.T("textInsp.inMsTip"), 0, 5000, 50, 0, "ms", 300);
            Slider(_outMs, UiText.T("textInsp.outMs"), UiText.T("textInsp.outMsTip"), 0, 5000, 50, 0, "ms", 300);
            Slider(_hlScale, UiText.T("textInsp.hlScale"), UiText.T("textInsp.hlScaleTip"), 0.5, 2, 0.05, 2, "x", 1);
            Slider(_upcoming, UiText.T("textInsp.upcoming"), UiText.T("textInsp.upcomingTip"), 0, 100, 5, 0, "%", 100);

            foreach (string l in FontLabels) _font.Items.Add(l);
            foreach (string l in AnimLabels) { _inKind.Items.Add(l); _outKind.Items.Add(l); }
            foreach (string l in new[] { UiText.T("textInsp.normal"), UiText.T("textInsp.bold") }) _weight.Items.Add(l);
            foreach (string l in new[] { UiText.T("textInsp.left"), UiText.T("textInsp.center"), UiText.T("textInsp.right") }) _align.Items.Add(l);
            foreach (string l in new[] { UiText.T("textInsp.asIs"), UiText.T("textInsp.upper"), UiText.T("textInsp.lower") }) _case.Items.Add(l);
            _font.AccessibleName = UiText.T("textInsp.font");
            _inKind.AccessibleName = UiText.T("common.introAnimation");
            _outKind.AccessibleName = UiText.T("common.outroAnimation");
            _color.AccessibleName = UiText.T("textInsp.textColor");
            _strokeColor.AccessibleName = UiText.T("textInsp.strokeColor");
            _hlColor.AccessibleName = UiText.T("textInsp.highlightColor");
            _strokeOn.AccessibleName = UiText.T("textInsp.strokeToggle");
            _shadowOn.AccessibleName = UiText.T("textInsp.shadowToggle");
            _boxOn.AccessibleName = UiText.T("textInsp.boxToggle");
            _tips.SetToolTip(_split, UiText.T("textInsp.splitTip"));
            _tips.SetToolTip(_splitByLength, UiText.T("textInsp.splitByLengthTip"));
            _tips.SetToolTip(_srt, UiText.T("textInsp.srtTip"));
        }

        private static void Slider(ScrubSlider s, string label, string description, double min, double max, double step, int decimals, string unit, double def)
        {
            s.Label = label;
            s.Description = description;
            s.Minimum = min;
            s.Maximum = max;
            s.Step = step;
            s.Decimals = decimals;
            s.Unit = unit;
            s.DefaultValue = def;
            s.Value = def;
        }

        // ---------------------------------------------------------------- Olaylar → komutlar

        private void WireEvents()
        {
            _text.InnerTextBox.TextChanged += (s, e) => { if (_loading || _itemId == null) return; _textDirty = true; _textTimer.Stop(); _textTimer.Start(); };
            _textTimer.Tick += (s, e) => FlushText();
            _text.InnerTextBox.Leave += (s, e) => FlushText();

            WireKeyRows();     // G71: konum/boyut/döndürme + ◆
            WireAdvanced();    // G71: "Gelişmiş" kartı

            _strip.StyleRequested += (s, e) => { _comicItem = null; Run("applyTextStyle", new JObject { ["id"] = _itemId, ["style"] = e.StyleName }, true); };

            _font.SelectedIndexChanged += (s, e) => { if (!_loading && _font.SelectedIndex >= 0) SendStyle(new JObject { ["font"] = FontNames[_font.SelectedIndex] }); };
            _weight.SelectedIndexChanged += (s, e) => { if (!_loading) SendStyle(new JObject { ["weight"] = _weight.SelectedIndex == 0 ? "regular" : "bold" }); };
            _size.ValueChanged += (s, e) => SendStyle(new JObject { ["sizePx"] = _size.Value });
            _color.ColorChanged += (s, e) => SendStyle(new JObject { ["color"] = _color.Hex });
            _align.SelectedIndexChanged += (s, e) => { if (!_loading) SendStyle(new JObject { ["align"] = new[] { "left", "center", "right" }[Math.Max(0, _align.SelectedIndex)] }); };
            _case.SelectedIndexChanged += (s, e) => { if (!_loading) SendStyle(new JObject { ["case"] = new[] { "none", "upper", "lower" }[Math.Max(0, _case.SelectedIndex)] }); };

            _strokeOn.CheckedChanged += (s, e) => { if (!_loading) SendStyle(new JObject { ["stroke"] = _strokeOn.Checked ? new JObject { ["widthPx"] = _strokeWidth.Value, ["color"] = _strokeColor.Hex } : (JToken)JValue.CreateNull() }); };
            _strokeWidth.ValueChanged += (s, e) => SendStyle(new JObject { ["stroke"] = new JObject { ["widthPx"] = _strokeWidth.Value } });
            _strokeColor.ColorChanged += (s, e) => SendStyle(new JObject { ["stroke"] = new JObject { ["color"] = _strokeColor.Hex } });
            _shadowOn.CheckedChanged += (s, e) => { if (!_loading) { SendStyle(new JObject { ["shadow"] = _shadowOn.Checked ? new JObject { ["blurPx"] = _shadowBlur.Value } : (JToken)JValue.CreateNull() }); ReloadAdvanced(); } };
            _shadowBlur.ValueChanged += (s, e) => SendStyle(new JObject { ["shadow"] = new JObject { ["blurPx"] = _shadowBlur.Value } });
            _boxOn.CheckedChanged += (s, e) => { if (!_loading) { SendStyle(new JObject { ["box"] = _boxOn.Checked ? new JObject { ["opacity"] = _boxOpacity.Value / 100.0 } : (JToken)JValue.CreateNull() }); ReloadAdvanced(); } };
            _boxOpacity.ValueChanged += (s, e) => SendStyle(new JObject { ["box"] = new JObject { ["opacity"] = _boxOpacity.Value / 100.0 } });

            _inKind.SelectedIndexChanged += (s, e) => { if (!_loading) { SendAnim("in", _inKind.SelectedIndex, _inMs.Value); ReloadAdvanced(); } };
            _outKind.SelectedIndexChanged += (s, e) => { if (!_loading) { SendAnim("out", _outKind.SelectedIndex, _outMs.Value); ReloadAdvanced(); } };
            _inMs.ValueChanged += (s, e) => { if (_inKind.SelectedIndex > 0) SendAnim("in", _inKind.SelectedIndex, _inMs.Value); };
            _outMs.ValueChanged += (s, e) => { if (_outKind.SelectedIndex > 0) SendAnim("out", _outKind.SelectedIndex, _outMs.Value); };

            _split.Click += (s, e) => SplitWords();
            _splitByLength.Click += (s, e) => SplitWords("chars");
            _srt.Click += (s, e) => ImportSrt();
            _hlColor.ColorChanged += (s, e) => SendStyle(new JObject { ["highlight"] = new JObject { ["color"] = _hlColor.Hex } });
            _hlScale.ValueChanged += (s, e) => SendStyle(new JObject { ["highlight"] = new JObject { ["scale"] = _hlScale.Value } });
            _upcoming.ValueChanged += (s, e) => SendStyle(new JObject { ["upcomingOpacity"] = _upcoming.Value / 100.0 });
        }

        private void SendStyle(JObject patch)
        {
            if (_loading || _itemId == null) return;
            Run("setTextStyle", new JObject { ["id"] = _itemId, ["style"] = patch });
        }

        private void SendAnim(string which, int index, double ms)
        {
            if (_loading || _itemId == null) return;
            if (index <= 0) { SendStyle(new JObject { [which] = JValue.CreateNull() }); return; }
            string kind = AnimKinds[index];
            if (which == "out" && (kind == "wordPop" || kind == "popShake")) { Report(UiText.F("textInsp.introOnly", kind == "wordPop" ? UiText.T("textInsp.animWordPop") : UiText.T("textInsp.animPopShake")), true); ResyncLater(); return; }
            SendStyle(new JObject { [which] = new JObject { ["kind"] = kind, ["ms"] = ms } });
        }

        /// <summary>Bekleyen metin değişikliğini TEK setText komutu olarak gönderir.</summary>
        public void FlushText()
        {
            _textTimer.Stop();
            if (!_textDirty || _itemId == null) { _textDirty = false; return; }
            _textDirty = false;
            string value = _text.Text.Replace("\r\n", "\n");
            TextItem item = _session != null ? _session.Document.FindText(_itemId) : null;
            if (item == null || item.Text == value) return;
            Run("setText", new JObject { ["id"] = _itemId, ["text"] = value });
        }

        /// <summary>mode: even = her kelime eşit; chars = süre harf sayısına göre (uzun kelime uzun sürer).</summary>
        public void SplitWords(string mode = "even")
        {
            FlushText();
            if (_itemId == null) return;
            Run("splitWords", new JObject { ["id"] = _itemId, ["mode"] = mode }, true);
        }

        /// <summary>UiText.T("textInsp.srt") için dosya seçici (testte değiştirilir; iptal = null).</summary>
        public Func<string> PickSrtPath { get; set; }
        /// <summary>G107: alınan her altyazı kelimelere de bölünsün (karaoke); "Yazı" bölümündeki anahtar.</summary>
        public bool SrtSplitWords { get; set; }

        public void ImportSrt()
        {
            string path = PickSrtPath != null ? PickSrtPath() : DefaultPickSrt();
            if (string.IsNullOrEmpty(path)) return;
            ImportSrtFile(path);
        }

        public void ImportSrtFile(string path)
        {
            if (_session == null) return;
            var args = new JObject { ["path"] = path };
            if (SrtSplitWords) args["words"] = "even";
            CommandResult r = _session.Execute("importSrt", args);
            if (!r.Ok) { Report(EffectListView.ErrorText(r), true); return; }
            Report(UiText.F("textInsp.srtImported", r.CreatedIds.Count), false);
        }

        private static string DefaultPickSrt()
        {
            using (var dlg = new OpenFileDialog { Title = UiText.T("textInsp.srtTitle"), Filter = UiText.T("textInsp.srtFilter") })
                return dlg.ShowDialog() == DialogResult.OK ? dlg.FileName : null;
        }

        private void Run(string command, JObject args, bool refresh = false)
        {
            if (_session == null || _itemId == null) return;
            _executing = true;
            CommandResult r;
            try { r = _session.Execute(command, args); }
            finally { _executing = false; }
            if (!r.Ok)
            {
                Report(EffectListView.ErrorText(r), true);
                ResyncLater();
                return;
            }
            foreach (string w in EngineText.Warnings(r)) Report(w, false);
            // birden çok alanı değiştiren komutlardan (hazır stil, kelimelere böl) sonra değerler belgeden tazelenir;
            // kaydırıcı komutlarında yenilenmez: sürüklenen kaydırıcı elimizden kayar (ItemInspector ile aynı kural)
            if (refresh) RefreshFromDocument();
        }

        private void Report(string text, bool isError)
        {
            if (_report != null) _report(text, isError);
        }

        private void ResyncLater()
        {
            string id = _itemId;
            Action resync = () => { if (_itemId == id) RefreshFromDocument(); };
            if (IsHandleCreated) BeginInvoke(resync); else resync();
        }

        // ---------------------------------------------------------------- Dış yüz

        public void Attach(EditorSession session, Action<string, bool> report)
        {
            _session = session;
            _report = report;
        }

        /// <summary>Seçili yazının kimliği (null = yazı seçili değil).</summary>
        public string ItemId { get { return _itemId; } }

        /// <summary>Denetçiyi bu yazıya bağlar; null ya da yazı bulunamazsa boş durum.</summary>
        public void Bind(string itemId)
        {
            if (_itemId != null && itemId != _itemId) { FlushText(); FlushWord(); }
            if (itemId != _itemId) _sweeps.Stop();
            _itemId = itemId;
            _textDirty = false;
            _textTimer.Stop();
            RefreshFromDocument();
            _strip.LoadThumbs();
            if (_itemId != null) _playTimer.Start(); else _playTimer.Stop();   // G71: anahtarlı değerler oynatma çizgisini izler
        }

        /// <summary>Belge başka yoldan değişti (geri al, zaman çizgisinde taşıma…): komutumuz değilse değerler yeniden okunur.</summary>
        public void OnDocumentChanged()
        {
            if (_executing || _itemId == null) return;
            RefreshFromDocument();
        }

        private void ShowEmpty()
        {
            _content.Visible = false;
            _emptyLabel.Visible = true;
        }

        private void RefreshFromDocument()
        {
            TextItem item = _session != null && _itemId != null ? _session.Document.FindText(_itemId) : null;
            if (item == null) { _itemId = null; ShowEmpty(); return; }
            _emptyLabel.Visible = false;
            _content.Visible = true;
            _header.SetContent(item.Text, InspectorHeader.Range(UiText.T("shell.text"), item.StartMs, item.StartMs + item.DurationMs), Color.Empty);

            var errs = new List<EngineError>();
            TextStyleSpec st = TextStyleSpec.Parse(item.Style, "style", errs) ?? new TextStyleSpec();
            _loading = true;
            try
            {
                string shown = (item.Text ?? "").Replace("\n", "\r\n");
                if (_text.Text != shown && !(_textDirty && _text.InnerTextBox.Focused)) _text.Text = shown;
                LoadKeyValues(item);   // G71: konum/boyut/döndürme oynatma çizgisindeki değer
                LoadAdvanced(item, st);
                int fi = Array.IndexOf(FontNames, st.Font);
                _font.SelectedIndex = fi < 0 ? 0 : fi;
                _weight.SelectedIndex = st.Bold ? 1 : 0;
                _size.Value = st.SizePx;
                _color.Color = ColorOf(st.Rgb);
                _align.SelectedIndex = Math.Max(0, Array.IndexOf(TextStyleSpec.Aligns, st.Align));
                _case.SelectedIndex = Math.Max(0, Array.IndexOf(TextStyleSpec.Cases, st.Case));
                _strokeOn.Checked = st.Stroke != null;
                TextStrokeSpec stroke = st.Stroke ?? new TextStrokeSpec();
                _strokeWidth.Value = stroke.WidthPx;
                _strokeColor.Color = ColorOf(stroke.Rgb);
                _shadowOn.Checked = st.Shadow != null;
                _shadowBlur.Value = (st.Shadow ?? new TextShadowSpec()).BlurPx;
                _boxOn.Checked = st.Box != null;
                _boxOpacity.Value = (st.Box ?? new TextBoxSpec()).Opacity * 100.0;
                _inKind.SelectedIndex = st.In == null ? 0 : Math.Max(0, Array.IndexOf(AnimKinds, st.In.Kind));
                _inMs.Value = st.In == null ? 300 : st.In.Ms;
                _outKind.SelectedIndex = st.Out == null ? 0 : Math.Max(0, Array.IndexOf(AnimKinds, st.Out.Kind));
                _outMs.Value = st.Out == null ? 300 : st.Out.Ms;
                _hlColor.Color = st.Highlight != null && st.Highlight.Rgb.HasValue ? ColorOf(st.Highlight.Rgb.Value) : ColorOf(0xFFD400);
                _hlScale.Value = st.Highlight != null ? st.Highlight.Scale : 1.0;
                _upcoming.Value = st.UpcomingOpacity * 100.0;
                int words = item.Words == null ? 0 : item.Words.Count;
                _wordsInfo.Text = words > 0 ? UiText.F("textInsp.wordsTimed", words) : UiText.T("textInsp.noWordTimes");
            }
            finally { _loading = false; }
            LoadWords();
            _sweeps.Refresh();   // G81: giriş/çıkış animasyonu ya da kelime zamanı yoksa o satırın ▷'si kapalı
            RefreshKeyStates();
            LayoutCards();
        }

        private static Color ColorOf(uint rgb)
        {
            return Color.FromArgb((int)((rgb >> 16) & 255), (int)((rgb >> 8) & 255), (int)(rgb & 255));
        }

        private void LayoutCards()
        {
            if (_order == null) return;   // kurulum sürüyor
            int total = 0;
            int width = Math.Max(0, _scroll.ClientSize.Width);
            foreach (Section s in _order)
            {
                bool on = s.Tab == _tabs.Current;
                s.Host.Visible = on;
                if (!on) continue;
                int content = 0;
                foreach (Control c in s.Rows)
                {
                    if (_off.Contains(c)) continue;   // G71: gizli satır (ör. çizgi roman ayarları) yer tutmaz
                    if (ReferenceEquals(c, _strip)) content += _strip.HeightForWidth(Math.Max(0, width - s.Card.Padding.Horizontal));
                    else content += c.Height;
                }
                int cardH = s.Card.Collapsed ? s.Card.HeaderHeight : s.Card.Padding.Vertical + content;
                int h = cardH + s.Host.Padding.Vertical;
                if (s.Host.Height != h) s.Host.Height = h;
                total += h;
            }
            var order = new List<Control>();
            foreach (Section s in _order) order.Add(s.Host);
            if (_layer != null)
            {
                bool on = _layer.Page != null;
                _layer.Visible = on;
                int h = on ? _layer.EmbeddedHeight : 0;
                if (_layer.Height != h) _layer.Height = h;
                total += h;
                order.Add(_layer);
            }
            DockOrder.Keep(_scroll, order);
            _scroll.AutoScrollMinSize = new Size(0, total);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible && _itemId != null) LayoutCards();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutCards();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _textTimer.Stop(); _textTimer.Dispose(); _wordTimer.Dispose(); _tips.Dispose();
                _playTimer.Stop(); _playTimer.Dispose();
                if (_keyMenu != null) _keyMenu.Dispose();
            }
            base.Dispose(disposing);
        }

        // ---------------------------------------------------------------- Test erişimcileri

        public RoundInputBox TextBox { get { return _text; } }
        public ScrubSlider XBox { get { return _x; } }
        public ScrubSlider YBox { get { return _y; } }
        internal TextStyleStrip StyleStrip { get { return _strip; } }
        /// <summary>Hazır stil kartları (test: gerçek fare tıkı için).</summary>
        public IList<Control> StyleCards { get { var l = new List<Control>(); foreach (Control c in _strip.Cards) l.Add(c); return l; } }
        public RoundComboBox FontBox { get { return _font; } }
        public SegmentedTabs WeightTabs { get { return _weight; } }
        public ScrubSlider SizeBox { get { return _size; } }
        public ScrubSlider InMsBox { get { return _inMs; } }
        public ScrubSlider HighlightScaleBox { get { return _hlScale; } }
        public ColorSwatch ColorBox { get { return _color; } }
        public SegmentedTabs AlignTabs { get { return _align; } }
        public SegmentedTabs CaseTabs { get { return _case; } }
        public ToggleSwitch StrokeToggle { get { return _strokeOn; } }
        public ScrubSlider StrokeWidthBox { get { return _strokeWidth; } }
        public ToggleSwitch ShadowToggle { get { return _shadowOn; } }
        public ToggleSwitch BoxToggle { get { return _boxOn; } }
        public RoundComboBox InKindBox { get { return _inKind; } }
        public RoundComboBox OutKindBox { get { return _outKind; } }
        public RoundButton SplitButton { get { return _split; } }
        public RoundButton SplitByLengthButton { get { return _splitByLength; } }
        public RoundButton SrtButton { get { return _srt; } }
        public string HeaderText { get { return _header.AccessibleName; } }
        public string EmptyText { get { return _emptyLabel.Visible ? _emptyLabel.Text : null; } }
        public string WordsInfoText { get { return _wordsInfo.Text; } }
    }
}
