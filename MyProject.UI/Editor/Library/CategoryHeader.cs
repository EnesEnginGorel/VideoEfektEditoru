using System;
using System.Drawing;
using System.Windows.Forms;
using MyProject.UI.Controls;
using MyProject.UI.Theme;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// G81: kütüphane listesindeki katlanabilir grup başlığı: "▾ Darbe" (açık) / "▸ Darbe" (katlı).
    /// Fare ile tıklanır; klavyede Tab ile gelinir: Enter/Boşluk aç-kapat, ← katla, → aç. Kartları gizleme işi panelindir;
    /// başlık yalnız durumunu çizer ve isteği bildirir.
    /// </summary>
    public sealed class CategoryHeader : Control, IThemeAware
    {
        private bool _collapsed;
        private bool _hover;

        /// <summary>Kullanıcı başlığı açmak/kapamak istedi.</summary>
        public event EventHandler ToggleRequested;

        public CategoryHeader()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.OutlineItem;
        }

        public bool Collapsed
        {
            get { return _collapsed; }
            set { if (_collapsed == value) return; _collapsed = value; Invalidate(); }
        }

        /// <summary>Başlıkta yazan (ok işareti dahil; test).</summary>
        public string DisplayText { get { return (_collapsed ? "▸ " : "▾ ") + Text; } }

        public void ApplyTheme() { Invalidate(); }

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); AccessibleName = Text; Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            Raise();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            // Boşluk burada başlığın tuşudur (formda oynat/durdur): odak başlıktayken liste açılıp kapanır
            if (keyData == Keys.Enter || keyData == Keys.Space) { Raise(); return true; }
            if (keyData == Keys.Left || keyData == Keys.Right)
            {
                if (_collapsed == (keyData == Keys.Right)) Raise();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void Raise()
        {
            var h = ToggleRequested;
            if (h != null) h(this, EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            RoundRect.Smooth(g);
            var bounds = new RectangleF(0, 0, Width, Height);
            if (_hover) RoundRect.Fill(g, bounds, UiTheme.RadiusSmall, UiTheme.SurfaceHover);
            TextRenderer.DrawText(g, DisplayText, UiTheme.BoldFont, ClientRectangle, _hover ? UiTheme.Text : UiTheme.MutedText,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if (Focused && ShowFocusCues) RoundRect.Stroke(g, RoundRect.Inset(bounds, 1), UiTheme.RadiusSmall, UiTheme.Accent, UiTheme.InputBorderWidth);
        }
    }
}
