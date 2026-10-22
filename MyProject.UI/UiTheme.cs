using System.Drawing;
using System.Windows.Forms;

namespace MyProject.UI
{
    /// <summary>
    /// Yeni ekranların TEK görünüm kaynağı (K-028): renk, yazı tipi, boşluk. Formlarda sabit Color/Font/piksel yazılmaz;
    /// görsel tasarım aşamasında yalnız bu dosya değişir.
    /// </summary>
    internal static class UiTheme
    {
        // Renkler
        public static readonly Color Background = SystemColors.Control;
        public static readonly Color Surface = SystemColors.Window;
        public static readonly Color Text = SystemColors.ControlText;
        public static readonly Color MutedText = SystemColors.GrayText;
        public static readonly Color Accent = Color.FromArgb(0, 120, 215);
        public static readonly Color Danger = Color.FromArgb(196, 43, 28);
        public static readonly Color PreviewBackground = Color.Black;

        // Yazı tipleri
        public static readonly Font BodyFont = new Font("Segoe UI", 9f);
        public static readonly Font HeaderFont = new Font("Segoe UI", 11f, FontStyle.Bold);
        public static readonly Font MonoFont = new Font("Consolas", 9f);

        // Boşluklar ve boyutlar (piksel, 96 dpi)
        public const int Gap = 8;
        public const int SmallGap = 4;
        public const int ButtonHeight = 30;
        public const int ButtonWidth = 110;
        public const int RowHeight = 28;
        public const int LabelWidth = 140;
        public const int SidePanelWidth = 320;

        /// <summary>Formu temaya getirir; alt kontroller yazı tipini ve rengi miras alır.</summary>
        public static void Apply(Control root)
        {
            root.BackColor = Background;
            root.ForeColor = Text;
            root.Font = BodyFont;
        }
    }
}
