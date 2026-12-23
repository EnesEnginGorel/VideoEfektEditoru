using System;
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
    /// Özel eğri düzenleyici (CSS cubic-bezier ile aynı): kare alanda eğri + iki sürüklenebilir tutamak.
    /// Eğri (0,0) noktasından (1,1) noktasına gider; P1 = (x1,y1) başlangıcı, P2 = (x2,y2) bitişi çeker — eğri tutamaklardan GEÇMEZ,
    /// onlara doğru bükülür (tutamağı uzağa çekersen eğri o yöne daha çok büzülür). x zaman (0..1), y ilerleme (−1..2: aşmak serbest).
    /// Altında dört sayı kutusu, kopyalanabilir cubic-bezier(...) metni ve hazır eğriler (ease, ease-in, ease-out, ease-in-out).
    /// ValueChanged: canlı (her harekette); ValueCommitted: fare bırakılınca / sayı kutusu bitince bir kez (tek geri al adımı).
    /// </summary>
    public class BezierEditor : UserControl, IThemeAware
    {
        private const double YMin = -1.0, YMax = 2.0;

        private static readonly string[] PresetNames = { "ease", "ease-in", "ease-out", "ease-in-out" };
        private static readonly double[][] PresetValues =
        {
            new[] { 0.25, 0.1, 0.25, 1.0 }, new[] { 0.42, 0.0, 1.0, 1.0 }, new[] { 0.0, 0.0, 0.58, 1.0 }, new[] { 0.42, 0.0, 0.58, 1.0 }
        };

        private double _x1 = 0.25, _y1 = 0.1, _x2 = 0.25, _y2 = 1.0;
        private readonly NumberBox[] _boxes = new NumberBox[4];
        private readonly TextBox _text = new TextBox();
        private readonly RoundButton[] _presets = new RoundButton[4];
        private int _drag = -1;
        private int _hot = -1;
        private bool _dragChanged;
        private bool _sync;

        public event EventHandler ValueChanged;
        public event EventHandler ValueCommitted;

        public BezierEditor()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            string[] names = { "x1", "y1", "x2", "y2" };
            for (int i = 0; i < 4; i++)
            {
                int index = i;
                var box = new NumberBox
                {
                    DecimalPlaces = 2,
                    Increment = 0.05m,
                    Minimum = (i % 2 == 0) ? 0m : (decimal)YMin,
                    Maximum = (i % 2 == 0) ? 1m : (decimal)YMax,
                    AccessibleName = names[i]
                };
                box.ValueChanged += (s, e) => OnBoxChanged(index);
                _boxes[i] = box;
                Controls.Add(box);
            }
            _text.ReadOnly = true;
            _text.BorderStyle = BorderStyle.FixedSingle;
            _text.AccessibleName = UiText.T("curve.bezierText");
            Controls.Add(_text);
            for (int i = 0; i < 4; i++)
            {
                int index = i;
                var b = new RoundButton { Text = PresetNames[i], Kind = ButtonKind.Secondary, AccessibleName = PresetNames[i] };
                b.Click += (s, e) => ApplyPreset(index);
                _presets[i] = b;
                Controls.Add(b);
            }
            Size = DefaultSize;
            ShowValues();
        }

        protected override Size DefaultSize
        {
            get
            {
                int h = UiTheme.Space2 + UiTheme.BezierPlotSize + UiTheme.Space2 + CaptionHeight + UiTheme.ControlHeight + UiTheme.Space2
                        + UiTheme.ControlHeight + UiTheme.Space2 + 2 * UiTheme.ButtonHeight + UiTheme.Space1 + UiTheme.Space2;   // hazır eğriler 2×2
                return new Size(UiTheme.GalleryLabelWidth + 3 * (UiTheme.GalleryCellWidth + UiTheme.Space1) + 2 * UiTheme.Space2, h);
            }
        }

        private static int CaptionHeight { get { return TextRenderer.MeasureText("x1", UiTheme.CaptionFont).Height; } }

        public double X1 { get { return _x1; } }
        public double Y1 { get { return _y1; } }
        public double X2 { get { return _x2; } }
        public double Y2 { get { return _y2; } }

        /// <summary>cubic-bezier(x1, y1, x2, y2) metni (CSS yazımı, InvariantCulture).</summary>
        [Browsable(false)]
        public string Value { get { return CubicBezier.Format(_x1, _y1, _x2, _y2); } }

        [Browsable(false)]
        public NumberBox[] NumberBoxes { get { return _boxes; } }
        [Browsable(false)]
        public TextBox TextField { get { return _text; } }
        [Browsable(false)]
        public RoundButton[] PresetButtons { get { return _presets; } }
        [Browsable(false)]
        public bool IsDragging { get { return _drag >= 0; } }

        /// <summary>Metinden kurar (geçersizse varsayılan "ease"). Olay ÜRETMEZ.</summary>
        public void SetValue(string text)
        {
            string err;
            CubicBezier b = CubicBezier.TryGet(text, out err);
            if (b != null) { _x1 = b.X1; _y1 = b.Y1; _x2 = b.X2; _y2 = b.Y2; }
            else { _x1 = 0.25; _y1 = 0.1; _x2 = 0.25; _y2 = 1.0; }
            ShowValues();
        }

        public void ApplyTheme()
        {
            _text.BackColor = UiTheme.InputBackground;
            _text.ForeColor = UiTheme.Text;
            _text.Font = UiTheme.MonoFont;
            Invalidate();
        }

        // ---------------------------------------------------------------- Geometri

        /// <summary>Kare alanın dikdörtgeni (üstte, ortalanmış).</summary>
        public RectangleF PlotRect
        {
            get
            {
                float side = Math.Min(UiTheme.BezierPlotSize, Width - 2 * UiTheme.Space2);
                return new RectangleF((Width - side) / 2f, UiTheme.Space2, side, side);
            }
        }

        private PointF ToPixel(double x, double y)
        {
            RectangleF r = PlotRect;
            return new PointF(r.Left + (float)(x * r.Width), r.Bottom - (float)((y - YMin) / (YMax - YMin) * r.Height));
        }

        /// <summary>Tutamağın merkezi (0 = P1, 1 = P2), denetim pikseli.</summary>
        public PointF HandleCenter(int handle)
        {
            return handle == 0 ? ToPixel(_x1, _y1) : ToPixel(_x2, _y2);
        }

        private int HandleAt(Point p)
        {
            int best = -1;
            double bestD = UiTheme.BezierHandleHitPx * UiTheme.BezierHandleHitPx;
            for (int i = 0; i < 2; i++)
            {
                PointF c = HandleCenter(i);
                double d = (p.X - c.X) * (p.X - c.X) + (p.Y - c.Y) * (p.Y - c.Y);
                if (d <= bestD) { bestD = d; best = i; }
            }
            return best;
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (_presets[3] == null) return;   // kurucu henüz bitmedi
            int pad = UiTheme.Space2;
            int innerW = Width - 2 * pad;
            int y = pad + (int)PlotRect.Height + UiTheme.Space2 + CaptionHeight;
            int gap = UiTheme.Space1;
            int boxW = (innerW - 3 * gap) / 4;
            for (int i = 0; i < 4; i++) _boxes[i].SetBounds(pad + i * (boxW + gap), y, boxW, UiTheme.ControlHeight);
            y += UiTheme.ControlHeight + UiTheme.Space2;
            _text.SetBounds(pad, y + (UiTheme.ControlHeight - _text.Height) / 2, innerW, _text.Height);
            y += UiTheme.ControlHeight + UiTheme.Space2;
            int btnW = (innerW - gap) / 2;   // "ease-in-out" 4'lü sıraya sığmaz: 2×2
            for (int i = 0; i < 4; i++)
                _presets[i].SetBounds(pad + (i % 2) * (btnW + gap), y + (i / 2) * (UiTheme.ButtonHeight + gap), btnW, UiTheme.ButtonHeight);
        }

        // ---------------------------------------------------------------- Fare

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            int h = HandleAt(e.Location);
            if (h < 0) return;
            _drag = h;
            _dragChanged = false;
            Capture = true;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_drag >= 0)
            {
                RectangleF r = PlotRect;
                double x = Math.Max(0.0, Math.Min(1.0, (e.X - r.Left) / r.Width));
                double y = YMin + (r.Bottom - e.Y) / r.Height * (YMax - YMin);
                y = Math.Max(YMin, Math.Min(YMax, y));
                x = Math.Round(x, 2);
                y = Math.Round(y, 2);
                if (_drag == 0) { if (x == _x1 && y == _y1) return; _x1 = x; _y1 = y; }
                else { if (x == _x2 && y == _y2) return; _x2 = x; _y2 = y; }
                _dragChanged = true;
                ShowValues();
                Raise(ValueChanged);
                return;
            }
            int over = HandleAt(e.Location);
            if (over != _hot) { _hot = over; Cursor = over >= 0 ? Cursors.SizeAll : Cursors.Default; Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left) EndDrag();
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture) EndDrag();
        }

        private void EndDrag()
        {
            if (_drag < 0) return;
            _drag = -1;
            if (Capture) Capture = false;
            Invalidate();
            if (_dragChanged) { _dragChanged = false; Raise(ValueCommitted); }
        }

        private void OnBoxChanged(int index)
        {
            if (_sync) return;
            double v = (double)_boxes[index].Value;
            switch (index)
            {
                case 0: _x1 = v; break;
                case 1: _y1 = v; break;
                case 2: _x2 = v; break;
                default: _y2 = v; break;
            }
            ShowValues();
            Raise(ValueChanged);
            Raise(ValueCommitted);
        }

        private void ApplyPreset(int index)
        {
            double[] v = PresetValues[index];
            _x1 = v[0]; _y1 = v[1]; _x2 = v[2]; _y2 = v[3];
            ShowValues();
            Raise(ValueChanged);
            Raise(ValueCommitted);
        }

        private void Raise(EventHandler handler)
        {
            if (handler != null) handler(this, EventArgs.Empty);
        }

        private void ShowValues()
        {
            _sync = true;
            try
            {
                double[] v = { _x1, _y1, _x2, _y2 };
                for (int i = 0; i < 4; i++) _boxes[i].Value = (decimal)v[i];
                _text.Text = Value;
            }
            finally { _sync = false; }
            Invalidate();
        }

        // ---------------------------------------------------------------- Çizim

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            RoundRect.Smooth(g);
            RectangleF r = PlotRect;

            RoundRect.Fill(g, r, UiTheme.RadiusSmall, UiTheme.InputBackground);
            RoundRect.Stroke(g, r, UiTheme.RadiusSmall, UiTheme.Border, UiTheme.InputBorderWidth);

            // birim kare (x 0..1, y 0..1) ve y = 0 / 1 çizgileri
            PointF a = ToPixel(0, 0), b = ToPixel(1, 1);
            using (var pen = new Pen(UiTheme.Border, UiTheme.InputBorderWidth) { DashStyle = DashStyle.Dot })
            {
                g.DrawRectangle(pen, a.X, b.Y, b.X - a.X, a.Y - b.Y);
            }

            // tutamak çizgileri: (0,0)→P1 ve (1,1)→P2
            PointF p1 = HandleCenter(0), p2 = HandleCenter(1);
            using (var pen = new Pen(UiTheme.MutedText, UiTheme.InputBorderWidth))
            {
                g.DrawLine(pen, a, p1);
                g.DrawLine(pen, b, p2);
            }

            // eğri: aynı çözücü (Easing → CubicBezier)
            var pts = new PointF[65];
            for (int i = 0; i < pts.Length; i++)
            {
                double u = i / 64.0;
                pts[i] = ToPixel(u, Easing.Progress(Value, u));
            }
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(UiTheme.Accent, UiTheme.EnvelopeLineWidth) { LineJoin = LineJoin.Round })
                g.DrawLines(pen, pts);
            g.SmoothingMode = old;

            // tutamaklar
            Color ring = UiTheme.InputBackground;
            for (int i = 0; i < 2; i++)
            {
                bool hot = i == _hot || i == _drag;
                float d = UiTheme.BezierHandleSize + (hot ? UiTheme.Space1 : 0);
                PointF c = i == 0 ? p1 : p2;
                var hr = new RectangleF(c.X - d / 2f, c.Y - d / 2f, d, d);
                using (var brush = new SolidBrush(hot ? UiTheme.AccentHover : UiTheme.Accent)) g.FillEllipse(brush, hr);
                using (var pen = new Pen(ring, UiTheme.InputFocusBorderWidth)) g.DrawEllipse(pen, hr);
                TextRenderer.DrawText(g, i == 0 ? "1" : "2", UiTheme.CaptionFont, Rectangle.Round(hr), UiTheme.AccentText,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }

            // sayı kutusu başlıkları
            string[] names = { "x1", "y1", "x2", "y2" };
            for (int i = 0; i < 4; i++)
                TextRenderer.DrawText(g, names[i], UiTheme.CaptionFont, new Point(_boxes[i].Left, _boxes[i].Top - CaptionHeight), UiTheme.MutedText,
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }
    }
}
