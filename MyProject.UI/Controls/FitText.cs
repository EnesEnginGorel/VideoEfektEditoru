using System.Drawing;
using System.Windows.Forms;

namespace MyProject.UI.Controls
{
    /// <summary>Tek satırlık yazıyı yerine sığdıran çizim: sığmazsa önce kalınlık, sonra punto düşer; en küçüğü de sığmazsa "…" ile biter.</summary>
    public static class FitText
    {
        private const TextFormatFlags Line = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;

        /// <summary>Kalın → normal → küçük yazı tiplerinden bu genişliğe sığan ilki.</summary>
        public static Font FontFor(string text, int width)
        {
            foreach (Font f in new[] { UiTheme.BoldFont, UiTheme.BodyFont })
                if (Width(text, f) <= width) return f;
            return UiTheme.CaptionFont;
        }

        public static int Width(string text, Font font)
        {
            return TextRenderer.MeasureText(text ?? string.Empty, font, new Size(int.MaxValue, int.MaxValue), Line).Width;
        }

        public static void Draw(Graphics g, string text, Rectangle r, Color color)
        {
            TextRenderer.DrawText(g, text ?? string.Empty, FontFor(text, r.Width), r, color, Line | TextFormatFlags.EndEllipsis);
        }
    }
}
