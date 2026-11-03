using System;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MyProject.UI.Theme;

namespace MyProject.UI.Controls
{
    /// <summary>
    /// Simge yazı tipindeki (Segoe Fluent Icons / MDL2 Assets) glif kodları — tek yerde, adlı.
    /// Glif kodu = yazı tipinin "özel kullanım" bölgesindeki bir karakter; yazı gibi çizildiği için her boyda keskin ve temaya göre boyanır.
    /// </summary>
    public static class IconGlyphs
    {
        public const string Play = "";
        public const string Pause = "";
        public const string Volume = "";
        public const string Mute = "";
        public const string FullScreen = "";
        public const string BackToWindow = "";
        public const string PreviousFrame = "";
        public const string NextFrame = "";
        public const string Undo = "";
        public const string Redo = "";
        public const string Sweep = "";     // Göster (küçük oynat üçgeni)
        public const string Stop = "";      // Göster sürerken
        public const string Dice = "";      // Rastgele (yeni tohum)
        public const string Save = "\uE74E";      // Kaydet (disket) — projeyi kaydeder, video oluşturmaz
        public const string Reset = "";     // Varsayılana dön

        /// <summary>Tüm glifler (ad, kod) — "yazı tipinde var mı" testi için.</summary>
        public static readonly string[][] All =
        {
            new[] { "Play", Play }, new[] { "Pause", Pause }, new[] { "Volume", Volume }, new[] { "Mute", Mute },
            new[] { "FullScreen", FullScreen }, new[] { "BackToWindow", BackToWindow }, new[] { "PreviousFrame", PreviousFrame },
            new[] { "NextFrame", NextFrame }, new[] { "Undo", Undo }, new[] { "Redo", Redo }, new[] { "Stop", Stop },
            new[] { "Dice", Dice }, new[] { "Reset", Reset }, new[] { "Save", Save }
        };

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetGlyphIndices(IntPtr hdc, string text, int count, [Out] ushort[] indices, int flags);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
        private const int GGI_MARK_NONEXISTING_GLYPHS = 1;

        /// <summary>Glif simge yazı tipinde gerçekten var mı? (Yoksa ekranda boş kare kutu görünür.)</summary>
        public static bool IsAvailable(string glyph)
        {
            using (var bmp = new Bitmap(1, 1))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                IntPtr hdc = g.GetHdc();
                IntPtr hfont = UiTheme.IconFont(UiTheme.IconGlyphSize).ToHfont();
                IntPtr old = SelectObject(hdc, hfont);
                try
                {
                    var idx = new ushort[glyph.Length];
                    if (GetGlyphIndices(hdc, glyph, glyph.Length, idx, GGI_MARK_NONEXISTING_GLYPHS) == -1) return false;
                    foreach (ushort i in idx) if (i == 0xFFFF) return false;
                    return true;
                }
                finally
                {
                    SelectObject(hdc, old);
                    DeleteObject(hfont);
                    g.ReleaseHdc(hdc);
                }
            }
        }
    }

    /// <summary>
    /// Yazı yerine simge gösteren kare düğme (32×32, küçük 24×24), yuvarlak 8 px. Ghost: zemin yok, üstüne gelince SurfaceHover;
    /// Primary: Accent zemin (ekrandaki tek ana eylem, ör. Oynat). Checked = etkin/basılı durum (Accent zemin, ör. Sessiz).
    /// İpucu (ToolTipText) ZORUNLU ve kısayolu yazar: "Oynat (Boşluk)". Erişilebilirlik adı ipucundan gelir.
    ///
    /// TEK CLICK YOLU: RoundButton'dan türer, onun G35 düzeltmesini (StandardClick kapalı) aynen devralır — gerçek fare tıkı
    /// (WM_LBUTTONDOWN/UP) Click'i tam 1 kez tetikler.
    /// </summary>
    public class IconButton : RoundButton
    {
        private readonly ToolTip _tip = new ToolTip();
        private string _glyph = string.Empty;
        private string _tipText = string.Empty;
        private bool _checked;
        private bool _small;
        private bool _hover;
        private bool _pressed;

        public IconButton()
        {
            Kind = ButtonKind.Ghost;
            Text = string.Empty;
            Size = new Size(UiTheme.IconButtonSize, UiTheme.IconButtonSize);
        }

        protected override Size DefaultSize { get { return new Size(UiTheme.IconButtonSize, UiTheme.IconButtonSize); } }

        /// <summary>Çizilecek glif (IconGlyphs sabitlerinden).</summary>
        [DefaultValue("")]
        public string Glyph
        {
            get { return _glyph; }
            set { _glyph = value ?? string.Empty; Invalidate(); }
        }

        /// <summary>Üstüne gelince görünen ipucu, kısayolla birlikte ("Tam ekran (F)"). Erişilebilirlik adı da bu olur.</summary>
        [DefaultValue("")]
        public string ToolTipText
        {
            get { return _tipText; }
            set
            {
                _tipText = value ?? string.Empty;
                _tip.SetToolTip(this, _tipText);
                AccessibleName = _tipText;
            }
        }

        /// <summary>Glifi ve ipucunu birlikte değiştirir (durum değişince: Oynat ↔ Durdur).</summary>
        public void SetIcon(string glyph, string toolTip)
        {
            if (_glyph == glyph && _tipText == toolTip) return;
            Glyph = glyph;
            ToolTipText = toolTip;
        }

        /// <summary>Etkin durum (Accent zemin): ör. Sessiz açıkken.</summary>
        [DefaultValue(false)]
        public bool Checked
        {
            get { return _checked; }
            set { if (_checked == value) return; _checked = value; Invalidate(); }
        }

        /// <summary>true: 24×24 küçük düğme (satır içi).</summary>
        [DefaultValue(false)]
        public bool Small
        {
            get { return _small; }
            set
            {
                _small = value;
                int s = value ? UiTheme.IconButtonSmallSize : UiTheme.IconButtonSize;
                Size = new Size(s, s);
                Invalidate();
            }
        }

        // ---------------------------------------------------------------- Durum (RoundButton'ınkiler özel: kendi kopyamız)

        protected override void OnMouseEnter(EventArgs e) { _hover = true; base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            if (Enabled && mevent.Button == MouseButtons.Left) _pressed = true;
            base.OnMouseDown(mevent);
        }
        protected override void OnMouseUp(MouseEventArgs mevent) { _pressed = false; base.OnMouseUp(mevent); }
        protected override void OnEnabledChanged(EventArgs e) { if (!Enabled) { _hover = false; _pressed = false; } base.OnEnabledChanged(e); }

        // ---------------------------------------------------------------- Çizim

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            RoundRect.Smooth(g);

            bool ring = Enabled && ((Focused && ShowFocusCues) || ForceFocusRing);
            int inset = ring ? UiTheme.FocusRingWidth + UiTheme.FocusRingGap : 0;
            var body = new RectangleF(inset, inset, Width - 2 * inset, Height - 2 * inset);

            Color fill, glyph;
            if (_checked || Kind == ButtonKind.Primary)
            {
                fill = _pressed ? UiTheme.Darken(UiTheme.Accent, UiTheme.PressedDarken) : _hover ? UiTheme.AccentHover : UiTheme.Accent;
                glyph = UiTheme.AccentText;
            }
            else
            {
                // Ghost: zemin yok; üstündeyken SurfaceHover (SurfaceRaised açık temada kart zeminiyle aynı beyaz olduğundan görünmezdi)
                fill = _pressed ? UiTheme.Darken(UiTheme.SurfaceHover, UiTheme.PressedDarken) : _hover ? UiTheme.SurfaceHover : Color.Transparent;
                glyph = UiTheme.Text;
            }
            if (!Enabled)
            {
                glyph = DisabledTextColor(glyph, fill.A == 0 ? RoundRect.ParentBack(this) : UiTheme.Blend(RoundRect.ParentBack(this), UiTheme.Opaque(fill), UiTheme.DisabledOpacity));
                fill = UiTheme.WithOpacity(fill, UiTheme.DisabledOpacity);
            }

            if (fill.A > 0) RoundRect.Fill(g, body, UiTheme.Radius, fill);
            if (ring) RoundRect.FocusRing(g, body, UiTheme.Radius);

            if (_glyph.Length > 0)
            {
                Font font = UiTheme.IconFont(_small ? UiTheme.IconGlyphSmallSize : UiTheme.IconGlyphSize);
                TextRenderer.DrawText(g, _glyph, font, Rectangle.Round(body), glyph,
                    TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding
                    | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _tip.Dispose();
            base.Dispose(disposing);
        }
    }
}
