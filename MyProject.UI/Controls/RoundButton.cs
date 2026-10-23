using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using MyProject.UI.Theme;

namespace MyProject.UI.Controls
{
    /// <summary>Düğmenin rolü: Primary = ekrandaki tek ana eylem (en çok bir tane), Secondary = sıradan, Ghost = çerçevesiz, Danger = silme gibi.</summary>
    public enum ButtonKind { Primary, Secondary, Ghost, Danger }

    /// <summary>
    /// Yuvarlak köşeli, düz (gölgesiz) modern düğme. Durumlar: normal / üstünde / basılı (%10 koyu) / devre dışı (%40 görünür) /
    /// klavye odağı (Accent halka). Renk ve ölçüler yalnız UiTheme'den; köşelerin dışı ebeveynin zemin rengiyle doldurulur.
    /// </summary>
    public class RoundButton : Button, IThemeAware
    {
        private ButtonKind _kind = ButtonKind.Secondary;
        private bool _hover;
        private bool _pressed;
        private bool _forceRing;

        public RoundButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
            TabStop = true;
            Font = UiTheme.BodyFont;
            Cursor = Cursors.Hand;
            TextImageRelation = TextImageRelation.ImageBeforeText;
        }

        protected override Size DefaultSize { get { return new Size(UiTheme.ButtonWidth, UiTheme.ControlHeight); } }

        /// <summary>Düğmenin rolü (renk takımı).</summary>
        [DefaultValue(ButtonKind.Secondary)]
        public ButtonKind Kind
        {
            get { return _kind; }
            set { if (_kind == value) return; _kind = value; Invalidate(); }
        }

        /// <summary>Klavye odağı halkasını odak olmadan da göster (galeri/test görüntüsü için).</summary>
        [DefaultValue(false)]
        public bool ForceFocusRing
        {
            get { return _forceRing; }
            set { if (_forceRing == value) return; _forceRing = value; Invalidate(); }
        }

        /// <summary>Tema değişti: yeniden çiz.</summary>
        public void ApplyTheme() { Invalidate(); }

        // ---------------------------------------------------------------- Durum

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            if (!Enabled) return;
            if (mevent.Button == MouseButtons.Left) { _pressed = true; Invalidate(); }
            base.OnMouseDown(mevent);
        }
        protected override void OnMouseUp(MouseEventArgs mevent)
        {
            _pressed = false; Invalidate();
            if (!Enabled) return;
            base.OnMouseUp(mevent);
        }
        protected override void OnKeyDown(KeyEventArgs kevent)
        {
            if (kevent.KeyCode == Keys.Space) { _pressed = true; Invalidate(); }
            base.OnKeyDown(kevent);
        }
        protected override void OnKeyUp(KeyEventArgs kevent)
        {
            if (kevent.KeyCode == Keys.Space) { _pressed = false; Invalidate(); }
            base.OnKeyUp(kevent);
        }
        protected override void OnClick(EventArgs e) { if (Enabled) base.OnClick(e); }
        protected override void OnEnabledChanged(EventArgs e) { if (!Enabled) { _hover = false; _pressed = false; } Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnParentBackColorChanged(EventArgs e) { Invalidate(); base.OnParentBackColorChanged(e); }

        // ---------------------------------------------------------------- Çizim

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));          // köşelerin dışı ebeveyn rengi: "kare leke" kalmaz
            RoundRect.Smooth(g);

            bool ring = Enabled && ((Focused && ShowFocusCues) || _forceRing);
            // Gövde, halkaya yer açmak için odakta iki piksel içeri çekilir (halka + boşluk = FocusRingWidth + FocusRingGap)
            int inset = ring ? UiTheme.FocusRingWidth + UiTheme.FocusRingGap : UiTheme.FocusRingWidth;
            var body = new RectangleF(inset, inset, Width - 2 * inset, Height - 2 * inset);

            Color fill, text, border = Color.Empty;
            PickColors(out fill, out text, out border);
            if (!Enabled)
            {
                fill = UiTheme.WithOpacity(fill, UiTheme.DisabledOpacity);
                text = UiTheme.WithOpacity(text, UiTheme.DisabledOpacity);
                if (!border.IsEmpty) border = UiTheme.WithOpacity(border, UiTheme.DisabledOpacity);
            }

            if (fill.A > 0) RoundRect.Fill(g, body, UiTheme.Radius, fill);
            if (!border.IsEmpty) RoundRect.Stroke(g, body, UiTheme.Radius, border, UiTheme.InputBorderWidth);
            if (ring) RoundRect.FocusRing(g, body, UiTheme.Radius);

            DrawContent(g, Rectangle.Round(body), text);
        }

        private void PickColors(out Color fill, out Color text, out Color border)
        {
            border = Color.Empty;
            bool active = Enabled;
            switch (_kind)
            {
                case ButtonKind.Primary:
                    fill = active && _pressed ? UiTheme.Darken(UiTheme.Accent, UiTheme.PressedDarken) : active && _hover ? UiTheme.AccentHover : UiTheme.Accent;
                    text = UiTheme.AccentText;
                    break;
                case ButtonKind.Danger:
                    fill = active && _pressed ? UiTheme.Darken(UiTheme.Danger, UiTheme.PressedDarken)
                         : active && _hover ? UiTheme.Blend(UiTheme.Danger, UiTheme.Text, 0.2) : UiTheme.Danger;
                    text = UiTheme.DangerText;   // Accent'in yazısı değil: kırmızı zeminde koyu temada koyu yazı, açıkta beyaz (kontrast ≥ 4,5)
                    break;
                case ButtonKind.Ghost:
                    fill = active && _pressed ? UiTheme.Darken(UiTheme.SurfaceHover, UiTheme.PressedDarken) : active && _hover ? UiTheme.SurfaceHover : Color.Transparent;
                    text = UiTheme.Text;
                    break;
                default:
                    fill = active && _pressed ? UiTheme.Darken(UiTheme.SurfaceHover, UiTheme.PressedDarken) : active && _hover ? UiTheme.SurfaceHover : UiTheme.SurfaceRaised;
                    text = UiTheme.Text;
                    border = UiTheme.Border;
                    break;
            }
        }

        private void DrawContent(Graphics g, Rectangle body, Color textColor)
        {
            Image icon = Image;
            string label = Text ?? string.Empty;
            var flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | TextFormatFlags.Left;

            int iconW = icon == null ? 0 : icon.Width;
            int gap = icon != null && label.Length > 0 ? UiTheme.IconGap : 0;
            Size textSize = label.Length == 0 ? Size.Empty : TextRenderer.MeasureText(g, label, Font, new Size(int.MaxValue, body.Height), flags);
            int avail = body.Width - 2 * UiTheme.Space2;
            int textW = Math.Min(textSize.Width, Math.Max(0, avail - iconW - gap));
            int total = iconW + gap + textW;
            int x = body.Left + (body.Width - total) / 2;

            if (icon != null)
            {
                var iconRect = new Rectangle(x, body.Top + (body.Height - icon.Height) / 2, icon.Width, icon.Height);
                if (Enabled) g.DrawImage(icon, iconRect);
                else
                {
                    var attrs = new System.Drawing.Imaging.ImageAttributes();
                    attrs.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = (float)UiTheme.DisabledOpacity });
                    g.DrawImage(icon, iconRect, 0, 0, icon.Width, icon.Height, GraphicsUnit.Pixel, attrs);
                    attrs.Dispose();
                }
                x += iconW + gap;
            }
            if (label.Length > 0)
                TextRenderer.DrawText(g, label, Font, new Rectangle(x, body.Top, textW, body.Height), textColor, flags);
        }
    }
}
