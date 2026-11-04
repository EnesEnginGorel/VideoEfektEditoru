using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using MyProject.Effects;
using MyProject.UI.Theme;

namespace MyProject.UI.Controls
{
    /// <summary>
    /// Eğri (Easing adı ya da cubic-bezier) resmi: motorun KULLANDIĞI aynı fonksiyonla (Easing.Progress) örneklenir —
    /// minik resimde gördüğün şekil, videoda efektin izleyeceği şekildir. Galeri, eğri düğmesi ve Bezier düzenleyici ortak kullanır.
    /// Dikey ölçek eğriye uyar: 0..1 aralığı her zaman görünür; back/elastic gibi taşan eğrilerde taşma da görünür.
    /// </summary>
    internal static class CurveDrawing
    {
        public const int Samples = 48;

        /// <summary>Eğrinin görünmesi gereken değer aralığı (en az 0..1).</summary>
        public static void Range(string curve, out double lo, out double hi)
        {
            lo = 0.0;
            hi = 1.0;
            for (int i = 0; i <= Samples; i++)
            {
                double v = Easing.Progress(curve, i / (double)Samples);
                if (v < lo) lo = v;
                if (v > hi) hi = v;
            }
        }

        /// <summary>u (0..1) anındaki nokta: x zamandır, y ilerleme (üstte büyük).</summary>
        public static PointF PointAt(string curve, RectangleF r, double u, double lo, double hi)
        {
            double v = Easing.Progress(curve, u);
            float x = r.Left + (float)(u * r.Width);
            float y = r.Bottom - (float)((v - lo) / (hi - lo) * r.Height);
            return new PointF(x, y);
        }

        public static PointF[] Points(string curve, RectangleF r, double lo, double hi)
        {
            var pts = new PointF[Samples + 1];
            for (int i = 0; i <= Samples; i++) pts[i] = PointAt(curve, r, i / (double)Samples, lo, hi);
            return pts;
        }

        /// <summary>Eğriyi r içine çizer. guides: 0 ve 1 seviyelerinde ince kılavuz çizgileri.</summary>
        public static void Draw(Graphics g, string curve, RectangleF r, Color color, float width, bool guides)
        {
            double lo, hi;
            Range(curve, out lo, out hi);
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (guides)
            {
                using (var pen = new Pen(UiTheme.WithOpacity(UiTheme.Border, 0.8), UiTheme.InputBorderWidth) { DashStyle = DashStyle.Dot })
                {
                    float y0 = r.Bottom - (float)((0 - lo) / (hi - lo) * r.Height);
                    float y1 = r.Bottom - (float)((1 - lo) / (hi - lo) * r.Height);
                    g.DrawLine(pen, r.Left, y0, r.Right, y0);
                    g.DrawLine(pen, r.Left, y1, r.Right, y1);
                }
            }
            using (var pen = new Pen(color, width) { LineJoin = LineJoin.Round })
                g.DrawLines(pen, Points(curve, r, lo, hi));
            g.SmoothingMode = old;
        }
    }
}
