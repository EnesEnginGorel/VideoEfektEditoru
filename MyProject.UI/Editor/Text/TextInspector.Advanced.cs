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
    // G71: UiText.T("params.advanced") kartı — yazı stilinin kalan alanları (satır genişliği/aralığı, harf aralığı, gölge ve kutu ayrıntıları) ve çizgi roman ayarları (dış hale, eğim). Hepsi setTextStyle yaması.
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
        private readonly CurveButton _inCurve = new CurveButton { Caption = UiText.T("textInsp.introCurve") };
        private readonly CurveButton _outCurve = new CurveButton { Caption = UiText.T("textInsp.outroCurve") };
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
            Slider(_maxWidth, UiText.T("textInsp.maxWidth"), UiText.T("textInsp.maxWidthTip"), 5, 100, 5, 0, "%", 90);
            Slider(_lineHeight, UiText.T("textInsp.lineHeight"), UiText.T("textInsp.lineHeightTip"), 0.5, 3, 0.05, 2, "x", 1.15);
            Slider(_spacing, UiText.T("textInsp.spacing"), UiText.T("textInsp.spacingTip"), -20, 200, 1, 0, "px", 0);
            _spacing.SoftMaximum = 60;
            Slider(_shadowOpacity, UiText.T("textInsp.shadowOpacity"), UiText.T("textInsp.shadowOpacityTip"), 0, 100, 5, 0, "%", 60);
            Slider(_shadowDx, UiText.T("textInsp.shadowDx"), UiText.T("textInsp.shadowDxTip"), -300, 300, 1, 0, "px", 0);
            Slider(_shadowDy, UiText.T("textInsp.shadowDy"), UiText.T("textInsp.shadowDyTip"), -300, 300, 1, 0, "px", 4);
            _shadowDx.SoftMaximum = 60;
            _shadowDy.SoftMaximum = 60;
            Slider(_boxPadding, UiText.T("textInsp.boxPadding"), UiText.T("textInsp.boxPaddingTip"), 0, 200, 1, 0, "px", 12);
            Slider(_boxRadius, UiText.T("textInsp.boxRadius"), UiText.T("textInsp.boxRadiusTip"), 0, 200, 1, 0, "px", 8);
            _boxPadding.SoftMaximum = 60;
            _boxRadius.SoftMaximum = 60;
            Slider(_hlBoxOpacity, UiText.T("textInsp.hlBoxOpacity"), UiText.T("textInsp.hlBoxOpacityTip"), 0, 100, 5, 0, "%", 70);
            Slider(_haloWidth, UiText.T("textInsp.haloWidth"), UiText.T("textInsp.haloWidthTip"), 0, 100, 1, 0, "px", 6);
            _haloWidth.SoftMaximum = 40;
            Slider(_tilt, UiText.T("textInsp.tilt"), UiText.T("textInsp.tiltTip"), -45, 45, 1, 0, "", 0);

            _shadowColor.AccessibleName = UiText.T("textInsp.shadowColor");
            _boxColor.AccessibleName = UiText.T("textInsp.boxColor");
            _boxPerLine.AccessibleName = UiText.T("textInsp.boxPerLine");
            _hlBoxOn.AccessibleName = UiText.T("textInsp.hlBoxToggle");
            _hlBoxColor.AccessibleName = UiText.T("textInsp.hlBoxColor");
            _haloOn.AccessibleName = UiText.T("textInsp.haloToggle");
            _haloColor.AccessibleName = UiText.T("textInsp.haloColor");
            _inCurve.AccessibleName = UiText.T("textInsp.introCurve");
            _outCurve.AccessibleName = UiText.T("textInsp.outroCurve");

            var rows = new List<Control>
            {
                Line(_maxWidth, 30, 100, v => TopField("maxWidth", v / 100.0, 0.9)),
                Line(_lineHeight, 0.8, 2, v => TopField("lineHeight", v, 1.15)),
                Line(_spacing, -5, 30, v => TopField("letterSpacingPx", v, 0)),
                Heading(UiText.T("textInsp.shadowDetails")),
                new ParamRow(UiText.T("textInsp.shadowColor"), null, _shadowColor, UiTheme.ButtonWidth, null),
                Line(_shadowOpacity, 0, 100, v => Sub("shadow", "opacity", v / 100.0, Same(v, 60))),
                Line(_shadowDx, -30, 30, v => Sub("shadow", "dxPx", v, Same(v, 0))),
                Line(_shadowDy, -30, 30, v => Sub("shadow", "dyPx", v, Same(v, 4))),
                Heading(UiText.T("textInsp.boxDetails")),
                new ParamRow(UiText.T("textInsp.boxColor"), null, _boxColor, UiTheme.ButtonWidth, null),
                Line(_boxPadding, 0, 40, v => Sub("box", "paddingPx", v, Same(v, 12))),
                Line(_boxRadius, 0, 40, v => Sub("box", "radiusPx", v, Same(v, 8))),
                new ParamRow(UiText.T("textInsp.boxPerLine"), UiText.T("textInsp.boxPerLineTip"), _boxPerLine, ToggleWidth(), null)
            };
            _comicRows.Add(Heading(UiText.T("textInsp.comic")));
            _comicRows.Add(new ParamRow(UiText.T("textInsp.halo"), UiText.T("textInsp.haloTip"), _haloOn, ToggleWidth(), null));
            _comicRows.Add(new ParamRow(UiText.T("textInsp.haloColor"), null, _haloColor, UiTheme.ButtonWidth, null));
            _comicRows.Add(Line(_haloWidth, 0, 20, v => Sub("halo", "widthPx", v, Same(v, 6))));
            _comicRows.Add(Line(_tilt, -15, 15, v => TopField("tiltDeg", v, 0)));
            // Çizgi roman satırları kartın en üstünde: stil seçiliyken açar açmaz görünsün ("Pop + titreme" yukarıdaki Giriş listesindedir)
            rows.InsertRange(0, _comicRows);

            _advanced = NewSection(UiText.T("params.advanced"), rows.ToArray());
            _advanced.Card.Collapsed = true;
            return _advanced;
        }

        /// <summary>Kaydırıcı satırı + G81 "Göster" düğmesi (min..max gezdirilir).</summary>
        private Control Line(ScrubSlider s, double min, double max, Func<double, JObject> patch, Func<bool> canShow = null)
        {
            return new ParamPanel.ScrubLine(s, ShowStyle(s, min, max, patch, canShow));
        }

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

        /// <summary>UiText.T("params.advanced") kartı (başta kapalı).</summary>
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
