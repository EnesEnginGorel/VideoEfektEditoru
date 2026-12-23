using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SandboxShared
{
    /// <summary>
    /// GERÇEK ekran görüntüsü (screen_*.png): DrawToBitmap yerli (Windows'un çizdiği) kaydırma çubuğu, başlık çubuğu gibi parçaları
    /// formun kendi çizimiyle yeniden üretir, bu yüzden gerçek görünümü göstermez. Burada form ekranda gösterilir ve
    /// Graphics.CopyFromScreen ile piksel okunur. Pencere başka pencerenin altında kalırsa (ya da oturum görüntü almıyorsa)
    /// CopyFromScreen yanlış şey yakalar: bunu PrintWindow(PW_RENDERFULLCONTENT) görüntüsüyle karşılaştırıp anlarız ve yedek olarak
    /// onu kaydederiz. Sonuç bilgi amaçlıdır; çağıran KALDI saymamalıdır.
    /// Bu dosya tools\Shared\ altındadır; ilgili *Sandbox.csproj'lar onu Link ile derler.
    /// </summary>
    internal static class ScreenCapture
    {
        [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
        private const uint PW_RENDERFULLCONTENT = 2;

        /// <summary>Formu ekranda gösterip PNG'ye alır. Dönüş: hangi yöntem kullanıldı (kısa metin) ve ekran görüntüsü gerçekten pencereyi içeriyor mu.</summary>
        public static string Capture(Form form, string pngPath, Action pump)
        {
            Rectangle oldBounds = form.Bounds;
            bool oldTop = form.TopMost;
            FormStartPosition oldStart = form.StartPosition;
            try
            {
                form.StartPosition = FormStartPosition.Manual;
                Rectangle area = Screen.PrimaryScreen.WorkingArea;
                form.Location = new Point(area.Left + 10, area.Top + 10);
                form.TopMost = true;
                if (!form.Visible) form.Show();
                form.Activate();
                for (int i = 0; i < 10; i++) { pump(); System.Threading.Thread.Sleep(40); }

                using (var screen = new Bitmap(form.Width, form.Height))
                using (var printed = new Bitmap(form.Width, form.Height))
                {
                    bool readable = true;
                    try { using (var g = Graphics.FromImage(screen)) g.CopyFromScreen(form.Location, Point.Empty, form.Size); }
                    catch (System.ComponentModel.Win32Exception) { readable = false; }   // ayrı (görünmeyen) masaüstünde ekran okunamaz → PrintWindow
                    using (var g = Graphics.FromImage(printed))
                    {
                        IntPtr hdc = g.GetHdc();
                        try { PrintWindow(form.Handle, hdc, PW_RENDERFULLCONTENT); }
                        finally { g.ReleaseHdc(hdc); }
                    }
                    double diff = readable ? MeanDifference(screen, printed) : 255;
                    bool screenOk = diff < 12;   // 0–255 ölçeğinde ortalama fark; aynı pencere ise ~0
                    (screenOk ? screen : printed).Save(pngPath, ImageFormat.Png);
                    return screenOk ? "CopyFromScreen (fark " + diff.ToString("0.0") + ")"
                                    : "PrintWindow (CopyFromScreen pencereyi yakalayamadı, fark " + diff.ToString("0.0") + ": pencere başka pencerenin altında ya da oturum görüntü almıyor)";
                }
            }
            finally
            {
                form.TopMost = oldTop;
                form.StartPosition = oldStart;
                form.Bounds = oldBounds;
                pump();
            }
        }

        /// <summary>
        /// Kaydedilmiş ekran görüntüsünde kontrolün bir şeridinin ortalama parlaklığı (0–255) ve yargısı.
        /// part: "right" = sağ kenardaki dikey kaydırma çubuğu şeridi, "bottom" = alttaki yatay çubuk şeridi, "title" = formun başlık çubuğu.
        /// Ok düğmeleri/köşe ortalamayı bozmasın diye uçlardan 22 px atlanır.
        /// </summary>
        public static string Describe(string pngPath, Form form, Control c, string part)
        {
            using (var bmp = new Bitmap(pngPath))
            {
                Rectangle r;
                if (part == "title")
                    r = new Rectangle(40, 6, Math.Max(10, form.Width / 3), 20);
                else
                {
                    Rectangle sc = c.RectangleToScreen(c.ClientRectangle);
                    sc.Offset(-form.Location.X, -form.Location.Y);
                    r = part == "right" ? new Rectangle(sc.Right - 14, sc.Top + 22, 12, Math.Max(4, sc.Height - 44))
                                        : new Rectangle(sc.Left + 22, sc.Bottom - 14, Math.Max(4, sc.Width - 44), 12);
                }
                double sum = 0; int n = 0;
                for (int y = Math.Max(0, r.Top); y < Math.Min(bmp.Height, r.Bottom); y++)
                    for (int x = Math.Max(0, r.Left); x < Math.Min(bmp.Width, r.Right); x++)
                    {
                        Color p = bmp.GetPixel(x, y);
                        sum += 0.2126 * p.R + 0.7152 * p.G + 0.0722 * p.B;
                        n++;
                    }
                double mean = n == 0 ? 255 : sum / n;
                return "parlaklık " + mean.ToString("0") + " → " + (mean < 110 ? "KOYU" : "AÇIK GRİ");
            }
        }

        private static double MeanDifference(Bitmap a, Bitmap b)
        {
            double sum = 0; int n = 0;
            for (int y = 4; y < a.Height; y += 7)
                for (int x = 4; x < a.Width; x += 7)
                {
                    Color p = a.GetPixel(x, y), q = b.GetPixel(x, y);
                    sum += (Math.Abs(p.R - q.R) + Math.Abs(p.G - q.G) + Math.Abs(p.B - q.B)) / 3.0;
                    n++;
                }
            return n == 0 ? 0 : sum / n;
        }
    }
}
