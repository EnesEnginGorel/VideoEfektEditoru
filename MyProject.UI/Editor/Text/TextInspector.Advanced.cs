using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI.Controls;
using MyProject.UI.Presets;
using MyProject.UI.Theme;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    // G71: "Gelişmiş" kartı — yazı stilinin kalan alanları (satır genişliği/aralığı, harf aralığı, gölge ve kutu ayrıntıları,
    // giriş/çıkış eğrisi, vurgu kutusu) ve çizgi roman ayarları (dış hale, eğim). Hepsi setTextStyle yaması.
    // Kural: bir alan varsayılan değerine getirilirse yamada null gider (alan belgeden silinir); böylece belge gereksiz alan taşımaz.
    public partial class TextInspector
    {
        private readonly ScrubSlider _maxWidth = new ScrubSlider();
        private readonly ScrubSlider _lineHeight = new ScrubSlider();
        private readonly ScrubSlider _spacing = new ScrubSlider();
        private readonly ColorSwatch _shadowColor = new ColorSwatch();
        private readonly ScrubSlider _shadowOpacity = new ScrubSlider();
        private readonly ScrubSlider _shadowDx = new ScrubSlider();
        private readonly ScrubSlider _shadowDy = new ScrubSlider();
        private readonly ColorSwatch _boxColor = new ColorSwatch();
        private readonly ScrubSlider _boxPadding = new ScrubSlider();
        private readonly ScrubSlider _boxRadius = new ScrubSlider();
        private readonly ToggleSwitch _boxPerLine = new ToggleSwitch();
        private readonly CurveButton _inCurve = new CurveButton { Caption = "Giriş eğrisi" };
        private readonly CurveButton _outCurve = new CurveButton { Caption = "Çıkış eğrisi" };
        private readonly ToggleSwitch _hlBoxOn = new ToggleSwitch();
        private readonly ColorSwatch _hlBoxColor = new ColorSwatch();
        private readonly ScrubSlider _hlBoxOpacity = new ScrubSlider();
        private readonly ToggleSwitch _haloOn = new ToggleSwitch();
        private readonly ColorSwatch _haloColor = new ColorSwatch();
        private readonly ScrubSlider _haloWidth = new ScrubSlider();
        private readonly ScrubSlider _tilt = new ScrubSlider();

        private readonly HashSet<Control> _off = new HashSet<Control>();
        private readonly List<Control> _comicRows = new List<Control>();
        private readonly Dictionary<Control, int> _fullHeights = new Dictionary<Control, int>();
        private Section _advanced;
        private string _comicItem;   // çizgi roman satırları bu yazı için açıldı: değer sıfırlanınca elin altından kaybolmasın

        private Section BuildAdvanced()
        {
            Slider(_maxWidth, "En geniş satır", "Satır bu genişliği (tuval genişliğinin yüzdesi) aşınca alta kayar.", 5, 100, 5, 0, "%", 90);
            Slider(_lineHeight, "Satır aralığı", "Satırlar arasındaki uzaklık (1,15 = olağan).", 0.5, 3, 0.05, 2, "x", 1.15);
            Slider(_spacing, "Harf aralığı", "Harflerin arasına eklenen (eksi: çıkarılan) boşluk.", -20, 200, 1, 0, "px", 0);
            _spacing.SoftMaximum = 60;
            Slider(_shadowOpacity, "Gölge opaklığı", "Gölgenin koyuluğu.", 0, 100, 5, 0, "%", 60);
            Slider(_shadowDx, "Gölge yatay kayma", "Gölge yazının ne kadar sağında (eksi: solunda) duracak.", -300, 300, 1, 0, "px", 0);
            Slider(_shadowDy, "Gölge dikey kayma", "Gölge yazının ne kadar altında (eksi: üstünde) duracak.", -300, 300, 1, 0, "px", 4);
            _shadowDx.SoftMaximum = 60;
            _shadowDy.SoftMaximum = 60;
            Slider(_boxPadding, "Kutu iç boşluğu", "Yazı ile kutunun kenarı arasındaki pay.", 0, 200, 1, 0, "px", 12);
            Slider(_boxRadius, "Kutu köşesi", "Kutunun köşe yuvarlaklığı (0 = sivri).", 0, 200, 1, 0, "px", 8);
            _boxPadding.SoftMaximum = 60;
            _boxRadius.SoftMaximum = 60;
            Slider(_hlBoxOpacity, "Vurgu kutusu koyuluğu", "Konuşulan kelimenin arkasındaki kutunun opaklığı.", 0, 100, 5, 0, "%", 70);
            Slider(_haloWidth, "Hale kalınlığı", "Konturun dışındaki ikinci halkanın kalınlığı.", 0, 100, 1, 0, "px", 6);
            _haloWidth.SoftMaximum = 40;
            Slider(_tilt, "Eğim (°)", "Stilin kendi eğimi (artı = saat yönü); öğenin döndürmesine eklenir.", -45, 45, 1, 0, "", 0);

            _shadowColor.AccessibleName = "Gölge rengi";
            _boxColor.AccessibleName = "Kutu rengi";
            _boxPerLine.AccessibleName = "Satır başına kutu";
            _hlBoxOn.AccessibleName = "Vurgu kutusu aç/kapat";
            _hlBoxColor.AccessibleName = "Vurgu kutusu rengi";
            _haloOn.AccessibleName = "Dış hale aç/kapat";
            _haloColor.AccessibleName = "Hale rengi";
            _inCurve.AccessibleName = "Giriş eğrisi";
            _outCurve.AccessibleName = "Çıkış eğrisi";

            var rows = new List<Control>
            {
                Line(_maxWidth), Line(_lineHeight), Line(_spacing),
                Heading("Gölge ayrıntıları"),
                new ParamRow("Gölge rengi", null, _shadowColor, UiTheme.ButtonWidth, null),
                Line(_shadowOpacity), Line(_shadowDx), Line(_shadowDy),
                Heading("Kutu ayrıntıları"),
                new ParamRow("Kutu rengi", null, _boxColor, UiTheme.ButtonWidth, null),
                Line(_boxPadding), Line(_boxRadius),
                new ParamRow("Satır başına kutu", "Açık: her satırın kendi kutusu. Kapalı: bütün yazıya tek kutu.", _boxPerLine, ToggleWidth(), null),
                Heading("Animasyon eğrileri"),
                new ParamRow("Giriş eğrisi", "Giriş animasyonu hangi hızlanmayla oynasın (giriş seçiliyken).", _inCurve, 0, null),
                new ParamRow("Çıkış eğrisi", "Çıkış animasyonu hangi hızlanmayla oynasın (çıkış seçiliyken).", _outCurve, 0, null),
                Heading("Kelime vurgusu"),
                new ParamRow("Vurgu kutusu", "Konuşulan kelimenin arkasına kutu (önce 'Kelimelere böl').", _hlBoxOn, ToggleWidth(), null),
                new ParamRow("Vurgu kutusu rengi", null, _hlBoxColor, UiTheme.ButtonWidth, null),
                Line(_hlBoxOpacity)
            };
            _comicRows.Add(Heading("Çizgi roman"));
            _comicRows.Add(new ParamRow("Dış hale", "Siyah konturun dışına ikinci, açık renkli halka.", _haloOn, ToggleWidth(), null));
            _comicRows.Add(new ParamRow("Hale rengi", null, _haloColor, UiTheme.ButtonWidth, null));
            _comicRows.Add(Line(_haloWidth));
            _comicRows.Add(Line(_tilt));
            // Çizgi roman satırları kartın en üstünde: stil seçiliyken açar açmaz görünsün ("Pop + titreme" yukarıdaki Giriş listesindedir)
            rows.InsertRange(0, _comicRows);

            _advanced = NewSection("Gelişmiş", rows.ToArray());
            _advanced.Card.Collapsed = true;
            return _advanced;
        }

        private static Control Line(ScrubSlider s) { return new ParamPanel.ScrubLine(s, null); }

        private static Label Heading(string text)
        {
            return new Label
            {
                Text = text, Dock = DockStyle.Top, Height = UiTheme.ControlHeight, Font = UiTheme.BoldFont,
                ForeColor = UiTheme.MutedText, TextAlign = ContentAlignment.BottomLeft, Padding = new Padding(0, 0, 0, UiTheme.Space1)
            };
        }

        // ---------------------------------------------------------------- Olaylar → setTextStyle

        private void WireAdvanced()
        {
            WireStyle(_maxWidth, () => TopField("maxWidth", _maxWidth.Value / 100.0, 0.9));
            WireStyle(_lineHeight, () => TopField("lineHeight", _lineHeight.Value, 1.15));
            WireStyle(_spacing, () => TopField("letterSpacingPx", _spacing.Value, 0));
            WireStyle(_tilt, () => TopField("tiltDeg", _tilt.Value, 0));
            WireStyle(_shadowOpacity, () => Sub("shadow", "opacity", _shadowOpacity.Value / 100.0, Same(_shadowOpacity.Value, 60)));
            WireStyle(_shadowDx, () => Sub("shadow", "dxPx", _shadowDx.Value, Same(_shadowDx.Value, 0)));
            WireStyle(_shadowDy, () => Sub("shadow", "dyPx", _shadowDy.Value, Same(_shadowDy.Value, 4)));
            WireStyle(_boxPadding, () => Sub("box", "paddingPx", _boxPadding.Value, Same(_boxPadding.Value, 12)));
            WireStyle(_boxRadius, () => Sub("box", "radiusPx", _boxRadius.Value, Same(_boxRadius.Value, 8)));
            WireStyle(_haloWidth, () => Sub("halo", "widthPx", _haloWidth.Value, Same(_haloWidth.Value, 6)));
            WireStyle(_hlBoxOpacity, () => HighlightBox("opacity", _hlBoxOpacity.Value / 100.0));

            _shadowColor.ColorChanged += (s, e) => Once(() => Sub("shadow", "color", _shadowColor.Hex, _shadowColor.Hex == "#000000"));
            _boxColor.ColorChanged += (s, e) => Once(() => Sub("box", "color", _boxColor.Hex, _boxColor.Hex == "#000000"));
            _haloColor.ColorChanged += (s, e) => Once(() => Sub("halo", "color", _haloColor.Hex, _haloColor.Hex == "#FFFFFF"));
            _hlBoxColor.ColorChanged += (s, e) => Once(() => HighlightBox("color", _hlBoxColor.Hex));
            _boxPerLine.CheckedChanged += (s, e) => Once(() => Sub("box", "perLine", _boxPerLine.Checked, _boxPerLine.Checked));
            _haloOn.CheckedChanged += (s, e) => Once(() => new JObject { ["halo"] = _haloOn.Checked ? new JObject() : (JToken)JValue.CreateNull() });
            _hlBoxOn.CheckedChanged += (s, e) => Once(() => HighlightBoxToggle(_hlBoxOn.Checked));
            _inCurve.Click += (s, e) => ShowCurveGallery("in", _inCurve);
            _outCurve.Click += (s, e) => ShowCurveGallery("out", _outCurve);
        }

        private static bool Same(double a, double b) { return Math.Abs(a - b) < 1e-9; }

        /// <summary>Kaydırıcı: bir sürükleme / yazma = tek geri al adımı.</summary>
        private void WireStyle(ScrubSlider s, Func<JObject> patch)
        {
            s.InteractionStarted += (o, e) => { _gesture = NewGesture(); };
            s.ValueCommitted += (o, e) => { _gesture = null; ReloadAdvanced(); };
            s.ValueChanged += (o, e) => { if (!_loading && _itemId != null) SendPatch(patch()); };
        }

        /// <summary>Tek tıklık denetim (renk, anahtar): kendi geri al adımı; sonra bağlı satırlar belgeden tazelenir.</summary>
        private void Once(Func<JObject> patch)
        {
            if (_loading || _itemId == null) return;
            _gesture = null;
            SendPatch(patch());
            ReloadAdvanced();
        }

        private void SendPatch(JObject patch)
        {
            if (_session == null || _itemId == null) return;
            RunGesture(new JArray { new JObject { ["command"] = "setTextStyle", ["args"] = new JObject { ["id"] = _itemId, ["style"] = patch } } });
        }

        private static JObject TopField(string field, double value, double def)
        {
            return new JObject { [field] = Same(value, def) ? JValue.CreateNull() : Num(value) };
        }

        // Tam sayı değerler belgede "8", kesirliler "1.2" yazılsın
        private static JToken Num(double v)
        {
            return Math.Abs(v - Math.Round(v)) < 1e-9 ? new JValue((long)Math.Round(v)) : new JValue(Math.Round(v, 4));
        }

        /// <summary>İç nesnenin bir alanı (shadow.dxPx gibi). Varsayılana dönüyorsa alan silinir; nesne yoksa varsayılanlarla açılır.</summary>
        private JObject Sub(string parent, string field, object value, bool isDefault)
        {
            JObject style = Current != null ? Current.Style : null;
            bool exists = style != null && style[parent] is JObject;
            JToken token = value is double ? Num((double)value) : JToken.FromObject(value);
            if (!isDefault) return new JObject { [parent] = new JObject { [field] = token } };
            return new JObject { [parent] = exists ? new JObject { [field] = JValue.CreateNull() } : new JObject() };
        }

        private static JObject HighlightBox(string field, object value)
        {
            JToken token = value is double ? Num((double)value) : JToken.FromObject(value);
            return new JObject { ["highlight"] = new JObject { ["box"] = new JObject { [field] = token } } };
        }

        private JObject HighlightBoxToggle(bool on)
        {
            if (on) return new JObject { ["highlight"] = new JObject { ["box"] = new JObject() } };
            JObject h = Current != null && Current.Style != null ? Current.Style["highlight"] as JObject : null;
            bool onlyBox = h != null && h.Count == 1 && h["box"] != null;
            return new JObject { ["highlight"] = onlyBox ? JValue.CreateNull() : (JToken)new JObject { ["box"] = JValue.CreateNull() } };
        }

        private void ShowCurveGallery(string which, CurveButton button)
        {
            if (_itemId == null) return;
            string id = _itemId;
            string gesture = NewGesture();   // özel Bezier sürüklenirken gelen canlı değerler tek adımda birleşir
            EasingPopup popup = EasingPopup.Open(button, button.Curve, (s, e) =>
            {
                if (_itemId != id) return;
                var st = TextStyleSpec.Parse(Current.Style, "style", new List<EngineError>());
                TextAnimSpec anim = st == null ? null : which == "in" ? st.In : st.Out;
                if (anim == null) return;
                bool isDefault = e.Name == TextStyleSpec.DefaultCurve(anim.Kind, which == "in");
                _gesture = gesture;
                SendPatch(new JObject { [which] = new JObject { ["curve"] = isDefault ? JValue.CreateNull() : new JValue(e.Name) } });
                _gesture = null;
                button.Curve = e.Name;
            });
            OpenCurvePopup = popup;
            popup.FormClosed += (s, e) => { if (OpenCurvePopup == popup) OpenCurvePopup = null; };
        }

        // ---------------------------------------------------------------- Yükleme

        /// <summary>Bir açma/kapama ya da bırakılan kaydırıcı başka satırları etkiler (gölge açıldı, giriş eğrisi etkinleşti…): belgeden tazele.</summary>
        private void ReloadAdvanced()
        {
            TextItem item = Current;
            if (item == null) return;
            TextStyleSpec st = TextStyleSpec.Parse(item.Style, "style", new List<EngineError>()) ?? new TextStyleSpec();
            bool was = _loading;
            _loading = true;
            try
            {
                _shadowOn.Checked = st.Shadow != null;
                _shadowBlur.Value = (st.Shadow ?? new TextShadowSpec()).BlurPx;
                _boxOn.Checked = st.Box != null;
                _boxOpacity.Value = (st.Box ?? new TextBoxSpec()).Opacity * 100.0;
                LoadAdvanced(item, st);
            }
            finally { _loading = was; }
            LayoutCards();
        }

        /// <summary>_loading açıkken çağrılır.</summary>
        private void LoadAdvanced(TextItem item, TextStyleSpec st)
        {
            Set(_maxWidth, st.MaxWidth * 100.0);
            Set(_lineHeight, st.LineHeight);
            Set(_spacing, st.LetterSpacingPx);
            TextShadowSpec shadow = st.Shadow ?? new TextShadowSpec();
            _shadowColor.Color = ColorOf(shadow.Rgb);
            Set(_shadowOpacity, shadow.Opacity * 100.0);
            Set(_shadowDx, shadow.DxPx);
            Set(_shadowDy, shadow.DyPx);
            TextBoxSpec box = st.Box ?? new TextBoxSpec();
            _boxColor.Color = ColorOf(box.Rgb);
            Set(_boxPadding, box.PaddingPx);
            Set(_boxRadius, box.RadiusPx);
            _boxPerLine.Checked = box.PerLine;
            _inCurve.Enabled = st.In != null;
            _outCurve.Enabled = st.Out != null;
            _inCurve.Curve = st.In != null ? st.In.Curve : "linear";
            _outCurve.Curve = st.Out != null ? st.Out.Curve : "linear";
            TextBoxSpec hl = st.Highlight != null ? st.Highlight.Box : null;
            _hlBoxOn.Checked = hl != null;
            _hlBoxColor.Color = ColorOf((hl ?? new TextBoxSpec()).Rgb);
            Set(_hlBoxOpacity, (hl ?? new TextBoxSpec()).Opacity * 100.0);
            _haloOn.Checked = st.Halo != null;
            TextHaloSpec halo = st.Halo ?? new TextHaloSpec();
            _haloColor.Color = ColorOf(halo.Rgb);
            Set(_haloWidth, halo.WidthPx);
            Set(_tilt, st.TiltDeg);

            // Çizgi roman satırları: stil çizgi romansa (hale, eğim ya da "Pop + titreme" var)
            bool comic = st.Halo != null || st.TiltDeg != 0 || (st.In != null && st.In.Kind == "popShake");
            if (comic) _comicItem = item.Id;
            bool show = comic || _comicItem == item.Id;
            foreach (Control c in _comicRows) SetRowShown(c, show);
        }

        /// <summary>
        /// Satırı yüksekliğiyle gizler/gösterir. "Visible" kullanılmaz: ebeveyn (kapalı kart, gizli denetçi) görünmezken WinForms'ta
        /// Visible = false etkisizdir ve satır sonradan ortaya çıkardı.
        /// </summary>
        private void SetRowShown(Control c, bool shown)
        {
            int full;
            if (!shown)
            {
                if (c.Height > 0) _fullHeights[c] = c.Height;
                c.Height = 0;
                _off.Add(c);
            }
            else
            {
                if (c.Height == 0 && _fullHeights.TryGetValue(c, out full)) c.Height = full;
                _off.Remove(c);
            }
            c.Enabled = shown;
        }

        private static void Set(ScrubSlider s, double value)
        {
            if (!s.IsDragging && !s.IsEditing) s.Value = value;
        }

        // ---------------------------------------------------------------- Test erişimcileri

        /// <summary>"Gelişmiş" kartı (başta kapalı).</summary>
        public CardPanel AdvancedCard { get { return _advanced.Card; } }
        public ScrubSlider MaxWidthBox { get { return _maxWidth; } }
        public ScrubSlider LineHeightBox { get { return _lineHeight; } }
        public ScrubSlider LetterSpacingBox { get { return _spacing; } }
        public ColorSwatch ShadowColorBox { get { return _shadowColor; } }
        public ScrubSlider ShadowOpacityBox { get { return _shadowOpacity; } }
        public ScrubSlider ShadowDxBox { get { return _shadowDx; } }
        public ScrubSlider ShadowDyBox { get { return _shadowDy; } }
        public ColorSwatch BoxColorBox { get { return _boxColor; } }
        public ScrubSlider BoxPaddingBox { get { return _boxPadding; } }
        public ScrubSlider BoxRadiusBox { get { return _boxRadius; } }
        public ToggleSwitch BoxPerLineToggle { get { return _boxPerLine; } }
        public CurveButton InCurveButton { get { return _inCurve; } }
        public CurveButton OutCurveButton { get { return _outCurve; } }
        public ToggleSwitch HighlightBoxSwitch { get { return _hlBoxOn; } }
        public ColorSwatch HighlightBoxColorBox { get { return _hlBoxColor; } }
        public ScrubSlider HighlightBoxOpacityBox { get { return _hlBoxOpacity; } }
        public ToggleSwitch HaloToggle { get { return _haloOn; } }
        public ColorSwatch HaloColorBox { get { return _haloColor; } }
        public ScrubSlider HaloWidthBox { get { return _haloWidth; } }
        public ScrubSlider TiltBox { get { return _tilt; } }
        /// <summary>Çizgi roman satırları (hale, eğim) gösteriliyor mu.</summary>
        public bool ComicRowsShown { get { return _comicRows.Count > 0 && !_off.Contains(_comicRows[0]); } }
        /// <summary>Açık eğri galerisi (yoksa null).</summary>
        public EasingPopup OpenCurvePopup { get; private set; }
    }
}
