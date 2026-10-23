using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.UI.Theme;

namespace MyProject.UI.Controls
{
    /// <summary>
    /// Zarfın (envelope) resmi: yatay eksen zaman (0 … yükseliş + tutma + sönüm, ms), dikey eksen efektin gücü (uEnv, 0…1).
    /// Eğri, motorun render sırasında kullandığı AYNI fonksiyonla (EnvelopeSpec.Evaluate) örneklenir: ekranda gördüğün şekil,
    /// videoda efektin gerçekten izlediği şekildir. Accent çizgi + altında %20 Accent dolgu; yükseliş ve tutma bitişlerinde
    /// ince dikey çizgi, altlarında süre etiketleri.
    /// </summary>
    public class EnvelopeGraph : Control, IThemeAware
    {
        /// <summary>Eğri en az bu kadar noktadan çizilir (yumuşak görünsün; sekme/bounce eğrisinde köşe kalmasın).</summary>
        public const int MinSamples = 96;

        private int _attackMs = 40;
        private int _holdMs;
        private int _decayMs = 300;
        private string _curve = "exp";

        public EnvelopeGraph()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw, true);
            Height = UiTheme.EnvelopeGraphHeight;
            AccessibleName = "Zarf grafiği";
            AccessibleRole = AccessibleRole.Graphic;
        }

        protected override Size DefaultSize { get { return new Size(UiTheme.SidePanelWidth, UiTheme.EnvelopeGraphHeight); } }

        [DefaultValue(40)]
        public int AttackMs { get { return _attackMs; } set { _attackMs = Math.Max(0, value); Invalidate(); } }

        [DefaultValue(0)]
        public int HoldMs { get { return _holdMs; } set { _holdMs = Math.Max(0, value); Invalidate(); } }

        [DefaultValue(300)]
        public int DecayMs { get { return _decayMs; } set { _decayMs = Math.Max(0, value); Invalidate(); } }

        [DefaultValue("exp")]
        public string Curve { get { return _curve; } set { _curve = value ?? "exp"; Invalidate(); } }

        /// <summary>Dört değeri tek seferde verir (tek yeniden çizim).</summary>
        public void SetEnvelope(int attackMs, int holdMs, int decayMs, string curve)
        {
            _attackMs = Math.Max(0, attackMs);
            _holdMs = Math.Max(0, holdMs);
            _decayMs = Math.Max(0, decayMs);
            _curve = curve ?? "exp";
            Invalidate();
        }

        public void ApplyTheme() { Invalidate(); }

        // ---------------------------------------------------------------- Geometri

        private int TotalMs { get { return _attackMs + _holdMs + _decayMs; } }

        private static int LabelHeight { get { return TextRenderer.MeasureText("0", UiTheme.CaptionFont).Height; } }

        /// <summary>Eğrinin çizildiği dikdörtgen (altında etiket şeridi kalır). Tepe (1.0) üst kenar, taban (0.0) alt kenardır.</summary>
        public RectangleF PlotRect
        {
            get
            {
                float top = UiTheme.Space1;
                float bottom = Height - LabelHeight - UiTheme.Space1;
                return new RectangleF(UiTheme.Space1, top, Math.Max(1, Width - 2 * UiTheme.Space1), Math.Max(1, bottom - top));
            }
        }

        /// <summary>Zaman (ms) ve değer (0…1) → denetim pikseli.</summary>
        public PointF ToPixel(double ms, double value)
        {
            RectangleF r = PlotRect;
            double total = TotalMs;
            float x = r.Left + (total <= 0 ? 0f : (float)(ms / total * r.Width));
            float y = r.Bottom - (float)(value * r.Height);
            return new PointF(x, y);
        }

        /// <summary>
        /// Örnek zamanları: 0…toplam arası eşit aralıklı ≥ MinSamples nokta + yükseliş ve tutma bitişleri (köşeler tam yerinde olsun).
        /// </summary>
        public List<double> SampleTimes()
        {
            var times = new List<double>();
            double total = TotalMs;
            if (total <= 0) { times.Add(0); return times; }
            for (int i = 0; i < MinSamples; i++) times.Add(total * i / (MinSamples - 1));
            times.Add(_attackMs);
            times.Add(_attackMs + _holdMs);
            times.Sort();
            var unique = new List<double>();
            foreach (double t in times) if (unique.Count == 0 || t > unique[unique.Count - 1]) unique.Add(t);
            return unique;
        }

        /// <summary>
        /// Çizilen eğrinin noktaları (denetim pikseli). Değerler EnvelopeSpec.Evaluate'ten gelir — motorla aynı fonksiyon.
        /// </summary>
        public PointF[] CurvePoints
        {
            get
            {
                var spec = new EnvelopeSpec { AttackMs = _attackMs, HoldMs = _holdMs, DecayMs = _decayMs, Curve = _curve };
                List<double> times = SampleTimes();
                var pts = new PointF[times.Count];
                for (int i = 0; i < pts.Length; i++) pts[i] = ToPixel(times[i], spec.Evaluate(times[i]));
                return pts;
            }
        }

        /// <summary>Piksel y'sini 0…1 değere çevirir (test ve dış kullanım).</summary>
        public double ValueAtPixelY(float y)
        {
            RectangleF r = PlotRect;
            return (r.Bottom - y) / r.Height;
        }

        // ---------------------------------------------------------------- Çizim

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            RoundRect.Smooth(g);

            RectangleF plot = PlotRect;
            using (var basePen = new Pen(UiTheme.Border, UiTheme.InputBorderWidth))
                g.DrawLine(basePen, plot.Left, plot.Bottom, plot.Right, plot.Bottom);   // taban çizgisi = efekt yok (0)

            if (TotalMs <= 0) return;

            // Yükseliş / tutma bitişlerinde ince dikey çizgiler
            float attackX = ToPixel(_attackMs, 0).X;
            float holdX = ToPixel(_attackMs + _holdMs, 0).X;
            using (var markPen = new Pen(UiTheme.Border, UiTheme.InputBorderWidth))
            {
                g.DrawLine(markPen, attackX, plot.Top, attackX, plot.Bottom);
                if (_holdMs > 0) g.DrawLine(markPen, holdX, plot.Top, holdX, plot.Bottom);
            }

            // Eğri: altı yarı saydam Accent dolgu, üstü 2 px Accent çizgi
            PointF[] pts = CurvePoints;
            if (pts.Length >= 2)
            {
                var area = new List<PointF>(pts);
                area.Add(new PointF(pts[pts.Length - 1].X, plot.Bottom));
                area.Add(new PointF(pts[0].X, plot.Bottom));
                using (var brush = new SolidBrush(UiTheme.WithOpacity(UiTheme.Accent, UiTheme.EnvelopeFillOpacity)))
                    g.FillPolygon(brush, area.ToArray());
                using (var pen = new Pen(UiTheme.Accent, UiTheme.EnvelopeLineWidth) { LineJoin = LineJoin.Round })
                    g.DrawLines(pen, pts);
            }

            // Süre etiketleri (taban çizgisinin altında): yükseliş sonu, tutma sonu, toplam süre (sağda)
            int labelTop = (int)plot.Bottom + UiTheme.Space1 / 2;
            Rectangle attackLabel = DrawTimeLabel(g, _attackMs, attackX, labelTop, Rectangle.Empty, false);
            Rectangle last = attackLabel;
            if (_holdMs > 0) last = DrawTimeLabel(g, _attackMs + _holdMs, holdX, labelTop, last, false);
            DrawTimeLabel(g, TotalMs, plot.Right, labelTop, last, true);
        }

        /// <summary>
        /// "40 ms" etiketini x'in altına ortalar (kenarlardan taşmaz). Önceki etiketle çakışıyorsa çizmez. rightAligned: sağ kenara yaslı.
        /// Çizilen etiketin dikdörtgenini (çizilmediyse önceki) döner.
        /// </summary>
        private Rectangle DrawTimeLabel(Graphics g, int ms, float x, int top, Rectangle previous, bool rightAligned)
        {
            string text = ms.ToString(CultureInfo.InvariantCulture) + " ms";
            const TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
            Size size = TextRenderer.MeasureText(g, text, UiTheme.CaptionFont, new Size(int.MaxValue, int.MaxValue), flags);
            int left = rightAligned ? (int)Math.Round(x) - size.Width : (int)Math.Round(x - size.Width / 2f);
            left = Math.Max(0, Math.Min(Width - size.Width, left));
            var rect = new Rectangle(left, top, size.Width, size.Height);
            if (!previous.IsEmpty && rect.Left < previous.Right + UiTheme.Space1) return previous;   // çakışıyor: atla
            TextRenderer.DrawText(g, text, UiTheme.CaptionFont, rect, UiTheme.MutedText, flags);
            return rect;
        }
    }
}
