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

        // Zaman çizgisi (G10a): kategori renkleri çubuk rengidir; beyaz yazı üstünde okunacak kadar koyu seçildi
        public static readonly Color TimelineBackground = Color.FromArgb(40, 40, 46);
        public static readonly Color TimelineLane = Color.FromArgb(48, 48, 55);
        public static readonly Color TimelineLaneAlt = Color.FromArgb(44, 44, 51);
        public static readonly Color TimelineRuler = Color.FromArgb(32, 32, 37);
        public static readonly Color TimelineRulerText = Color.FromArgb(190, 190, 200);
        public static readonly Color TimelineGrid = Color.FromArgb(70, 70, 80);
        public static readonly Color TimelineBarText = Color.White;
        public static readonly Color TimelineVideoBar = Color.FromArgb(70, 80, 100);
        public static readonly Color TimelineMarker = Color.FromArgb(240, 190, 40);
        public static readonly Color TimelineSnapGuide = Color.FromArgb(255, 255, 255);
        public static readonly Color TimelineGhost = Color.FromArgb(200, 255, 255, 255);
        public static readonly Color TimelinePackLine = Color.FromArgb(240, 190, 40);
        public static readonly Color TimelineCategoryPulse = Color.FromArgb(190, 70, 60);       // Darbe
        public static readonly Color TimelineCategoryColor = Color.FromArgb(40, 140, 90);       // Renk
        public static readonly Color TimelineCategoryDistortion = Color.FromArgb(130, 80, 180); // Bozulma
        public static readonly Color TimelineCategoryTexture = Color.FromArgb(160, 120, 40);    // Doku
        public static readonly Color TimelineCategoryFrame = Color.FromArgb(40, 120, 170);      // Çerçeve
        public static readonly Color TimelineCategoryOther = Color.FromArgb(110, 110, 120);

        // Kütüphane paneli (G10b): seçili kart rengi
        public static readonly Color CardSelectedBackground = SystemColors.Highlight;
        public static readonly Color CardSelectedText = SystemColors.HighlightText;

        /// <summary>Efekt kategorisinin rengi (zaman çizgisi çubuğu ve kütüphane kartı aynı rengi kullanır).</summary>
        public static Color CategoryColor(string category)
        {
            switch (category)
            {
                case "Darbe": return TimelineCategoryPulse;
                case "Renk": return TimelineCategoryColor;
                case "Bozulma": return TimelineCategoryDistortion;
                case "Doku": return TimelineCategoryTexture;
                case "Çerçeve": return TimelineCategoryFrame;
                default: return TimelineCategoryOther;
            }
        }

        // Yazı tipleri
        public static readonly Font BoldFont = new Font("Segoe UI", 9f, FontStyle.Bold);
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
        public const int CardHeight = 44;
        public const int CardStripWidth = 6;

        // Preset kartları (G14): küçük resim 16:9; canlı önizleme küçük resmin iki katı
        public const int ThumbWidth = 160;
        public const int ThumbHeight = 90;
        public const int PreviewThumbWidth = 320;
        public const int PreviewThumbHeight = 180;
        /// <summary>Preset kartının altındaki bir metin satırının yüksekliği (ad, efekt adı).</summary>
        public const int CardTextLineHeight = 20;

        // Shader editörü (G12): örnek kare önizlemesi 16:9; kod kutusunun sol kenar sütunu (satır numaraları)
        public const int ShaderPreviewWidth = 320;
        public const int ShaderPreviewHeight = 180;
        public const int GutterWidth = 48;
        public const int ErrorListHeight = 160;
        public const int CodeTabSpaces = 4;
        public static readonly Color GutterBackground = SystemColors.ControlLight;
        public static readonly Color GutterText = SystemColors.GrayText;

        /// <summary>Formu temaya getirir; alt kontroller yazı tipini ve rengi miras alır.</summary>
        public static void Apply(Control root)
        {
            root.BackColor = Background;
            root.ForeColor = Text;
            root.Font = BodyFont;
        }
    }
}
