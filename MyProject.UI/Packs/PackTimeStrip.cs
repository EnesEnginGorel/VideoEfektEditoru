using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using MyProject.UI.Controls;
using MyProject.UI.Theme;

namespace MyProject.UI.Packs
{
    /// <summary>
    /// Paketin zaman şeridi: yatay eksen 0 … paket süresi; her öğe kendi şeridinde, kategori rengiyle bir çubuk
    /// (başlangıç = gecikme, uzunluk = presetin zarf süresi). Zaman çizgisindeki çubuklarla aynı renkler: hangi öğenin ne zaman
    /// başlayıp bittiği, hangilerinin üst üste bindiği tek bakışta görünür. Hesap PackTiming'den gelir; burası yalnız çizer.
    /// </summary>
    internal sealed class PackTimeStrip : Control, IThemeAware
    {
        /// <summary>Bir öğenin çubuğu: paket başından [StartMs, EndMs) aralığı ve rengi.</summary>
        public struct Bar
        {
            public int StartMs;
            public int EndMs;
            public Color Color;
        }

        private const int LaneGap = 2;
        private const int MinLaneHeight = 3;
        private const int MinBarWidth = 3;

        private readonly List<Bar> _bars = new List<Bar>();

        public PackTimeStrip()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw, true);
            Height = UiTheme.TimeStripHeight;
            AccessibleName = "Paket zaman şeridi";
            AccessibleRole = AccessibleRole.Graphic;
        }

        protected override Size DefaultSize { get { return new Size(UiTheme.SidePanelWidth, UiTheme.TimeStripHeight); } }

        /// <summary>Çizilen çubuk sayısı (öğe sayısına eşit).</summary>
        public int BarCount { get { return _bars.Count; } }

        /// <summary>Çubuklar (görsel sırayla; test ve dış kullanım).</summary>
        public IList<Bar> Bars { get { return _bars.AsReadOnly(); } }

        /// <summary>Şeridin gösterdiği toplam süre (ms): en geç biten çubuğun bitişi.</summary>
        public int TotalMs
        {
            get
            {
                int total = 0;
                foreach (Bar b in _bars) total = Math.Max(total, b.EndMs);
                return total;
            }
        }

        public void SetBars(IEnumerable<Bar> bars)
        {
            _bars.Clear();
            if (bars != null) _bars.AddRange(bars);
            Invalidate();
        }

        public void ApplyTheme() { Invalidate(); }

        private static int LabelHeight { get { return TextRenderer.MeasureText("0", UiTheme.CaptionFont).Height; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            RoundRect.Smooth(g);

            // Şerit zemini: yuvarlak giriş zemini + ince kenar; altında zaman etiketleri
            var track = new RectangleF(0, 0, Width, Height - LabelHeight - UiTheme.Space1);
            RoundRect.Fill(g, track, UiTheme.RadiusSmall, UiTheme.InputBackground);
            RoundRect.Stroke(g, track, UiTheme.RadiusSmall, UiTheme.Border, UiTheme.InputBorderWidth);

            const TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
            int total = TotalMs;
            if (_bars.Count == 0 || total <= 0)
            {
                TextRenderer.DrawText(g, "Pakete öğe ekleyince süreleri burada görünür", UiTheme.CaptionFont, Rectangle.Round(track),
                    UiTheme.MutedText, flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }

            var plot = RectangleF.Inflate(track, -UiTheme.Space2, -UiTheme.Space1);
            float laneHeight = Math.Max(MinLaneHeight, Math.Min(UiTheme.TimeStripBarHeight, plot.Height / _bars.Count - LaneGap));
            for (int i = 0; i < _bars.Count; i++)
            {
                Bar b = _bars[i];
                float x0 = plot.Left + (float)b.StartMs / total * plot.Width;
                float x1 = plot.Left + (float)b.EndMs / total * plot.Width;
                var rect = new RectangleF(x0, plot.Top + i * (laneHeight + LaneGap), Math.Max(MinBarWidth, x1 - x0), laneHeight);
                RoundRect.Fill(g, rect, laneHeight / 2f, b.Color);
            }

            // 0 ve toplam süre etiketleri
            int top = (int)track.Bottom + UiTheme.Space1 / 2;
            TextRenderer.DrawText(g, "0", UiTheme.CaptionFont, new Rectangle(0, top, Width / 2, Height - top), UiTheme.MutedText, flags | TextFormatFlags.Left);
            TextRenderer.DrawText(g, PackTiming.FormatSeconds(total), UiTheme.CaptionFont, new Rectangle(Width / 2, top, Width / 2, Height - top),
                UiTheme.MutedText, flags | TextFormatFlags.Right);
        }
    }
}
