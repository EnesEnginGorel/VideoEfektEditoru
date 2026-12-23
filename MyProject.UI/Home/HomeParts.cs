using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MyProject.UI.Controls;
using MyProject.UI.Theme;

namespace MyProject.UI.Home
{
    /// <summary>Sol raydaki satır: simge + yazı, sola yaslı. Seçiliyken kalkık zemin + solda ince Accent çizgi. Tek Click yolu RoundButton'dan gelir.</summary>
    public class HomeRailItem : RoundButton
    {
        private bool _current;
        private bool _hot;
        private bool _down;

        public HomeRailItem(string glyph, string text)
        {
            LeadingGlyph = glyph;
            Text = text;
            Kind = ButtonKind.Ghost;
            AccessibleName = text;
            Height = UiTheme.HomeRailItemHeight;
        }

        /// <summary>Şu an gösterilen sayfa bu satırın mı?</summary>
        public bool Current
        {
            get { return _current; }
            set { if (_current == value) return; _current = value; Invalidate(); }
        }

        /// <summary>Satırın yazısı için gereken genişlik (kesik yazı denetimi).</summary>
        public int NeededWidth
        {
            get { return TextLeft + TextRenderer.MeasureText(Text, UiTheme.BoldFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width + UiTheme.Space2; }
        }

        private static int TextLeft { get { return UiTheme.Space4 + UiTheme.Space4 + UiTheme.Space3; } }

        protected override void OnMouseEnter(EventArgs e) { _hot = true; base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hot = false; _down = false; base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _down = e.Button == MouseButtons.Left; base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            RoundRect.Smooth(g);
            int inset = UiTheme.FocusRingWidth;
            var body = new RectangleF(inset, inset, Width - 2 * inset, Height - 2 * inset);
            Color fill = _down ? UiTheme.Darken(UiTheme.SurfaceHover, UiTheme.PressedDarken) : _current || _hot ? UiTheme.SurfaceHover : Color.Transparent;
            if (fill.A > 0) RoundRect.Fill(g, body, UiTheme.Radius, fill);
            if (_current)
                RoundRect.Fill(g, new RectangleF(body.Left, body.Top + UiTheme.Space2, UiTheme.HomeRailMarkWidth, body.Height - 2 * UiTheme.Space2), UiTheme.HomeRailMarkWidth / 2f, UiTheme.Accent);
            if (Focused && ShowFocusCues) RoundRect.Stroke(g, body, UiTheme.Radius, UiTheme.Accent, UiTheme.FocusRingWidth);

            Color text = _current || _hot ? UiTheme.Text : UiTheme.MutedText;
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
            TextRenderer.DrawText(g, LeadingGlyph, UiTheme.IconFont(UiTheme.IconGlyphSize), new Rectangle(UiTheme.Space4, 0, UiTheme.Space4, Height), _current ? UiTheme.Accent : text, flags | TextFormatFlags.HorizontalCenter);
            TextRenderer.DrawText(g, Text, _current ? UiTheme.BoldFont : UiTheme.BodyFont, new Rectangle(TextLeft, 0, Width - TextLeft - UiTheme.Space1, Height), text, flags | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>Ana ekranın yuvarlak köşeli kutusu: Surface zemin, ince kenar. İçine konulan kontroller de temaya girer.</summary>
    public class HomeCard : Panel, IThemeContainer
    {
        public HomeCard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            ApplyTheme();
        }

        public void ApplyTheme() { BackColor = UiTheme.Surface; ForeColor = UiTheme.Text; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(RoundRect.ParentBack(this));
            RoundRect.Smooth(e.Graphics);
            var body = new RectangleF(0, 0, Width, Height);
            RoundRect.Fill(e.Graphics, body, UiTheme.RadiusLarge, UiTheme.Surface);
            RoundRect.Stroke(e.Graphics, body, UiTheme.RadiusLarge, UiTheme.Border, UiTheme.InputBorderWidth);
        }
    }

    /// <summary>Büyük simge kutusu (boş durum) ya da baş harfler (Hesabım): yuvarlak, vurgu renginin soluk zemini üstünde.</summary>
    public class HomeBadge : Control, IThemeAware
    {
        public HomeBadge()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            Size = new Size(UiTheme.HomeAvatarSize, UiTheme.HomeAvatarSize);
        }

        /// <summary>true: Text simge yazı tipindendir.</summary>
        public bool IsGlyph { get; set; }

        public void ApplyTheme() { Invalidate(); }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Color back = RoundRect.ParentBack(this);
            e.Graphics.Clear(back);
            RoundRect.Smooth(e.Graphics);
            RoundRect.Fill(e.Graphics, new RectangleF(0, 0, Width, Height), IsGlyph ? UiTheme.RadiusLarge : Height / 2f, UiTheme.Blend(back, UiTheme.Accent, UiTheme.PillTint));
            TextRenderer.DrawText(e.Graphics, Text, IsGlyph ? UiTheme.IconFont(UiTheme.HomeIconSize) : UiTheme.PageTitleFont, ClientRectangle, UiTheme.Accent,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>Pencereye video sürüklenirken içeriğin üstünü kaplayan "Bırak" yüzeyi (kesikli Accent çerçeve).</summary>
    public class HomeDropOverlay : Control, IThemeAware
    {
        public HomeDropOverlay()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            Visible = false;
        }

        public void ApplyTheme() { Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(UiTheme.Background);
            RoundRect.Smooth(g);
            var body = RectangleF.Inflate(ClientRectangle, -UiTheme.HomePagePadding, -UiTheme.HomePagePadding);
            RoundRect.Fill(g, body, UiTheme.RadiusLarge, UiTheme.Blend(UiTheme.Background, UiTheme.Accent, UiTheme.PillTint / 2));
            using (GraphicsPath path = RoundRect.Path(body, UiTheme.RadiusLarge))
            using (var pen = new Pen(UiTheme.Accent, UiTheme.FocusRingWidth) { DashStyle = DashStyle.Dash })
                g.DrawPath(pen, path);
            int iconH = UiTheme.IconFont(UiTheme.HomeIconSize).Height, textH = UiTheme.TitleFont.Height, y = (Height - iconH - textH - UiTheme.Space3) / 2;
            var mid = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(g, IconGlyphs.Film, UiTheme.IconFont(UiTheme.HomeIconSize), new Rectangle(0, y, Width, iconH), UiTheme.Accent, mid);
            TextRenderer.DrawText(g, UiText.T("home.dropHere"), UiTheme.TitleFont, new Rectangle(0, y + iconH + UiTheme.Space3, Width, textH), UiTheme.Text, mid);
        }
    }

    /// <summary>Çok sayıda çocuk değişirken titremeyi önler: using bloğu boyunca kontrol çizilmez, sonunda bir kez çizilir.</summary>
    internal sealed class RedrawPause : IDisposable
    {
        private const int WM_SETREDRAW = 0x000B;
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        private readonly Control _control;

        public RedrawPause(Control control)
        {
            if (!control.IsHandleCreated || !control.Visible) return;   // görünmeyen pencereye WM_SETREDRAW(1) onu "görünür" işaretler
            _control = control;
            SendMessage(control.Handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
        }

        public void Dispose()
        {
            if (_control == null || _control.IsDisposed || !_control.IsHandleCreated) return;
            SendMessage(_control.Handle, WM_SETREDRAW, (IntPtr)1, IntPtr.Zero);
            _control.Invalidate(true);
        }
    }
}
