using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using MyProject.UI.Controls;

namespace MyProject.UI.Presets
{
    /// <summary>ThumbnailRenderer'ın verdiği ham BGRA baytlarını Bitmap'e çevirir. YALNIZ UI iş parçacığında çağrılır.</summary>
    internal static class ThumbBitmap
    {
        /// <summary>LockBits ile tek kopya. Dönen Bitmap'i çağıran bırakır (GDI sızıntısı olmasın).</summary>
        public static Bitmap FromBgra(byte[] bgra, int width, int height)
        {
            if (bgra == null) throw new ArgumentNullException("bgra");
            if (width <= 0 || height <= 0 || bgra.Length < width * height * 4)
                throw new ArgumentException("Tampon en az " + width + "x" + height + "x4 bayt olmalı.", "bgra");

            // Kareler opak: Premultiplied ile Straight aynı görünür; PArgb çizimi daha hızlıdır
            var bmp = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            try
            {
                int rowBytes = width * 4;
                for (int y = 0; y < height; y++)
                    Marshal.Copy(bgra, y * rowBytes, data.Scan0 + y * data.Stride, rowBytes);
            }
            finally
            {
                bmp.UnlockBits(data);
            }
            return bmp;
        }

        /// <summary>
        /// Resmi yuvarlak köşeli dikdörtgenin İÇİNE çizer. Resim "fırça" yapılıp yuvarlak yol doldurulur: köşeler yumuşatılır
        /// (kırpma bölgesi kenarı pürüzlü bırakırdı). dest boyutu resimden farklıysa resim ölçeklenir.
        /// </summary>
        public static void DrawRounded(Graphics g, Image image, Rectangle dest, float radius)
        {
            using (var brush = new TextureBrush(image, WrapMode.Clamp))
            using (var path = RoundRect.Path(dest, radius))
            {
                brush.TranslateTransform(dest.X, dest.Y);
                brush.ScaleTransform(dest.Width / (float)image.Width, dest.Height / (float)image.Height);
                g.FillPath(brush, path);
            }
        }
    }
}
