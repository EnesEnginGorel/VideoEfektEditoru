using System.Drawing;
using System.Windows.Forms;
using MyProject.UI.Controls;

namespace MyProject.UI.Theme
{
    /// <summary>
    /// ToolStrip / StatusStrip / ContextMenuStrip için düz, UiTheme renkli çizici (Windows'un gri-mavi çubuğu yerine).
    /// Renkler çizim anında UiTheme'den okunur: tema değişince yeniden çizim yeter. Menü zemini SurfaceRaised + ince Border,
    /// durum çubuğu Surface; üstüne gelinen menü öğesi SurfaceHover ve RadiusSmall köşeli.
    /// </summary>
    internal sealed class ThemeToolStripRenderer : ToolStripProfessionalRenderer
    {
        public ThemeToolStripRenderer() : base(new ProfessionalColorTable())
        {
            RoundedEdges = false;
        }

        /// <summary>Bir ContextMenuStrip / StatusStrip / ToolStrip'e bu çiziciyi ve temalı yazı tipini verir.</summary>
        public static void Style(ToolStrip strip)
        {
            strip.Renderer = new ThemeToolStripRenderer();
            strip.Font = UiTheme.BodyFont;
            var menu = strip as ToolStripDropDownMenu;
            if (menu != null) menu.ShowImageMargin = false;
            var status = strip as StatusStrip;
            if (status != null) status.SizingGrip = false;
        }

        private static bool IsMenu(ToolStrip strip) { return strip is ToolStripDropDown; }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            Color back = IsMenu(e.ToolStrip) ? UiTheme.SurfaceRaised : UiTheme.Surface;
            using (var b = new SolidBrush(back)) e.Graphics.FillRectangle(b, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            Rectangle r = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            using (var pen = new Pen(UiTheme.Border))
            {
                if (IsMenu(e.ToolStrip)) e.Graphics.DrawRectangle(pen, r);
                else if (e.ToolStrip is StatusStrip) e.Graphics.DrawLine(pen, 0, 0, e.ToolStrip.Width, 0);   // üstte ince çizgi
            }
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            var r = new RectangleF(UiTheme.Space1, 1, e.Item.Width - 2 * UiTheme.Space1, e.Item.Height - 2);
            RoundRect.Smooth(e.Graphics);
            RoundRect.Fill(e.Graphics, r, UiTheme.RadiusSmall, UiTheme.SurfaceHover);
        }

        protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            RoundRect.Smooth(e.Graphics);
            RoundRect.Fill(e.Graphics, new RectangleF(0, 0, e.Item.Width, e.Item.Height), UiTheme.RadiusSmall, UiTheme.SurfaceHover);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            Color c = e.Item.ForeColor;
            // Varsayılan (sistem) renk → tema metni; kodun bilerek verdiği renk (hata kırmızısı, bağlantı rengi) korunur
            if (c.ToArgb() == SystemColors.ControlText.ToArgb() || c.ToArgb() == SystemColors.MenuText.ToArgb()) c = UiTheme.Text;
            if (!e.Item.Enabled) c = UiTheme.WithOpacity(c, UiTheme.DisabledOpacity);
            e.TextColor = c;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            using (var pen = new Pen(UiTheme.Border))
            {
                if (e.Vertical) e.Graphics.DrawLine(pen, e.Item.Width / 2, UiTheme.Space1, e.Item.Width / 2, e.Item.Height - UiTheme.Space1);
                else e.Graphics.DrawLine(pen, UiTheme.Space2, e.Item.Height / 2, e.Item.Width - UiTheme.Space2, e.Item.Height / 2);
            }
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = UiTheme.Text;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
        {
            // Resim sütunu yok: menü zemini düz
        }

        protected override void OnRenderStatusStripSizingGrip(ToolStripRenderEventArgs e)
        {
            // Köşe tutamacı çizilmez
        }
    }
}
