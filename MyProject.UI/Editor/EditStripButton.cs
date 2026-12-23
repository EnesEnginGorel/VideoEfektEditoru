using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;
using MyProject.UI.Controls;
using MyProject.UI.Theme;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// Düzenleme araçlarının düğmesi (oynatma satırındaki Böl ▾, Sil ▾, ◆ Keyframe, Medya, Yazı, Ses… ve zaman çizgisinin yakınlaştırma çubuğu).
    /// RoundButton'dır (ikincil, birincil DEĞİL); zemini RoundButton çizer, İÇERİĞİ (simge + kısa metin + ▾ oku) burada SIKI dolguyla çizilir:
    /// dar oynatma satırına beş yazılı düğme sığsın (G43-c2). Simge Segoe MDL2 glifi ya da düz yazı simgesi (◆ ◇). ShowText=false: yalnız simge
    /// (dar pencere), ipucu kalır. Checked = vurgu renginde ince çerçeve. SplitMenu verilirse bölünmüş düğme: gövde = ana eylem, sağdaki ▾ = menü.
    /// </summary>
    public sealed class EditStripButton : RoundButton, IThemeAware
    {
        private bool _checked;
        private string _glyph = "";
        private bool _glyphIsText;
        private string _label = "";
        private bool _showText = true;
        private ContextMenuStrip _splitMenu;
        private bool _hideGlyphWithText;
        private bool _arrowDown;
        private bool _noText;
        private Bitmap _glyphBmp;
        private const int ArrowWidth = 14;
        private const int SidePad = 6;
        private const int GlyphGap = 4;

        public EditStripButton()
        {
            Kind = ButtonKind.Secondary;
            TabStop = false;   // Space/oklar forma gider (kısayol), düğme odak çalmaz
        }

        /// <summary>Boyama sırasında temel sınıf yazıyı çizmesin diye Text geçici boş görünür (içeriği kendimiz çiziyoruz).</summary>
        public override string Text
        {
            get { return _noText ? "" : base.Text; }
            set { base.Text = value; }
        }

        /// <summary>Simge: MDL2 kodu (GlyphIsText=false) ya da düz karakter ("◆", "◇": GlyphIsText=true).</summary>
        public string Glyph { get { return _glyph; } set { _glyph = value ?? ""; RefreshImage(); } }
        public bool GlyphIsText { get { return _glyphIsText; } set { _glyphIsText = value; RefreshImage(); } }

        /// <summary>Düğmenin yazısı ("Böl"). Text, ShowText'e göre bu ya da boş olur.</summary>
        public string Label
        {
            get { return _label; }
            set { _label = value ?? ""; Text = _showText ? _label : ""; if (string.IsNullOrEmpty(AccessibleName)) AccessibleName = _label; Invalidate(); }
        }

        /// <summary>false: yalnız simge (dar pencere). İpucu ve erişilebilirlik adı Label'dan gelir.</summary>
        public bool ShowText
        {
            get { return _showText; }
            set { _showText = value; Text = _showText ? _label : ""; Invalidate(); }
        }

        /// <summary>Etkin durum (ör. Ses paneli açık, Yakala açık).</summary>
        public bool Checked
        {
            get { return _checked; }
            set { if (_checked == value) return; _checked = value; if (Kind == ButtonKind.Ghost) RefreshImage(); Invalidate(); }
        }

        /// <summary>true: metin görünürken simge gizlenir (yalnız yazı), metin gizliyken simge görünür. Dar oynatma satırında yer kazandırır.</summary>
        public bool HideGlyphWithText { get { return _hideGlyphWithText; } set { _hideGlyphWithText = value; Invalidate(); } }

        /// <summary>true: kesik çizgili çerçeve ("buraya ekle" düğmesi: + Video, görsel ya da ses ekle).</summary>
        public bool Dashed { get; set; }

        /// <summary>Çerçevesiz (Ghost) düğmede seçili durum vurgu rengi yazıyla gösterilir; ötekinde çerçeveyle.</summary>
        private Color InkColor { get { return _checked && Kind == ButtonKind.Ghost ? UiTheme.Accent : UiTheme.Text; } }

        private bool GlyphShown { get { return _glyph.Length > 0 && !(_hideGlyphWithText && _showText && _label.Length > 0); } }

        /// <summary>Verilirse bölünmüş düğme: ▾ oku bu menüyü açar.</summary>
        public ContextMenuStrip SplitMenu { get { return _splitMenu; } set { _splitMenu = value; Invalidate(); } }

        private int TextWidth()
        {
            return _label.Length == 0 ? 0 : TextRenderer.MeasureText(_label, UiTheme.BodyFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;
        }

        /// <summary>Simgenin genişliği: MDL2 glifi 16 px; düz yazı simgesi ("◀◆") yazının genişliği kadar.</summary>
        private int GlyphWidth()
        {
            if (!GlyphShown) return 0;
            if (!_glyphIsText) return 16;
            return Math.Max(16, TextRenderer.MeasureText(_glyph, UiTheme.CaptionFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width + 2);
        }

        /// <summary>İçeriğin doğal genişliği (dolgu + simge + metin + ok): yerleşim bunu kullanır.</summary>
        public int NaturalWidth(bool withText)
        {
            bool text = withText && _label.Length > 0;
            int pad = text || _splitMenu != null ? SidePad : UiTheme.Space1;
            int w = pad * 2 + GlyphWidth();
            bool glyphIn = _glyph.Length > 0 && !(_hideGlyphWithText && text);
            if (glyphIn) w = pad * 2 + (_glyphIsText ? Math.Max(16, TextRenderer.MeasureText(_glyph, UiTheme.CaptionFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width + 2) : 16);
            else w = pad * 2;
            if (text) w += (glyphIn ? GlyphGap : 0) + TextWidth();
            if (_splitMenu != null) w += ArrowWidth - SidePad;   // ok bölgesi sağ dolgunun yerine geçer
            return Math.Max(text || _glyph.Length == 0 ? UiTheme.ControlHeight : UiTheme.ControlHeight - UiTheme.Space1, w);
        }

        private void RefreshImage()
        {
            if (_glyphBmp != null) { _glyphBmp.Dispose(); _glyphBmp = null; }
            if (_glyph.Length == 0) { Invalidate(); return; }
            Font font = _glyphIsText ? UiTheme.CaptionFont : UiTheme.IconFont(UiTheme.IconGlyphSize);
            int gw = _glyphIsText ? Math.Max(16, TextRenderer.MeasureText(_glyph, UiTheme.CaptionFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width + 2) : 16;
            _glyphBmp = new Bitmap(gw, 16);
            using (Graphics g = Graphics.FromImage(_glyphBmp))
            {
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                using (var br = new SolidBrush(InkColor))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                    g.DrawString(_glyph, font, br, new RectangleF(-2, 0, gw + 4, 16), sf);
            }
            Invalidate();
        }

        public new void ApplyTheme()
        {
            RefreshImage();   // simge rengi temaya göre yeniden çizilir
            Invalidate();
        }

        // ---------------------------------------------------------------- Bölünmüş düğme

        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            _arrowDown = _splitMenu != null && mevent.X >= Width - ArrowWidth - 2;
            base.OnMouseDown(mevent);
        }

        protected override void OnClick(EventArgs e)
        {
            if (_arrowDown && _splitMenu != null)
            {
                _arrowDown = false;
                if (Enabled) ShowSplitMenu();
                return;   // ok tıklaması ana eylemi çalıştırmaz
            }
            base.OnClick(e);
        }

        /// <summary>Menüyü düğmenin altında açar (test de çağırır).</summary>
        public void ShowSplitMenu()
        {
            if (_splitMenu != null) _splitMenu.Show(this, new Point(0, Height));
        }

        private const float KeyShapeSize = 10f;

        /// <summary>
        /// Anahtar işaretleri çizilir, yazılmaz: "◆", "◈", "◀" yazı tipinde "◇"den çok daha küçük çıkıyor, anahtar konan satırda işaret görünmez oluyordu.
        /// Köşeler üstten saat yönünde; tanınmayan simgede null.
        /// </summary>
        private static PointF[] KeyShape(string glyph, RectangleF r)
        {
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, h = r.Width * 0.38f;
            switch (glyph)
            {
                case "◆": case "◇": case "◈": return new[] { new PointF(cx, r.Top), new PointF(r.Right, cy), new PointF(cx, r.Bottom), new PointF(r.Left, cy) };
                case "◀": return new[] { new PointF(cx + h * 0.7f, cy - h), new PointF(cx + h * 0.7f, cy + h), new PointF(cx - h * 0.8f, cy) };
                case "▶": return new[] { new PointF(cx - h * 0.7f, cy - h), new PointF(cx + h * 0.8f, cy), new PointF(cx - h * 0.7f, cy + h) };
                default: return null;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            _noText = true;
            try { base.OnPaint(e); }
            finally { _noText = false; }

            Graphics g = e.Graphics;
            bool text = _showText && _label.Length > 0;
            int arrow = _splitMenu != null ? ArrowWidth : 0;
            int cw = GlyphWidth() + (text ? (GlyphShown ? GlyphGap : 0) + TextWidth() : 0);
            int x = (Width - arrow - cw) / 2;
            Color fore = Enabled ? InkColor : Kind == ButtonKind.Ghost ? UiTheme.Blend(UiTheme.MutedText, RoundRect.ParentBack(this), 0.45) : UiTheme.MutedText;
            PointF[] shape = GlyphShown && _glyphIsText ? KeyShape(_glyph, new RectangleF(x + (GlyphWidth() - KeyShapeSize) / 2f, (Height - KeyShapeSize) / 2f, KeyShapeSize, KeyShapeSize)) : null;
            if (shape != null)
            {
                System.Drawing.Drawing2D.SmoothingMode old = g.SmoothingMode;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                if (_glyph != "◇") using (var brush = new SolidBrush(fore)) g.FillPolygon(brush, _glyph == "◈" ? KeyShape("◆", new RectangleF(shape[3].X + 3, shape[0].Y + 3, KeyShapeSize - 6, KeyShapeSize - 6)) : shape);
                if (_glyph == "◇" || _glyph == "◈") using (var pen = new Pen(fore, 1.2f)) g.DrawPolygon(pen, shape);
                g.SmoothingMode = old;
                x += GlyphWidth() + GlyphGap;
            }
            else if (_glyphBmp != null && GlyphShown)
            {
                var dst = new Rectangle(x, (Height - 16) / 2, _glyphBmp.Width, 16);
                if (Enabled) g.DrawImage(_glyphBmp, dst);
                else
                {
                    var attrs = new ImageAttributes();
                    attrs.SetColorMatrix(new ColorMatrix { Matrix00 = 1, Matrix11 = 1, Matrix22 = 1, Matrix33 = (float)UiTheme.DisabledOpacity, Matrix44 = 1 });
                    g.DrawImage(_glyphBmp, dst, 0, 0, _glyphBmp.Width, 16, GraphicsUnit.Pixel, attrs);
                }
                x += _glyphBmp.Width + GlyphGap;
            }
            if (text)
                TextRenderer.DrawText(g, _label, UiTheme.BodyFont, new Rectangle(x, 0, Math.Max(0, Width - arrow - x - 2), Height), fore,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            if (_splitMenu != null)
                TextRenderer.DrawText(g, "▾", UiTheme.CaptionFont, new Rectangle(Width - ArrowWidth - 2, 0, ArrowWidth, Height), Enabled ? UiTheme.MutedText : UiTheme.Border,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            if (Dashed)
            {
                RoundRect.Smooth(g);
                using (System.Drawing.Drawing2D.GraphicsPath path = RoundRect.Path(new RectangleF(2.5f, 2.5f, Width - 5, Height - 5), UiTheme.Radius))
                using (var pen = new Pen(UiTheme.MutedText, 1f) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash }) g.DrawPath(pen, path);
            }
            if (!_checked || Kind == ButtonKind.Ghost) return;
            RoundRect.Smooth(g);
            var body = new RectangleF(UiTheme.FocusRingWidth, UiTheme.FocusRingWidth, Width - 2 * UiTheme.FocusRingWidth, Height - 2 * UiTheme.FocusRingWidth);
            RoundRect.Stroke(g, body, UiTheme.Radius, UiTheme.Accent, UiTheme.FocusRingWidth + 1f);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _glyphBmp != null) { _glyphBmp.Dispose(); _glyphBmp = null; }
            base.Dispose(disposing);
        }
    }
}
