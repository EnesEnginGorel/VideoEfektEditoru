using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MyProject.UI.Controls
{
    /// <summary>
    /// Yuvarlak köşeli çizimin ortak yardımcıları. WinForms'ta yuvarlak köşe = GraphicsPath (4 yay + 4 çizgi) + SmoothingMode.AntiAlias:
    /// yol bir "kalıp"tır, FillPath içini boyar, DrawPath kenarını çizer; AntiAlias kenar piksellerini zemin rengiyle harmanlayıp
    /// pürüzsüz gösterir. Kit kontrollerinin hepsi yuvarlak şekli buradan alır.
    /// </summary>
    public static class RoundRect
    {
        /// <summary>Köşeleri radius yarıçaplı dikdörtgen yolu. Yarıçap kısa kenarın yarısını aşamaz (hap biçimi sınırı).</summary>
        public static GraphicsPath Path(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float max = Math.Min(r.Width, r.Height) / 2f;
            float rad = Math.Max(0f, Math.Min(radius, max));
            if (rad < 0.5f || r.Width <= 0 || r.Height <= 0)
            {
                path.AddRectangle(r);
                return path;
            }
            float d = rad * 2f;
            path.AddArc(r.Left, r.Top, d, d, 180, 90);                       // sol üst
            path.AddArc(r.Right - d, r.Top, d, d, 270, 90);                  // sağ üst
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);             // sağ alt
            path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);                 // sol alt
            path.CloseFigure();
            return path;
        }

        /// <summary>Kenarlık çizgisi için: çizginin yarısı dışarı taşmasın diye dikdörtgeni içeri çeker.</summary>
        public static RectangleF Inset(RectangleF r, float amount)
        {
            return new RectangleF(r.X + amount, r.Y + amount, Math.Max(0, r.Width - 2 * amount), Math.Max(0, r.Height - 2 * amount));
        }

        /// <summary>Yumuşak (kenar yumuşatmalı) çizim moduna alır.</summary>
        public static void Smooth(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        }

        /// <summary>Yuvarlak dikdörtgeni doldurur.</summary>
        public static void Fill(Graphics g, RectangleF r, float radius, Color color)
        {
            using (var path = Path(r, radius))
            using (var brush = new SolidBrush(color))
                g.FillPath(brush, path);
        }

        /// <summary>Yuvarlak dikdörtgenin kenarını çizer (çizgi dikdörtgenin içinde kalır).</summary>
        public static void Stroke(Graphics g, RectangleF r, float radius, Color color, float width)
        {
            using (var path = Path(Inset(r, width / 2f), Math.Max(0f, radius - width / 2f)))
            using (var pen = new Pen(color, width))
                g.DrawPath(pen, path);
        }

        /// <summary>
        /// Klavye odağı halkası: r gövdenin dışında FocusRingGap boşlukla, FocusRingWidth kalınlığında Accent halka.
        /// (r gövde dikdörtgeni; halka onun dışına çizilir, kontrolün kendi alanı bunu içermelidir.)
        /// </summary>
        public static void FocusRing(Graphics g, RectangleF body, float radius)
        {
            float grow = UiTheme.FocusRingGap + UiTheme.FocusRingWidth;
            var ring = new RectangleF(body.X - grow, body.Y - grow, body.Width + 2 * grow, body.Height + 2 * grow);
            Stroke(g, ring, radius + grow, UiTheme.Accent, UiTheme.FocusRingWidth);
        }

        /// <summary>Kontrolün üstündeki ilk saydam olmayan zemin rengi (köşelerin dışı ebeveynle aynı görünsün diye).</summary>
        public static Color ParentBack(Control c)
        {
            for (Control p = c.Parent; p != null; p = p.Parent)
                if (p.BackColor.A == 255) return p.BackColor;
            return UiTheme.Background;
        }
    }
}
