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
    public partial class TextInspector : UserControl
    {
        private const int TextDebounceMs = 300;

        private static readonly string[] FontNames = TextStyleSpec.Fonts;
        private static readonly string[] FontLabels = { "Inter", "Noto Sans", "Anton (başlık)", "Bebas Neue (büyük harf)" };
        private static readonly string[] AnimLabels = { "Yok", "Belir (fade)", "Pop", "Aşağıdan kay", "Yukarıdan kay", "Daktilo", "Kelime kelime pop", "Pop + titreme" };
        private static readonly string[] AnimKinds = { null, "fade", "pop", "slideUp", "slideDown", "typewriter", "wordPop", "popShake" };

        private readonly Label _emptyLabel = new Label();
        private readonly Panel _content = new Panel();
        private readonly Label _header = new Label();
        private readonly Panel _scroll = new Panel();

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
        }

        public TextInspector()
        {
            UiTheme.Apply(this);
            HoverWheel.Register(this);

            _emptyLabel.Text = "Bir yazı seçin";
            _emptyLabel.Dock = DockStyle.Fill;
            _emptyLabel.ForeColor = UiTheme.MutedText;
            _emptyLabel.Padding = new Padding(UiTheme.Space2);

            _header.Dock = DockStyle.Top;
            _header.Height = UiTheme.ControlHeight + UiTheme.Space1;
            _header.ForeColor = UiTheme.Text;
            _header.Font = UiTheme.BoldFont;
            _header.TextAlign = ContentAlignment.MiddleLeft;

            ConfigureControls();

            // Kartlar: Dock = Top, SON eklenen en üstte → görsel sıranın tersiyle ekle
            _strip.Dock = DockStyle.Top;
            var secText = NewSection("Metin",
                new ParamRow(string.Empty, null, null, 0, _text),
                // G71: ◀ ◆ ▶ satırları (değer çarpanı: ekrandaki % = belgedeki 0–1)
                AddKeyRow("transform.x", _x, 100), AddKeyRow("transform.y", _y, 100), AddKeyRow("transform.scale", _scaleBox, 1), AddKeyRow("transform.rotationDeg", _rotation, 1));
            var secStyles = NewSection("Hazır stiller", _strip);
            var secFont = NewSection("Biçim",
                new ParamRow("Yazı tipi", "Projeyle gelen yazı tipleri; her bilgisayarda aynı görünür.", _font, 0, null),
                new ParamRow("Kalınlık", null, _weight, 0, null),
                new ParamPanel.ScrubLine(_size, null),
                new ParamRow("Renk", null, _color, UiTheme.ButtonWidth, null),
                new ParamRow("Hizalama", null, _align, 0, null),
                new ParamRow("Harf", "Büyük/küçük harf Türkçe kurala göre: i → İ.", _case, 0, null));
            var secFx = NewSection("Kontur, gölge, kutu",
                new ParamRow("Kontur", "Yazının dışına çizilen çerçeve.", _strokeOn, ToggleWidth(), null),
                new ParamPanel.ScrubLine(_strokeWidth, null),
                new ParamRow("Kontur rengi", null, _strokeColor, UiTheme.ButtonWidth, null),
                new ParamRow("Gölge", null, _shadowOn, ToggleWidth(), null),
                new ParamPanel.ScrubLine(_shadowBlur, null),
                new ParamRow("Kutu", "Yazının arkasında yuvarlak köşeli koyu kutu.", _boxOn, ToggleWidth(), null),
                new ParamPanel.ScrubLine(_boxOpacity, null));
            var secAnim = NewSection("Animasyon",
                new ParamRow("Giriş", null, _inKind, 0, null),
                new ParamPanel.ScrubLine(_inMs, null),
                new ParamRow("Çıkış", null, _outKind, 0, null),
                new ParamPanel.ScrubLine(_outMs, null));
            _strip.Dock = DockStyle.Top;
            _wordsInfo.ForeColor = UiTheme.MutedText;
            _wordsInfo.Height = UiTheme.CardTextLineHeight * 2;
            _wordsInfo.Dock = DockStyle.Top;
            _split.Text = "Kelimelere böl";
            _split.Kind = ButtonKind.Secondary;
            _split.Height = UiTheme.ControlHeight;
            _srt.Text = "SRT içe aktar…";
            _srt.Kind = ButtonKind.Secondary;
            _srt.Height = UiTheme.ControlHeight;
            var secWords = NewSection("Kelime kelime altyazı",
                _wordsInfo,
                new ButtonRow(_split),
                new ParamRow("Vurgu rengi", "Konuşulan kelimenin rengi.", _hlColor, UiTheme.ButtonWidth, null),
                new ParamPanel.ScrubLine(_hlScale, null),
                new ParamPanel.ScrubLine(_upcoming, null),
                new ButtonRow(_srt));

            Section secAdvanced = BuildAdvanced();   // G71: "Gelişmiş" (başta kapalı)

            _scroll.Dock = DockStyle.Fill;
            _scroll.AutoScroll = true;
            foreach (Section s in new[] { secWords, secAdvanced, secAnim, secFx, secFont, secStyles, secText }) _scroll.Controls.Add(s.Host);   // son eklenen en üstte

            _content.Dock = DockStyle.Fill;
            _content.Controls.Add(_scroll);
            _content.Controls.Add(_header);
            Controls.Add(_content);
            Controls.Add(_emptyLabel);
            Padding = new Padding(UiTheme.Space1);

            WireEvents();
            ShowEmpty();
        }

        private static int ToggleWidth() { return UiTheme.ToggleWidth + 2 * (UiTheme.FocusRingWidth + UiTheme.FocusRingGap); }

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
            _text.AccessibleName = "Yazının metni";
            _text.Height = UiTheme.ControlHeight * 3;
            _text.PlaceholderText = "Yazıyı buraya yazın";
            _text.MaxLength = 2000;

            // G71: konum/boyut aralıkları katman denetçisiyle aynı (anahtarlı yazı tuvalin dışından girebilir); sürükleme yine yakın aralıkta gezer
            Slider(_x, "Yatay konum", "Yazı bloğunun merkezinin yeri: 0 = sol kenar, 100 = sağ kenar. Eksi ya da 100'den büyük = tuvalin dışı.", -200, 300, 1, 1, "%", 50);
            Slider(_y, "Dikey konum", "Yazı bloğunun merkezinin yeri: 0 = üst kenar, 100 = alt kenar.", -200, 300, 1, 1, "%", 85);
            Slider(_scaleBox, "Boyut çarpanı", "Bütün bloğu büyütür/küçültür (1 = olduğu gibi).", 0.01, 20, 0.05, 2, "x", 1);
            _scaleBox.SoftMaximum = 5;
            Slider(_rotation, "Döndürme (°)", "Bütün bloğu merkezi etrafında döndürür (artı = saat yönü).", -3600, 3600, 1, 1, "", 0);
            Slider(_size, "Yazı boyutu", "Yazı yüksekliği (1080p referanslı piksel; tuvale göre ölçeklenir; 4–1000).", 4, 1000, 2, 0, "px", 64);
            _size.SoftMaximum = 400;
            Slider(_strokeWidth, "Kontur kalınlığı", "Yazının dışına taşan kontur kalınlığı (px).", 0, 40, 0.5, 1, "px", 4);
            Slider(_shadowBlur, "Gölge yumuşaklığı", "Gölgenin bulanıklığı (px).", 0, 80, 1, 0, "px", 8);
            Slider(_boxOpacity, "Kutu koyuluğu", "Arka kutunun opaklığı.", 0, 100, 5, 0, "%", 70);
            Slider(_inMs, "Giriş süresi", "Giriş animasyonunun süresi (ms).", 0, 5000, 50, 0, "ms", 300);
            Slider(_outMs, "Çıkış süresi", "Çıkış animasyonunun süresi (ms).", 0, 5000, 50, 0, "ms", 300);
            Slider(_hlScale, "Vurgu büyüklüğü", "Konuşulan kelime kendi yerinde bu kadar büyür (1 = büyümez).", 0.5, 2, 0.05, 2, "x", 1);
            Slider(_upcoming, "Gelecek kelimeler", "Henüz söylenmemiş kelimelerin görünürlüğü.", 0, 100, 5, 0, "%", 100);

            foreach (string l in FontLabels) _font.Items.Add(l);
            foreach (string l in AnimLabels) { _inKind.Items.Add(l); _outKind.Items.Add(l); }
            foreach (string l in new[] { "Normal", "Kalın" }) _weight.Items.Add(l);
            foreach (string l in new[] { "Sol", "Orta", "Sağ" }) _align.Items.Add(l);
            foreach (string l in new[] { "Olduğu gibi", "BÜYÜK", "küçük" }) _case.Items.Add(l);
            _font.AccessibleName = "Yazı tipi";
            _inKind.AccessibleName = "Giriş animasyonu";
            _outKind.AccessibleName = "Çıkış animasyonu";
            _color.AccessibleName = "Yazı rengi";
            _strokeColor.AccessibleName = "Kontur rengi";
            _hlColor.AccessibleName = "Vurgu rengi";
            _strokeOn.AccessibleName = "Kontur aç/kapat";
            _shadowOn.AccessibleName = "Gölge aç/kapat";
            _boxOn.AccessibleName = "Kutu aç/kapat";
            _tips.SetToolTip(_split, "Metni kelimelere böler ve süreyi eşit dağıtır; sonra 'Kelime vurgusu' stilini seçin.");
            _tips.SetToolTip(_srt, "Bir .srt altyazı dosyasından her altyazı için bir yazı öğesi ekler.");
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
            if (which == "out" && (kind == "wordPop" || kind == "popShake")) { Report((kind == "wordPop" ? "Kelime kelime pop" : "Pop + titreme") + " yalnız girişte kullanılır; çıkış için başka bir animasyon seçin.", true); ResyncLater(); return; }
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

        public void SplitWords()
        {
            FlushText();
            if (_itemId == null) return;
            Run("splitWords", new JObject { ["id"] = _itemId, ["mode"] = "even" }, true);
        }

        /// <summary>"SRT içe aktar…" için dosya seçici (testte değiştirilir; iptal = null).</summary>
        public Func<string> PickSrtPath { get; set; }

        public void ImportSrt()
        {
            string path = PickSrtPath != null ? PickSrtPath() : DefaultPickSrt();
            if (string.IsNullOrEmpty(path)) return;
            ImportSrtFile(path);
        }

        public void ImportSrtFile(string path)
        {
            if (_session == null) return;
            CommandResult r = _session.Execute("importSrt", new JObject { ["path"] = path });
            if (!r.Ok) { Report(EffectListView.ErrorText(r), true); return; }
            Report(r.CreatedIds.Count + " altyazı içe aktarıldı (tek geri al adımı).", false);
        }

        private static string DefaultPickSrt()
        {
            using (var dlg = new OpenFileDialog { Title = "SRT altyazı dosyası", Filter = "SRT altyazı (*.srt)|*.srt|Tüm dosyalar (*.*)|*.*" })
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
            foreach (string w in r.Warnings) Report(w, false);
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
            if (_itemId != null && itemId != _itemId) FlushText();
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
            _header.Text = item.Id + " · Yazı";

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
                _wordsInfo.Text = words > 0 ? words + " kelime zamanlı. Karaoke için 'Kelime vurgusu' stilini seçin." : "Kelime zamanı yok: önce 'Kelimelere böl'.";
            }
            finally { _loading = false; }
            RefreshKeyStates();
            LayoutCards();
        }

        private static Color ColorOf(uint rgb)
        {
            return Color.FromArgb((int)((rgb >> 16) & 255), (int)((rgb >> 8) & 255), (int)(rgb & 255));
        }

        private void LayoutCards()
        {
            int total = 0;
            int width = Math.Max(0, _scroll.ClientSize.Width);
            foreach (Section s in _sections)
            {
                int content = 0;
                foreach (Control c in s.Rows)
                {
                    if (_off.Contains(c)) continue;   // G71: gizli satır (ör. çizgi roman ayarları) yer tutmaz
                    if (ReferenceEquals(c, _strip)) content += _strip.HeightForWidth(Math.Max(0, width - s.Card.Padding.Horizontal));
                    else content += c.Height;
                }
                int cardH = s.Card.Collapsed ? s.Card.HeaderHeight + UiTheme.Space1 : s.Card.Padding.Vertical + content;
                int h = cardH + s.Host.Padding.Vertical;
                if (s.Host.Height != h) s.Host.Height = h;
                total += h;
            }
            _scroll.AutoScrollMinSize = new Size(0, total);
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
                _textTimer.Stop(); _textTimer.Dispose(); _tips.Dispose();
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
        public RoundButton SrtButton { get { return _srt; } }
        public string HeaderText { get { return _header.Text; } }
        public string EmptyText { get { return _emptyLabel.Visible ? _emptyLabel.Text : null; } }
        public string WordsInfoText { get { return _wordsInfo.Text; } }
    }
}
