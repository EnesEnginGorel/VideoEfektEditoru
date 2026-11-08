using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using MyProject.UI.Theme;

namespace MyProject.UI.Controls
{
    /// <summary>
    /// İnce, yuvarlak uçlu kaydırma çubuğu (HScrollBar/VScrollBar yerine). Windows'un kendi çubuğunun teması SetWindowTheme ile
    /// değişmediği için çubuğu kendimiz çizeriz: iz yok, yalnız 8 px'lik tutamak (Border; fare üstünde / sürüklerken MutedText).
    /// API HScrollBar'a yakındır: Minimum, Maximum, LargeChange, SmallChange, Value, ValueChanged, Scroll.
    /// Değer aralığı HScrollBar'daki gibidir: Value en çok Maximum - LargeChange + 1 olur (LargeChange = görünen pencere boyu).
    /// Tutamak boyu = iz uzunluğu × LargeChange / (Maximum - Minimum + 1); ancak ScrollBarMinThumb'dan kısa olmaz.
    /// </summary>
    [DefaultEvent("ValueChanged")]
    public class ThinScrollBar : Control, IThemeAware
    {
        private Orientation _orientation = Orientation.Vertical;
        private int _minimum;
        private int _maximum = 100;
        private int _largeChange = 10;
        private int _smallChange = 1;
        private int _value;
        private bool _hover;
        private bool _dragging;
        private int _dragGrab;        // sürüklemeye başlarken fare ile tutamak başı arası (iz ekseninde)

        /// <summary>Değer değişti (kodla ya da kullanıcıyla).</summary>
        public event EventHandler ValueChanged;

        /// <summary>Değeri KULLANICI değiştirdi (sürükleme, iz tıklaması, tekerlek). Kodla atama tetiklemez.</summary>
        public event EventHandler Scroll;

        public ThinScrollBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw | ControlStyles.StandardClick, true);
            TabStop = false;
            AccessibleRole = AccessibleRole.ScrollBar;
            Size = new Size(UiTheme.ScrollBarSize, 100);
        }

        protected override Size DefaultSize { get { return new Size(UiTheme.ScrollBarSize, 100); } }

        /// <summary>Yatay mı dikey mi. Değişince kalınlık ekseni ScrollBarSize olur (uzunluk korunur).</summary>
        [DefaultValue(Orientation.Vertical)]
        public Orientation Orientation
        {
            get { return _orientation; }
            set
            {
                if (_orientation == value) return;
                _orientation = value;
                Size = value == Orientation.Horizontal ? new Size(Math.Max(Width, Height), UiTheme.ScrollBarSize)
                                                        : new Size(UiTheme.ScrollBarSize, Math.Max(Width, Height));
                Invalidate();
            }
        }

        [DefaultValue(0)]
        public int Minimum { get { return _minimum; } set { _minimum = value; Reclamp(); } }

        [DefaultValue(100)]
        public int Maximum { get { return _maximum; } set { _maximum = value; Reclamp(); } }

        [DefaultValue(10)]
        public int LargeChange { get { return _largeChange; } set { _largeChange = Math.Max(1, value); Reclamp(); } }

        [DefaultValue(1)]
        public int SmallChange { get { return _smallChange; } set { _smallChange = Math.Max(1, value); } }

        /// <summary>Geçerli değer; [Minimum, MaxValue] aralığına çekilir.</summary>
        [DefaultValue(0)]
        public int Value
        {
            get { return _value; }
            set { SetValue(value, false); }
        }

        /// <summary>Value'nun alabileceği en büyük değer: Maximum - LargeChange + 1 (HScrollBar ile aynı kural).</summary>
        [Browsable(false)]
        public int MaxValue { get { return Math.Max(_minimum, _maximum - _largeChange + 1); } }

        public void ApplyTheme() { Invalidate(); }

        // ---------------------------------------------------------------- Değer

        private void Reclamp()
        {
            SetValue(_value, false);
            Invalidate();
        }

        private void SetValue(int v, bool byUser)
        {
            v = Math.Max(_minimum, Math.Min(MaxValue, v));
            if (v == _value) return;
            _value = v;
            Invalidate();
            var changed = ValueChanged;
            if (changed != null) changed(this, EventArgs.Empty);
            if (byUser)
            {
                var scroll = Scroll;
                if (scroll != null) scroll(this, EventArgs.Empty);
            }
        }

        // ---------------------------------------------------------------- Geometri (iz ekseni = uzun kenar)

        private bool Horizontal { get { return _orientation == Orientation.Horizontal; } }

        /// <summary>İzin uzunluğu: tutamağın gezebildiği alan (uçlarda ScrollBarEndPad boşluk).</summary>
        [Browsable(false)]
        public int TrackLength { get { return Math.Max(0, (Horizontal ? Width : Height) - 2 * UiTheme.ScrollBarEndPad); } }

        /// <summary>Kaydırılacak bir şey var mı (içerik pencereden büyük mü)?</summary>
        [Browsable(false)]
        public bool CanScroll { get { return MaxValue > _minimum; } }

        /// <summary>Tutamağın iz ekseninde uzunluğu (piksel).</summary>
        [Browsable(false)]
        public int ThumbLength
        {
            get
            {
                int track = TrackLength;
                if (!CanScroll) return track;
                double total = (double)_maximum - _minimum + 1;
                int len = (int)Math.Round(track * Math.Min(1.0, _largeChange / total));
                return Math.Max(Math.Min(UiTheme.ScrollBarMinThumb, track), Math.Min(track, len));
            }
        }

        /// <summary>Tutamağın iz ekseninde başlangıcı (kontrolün sol/üst kenarından, piksel).</summary>
        private int ThumbStart
        {
            get
            {
                int free = TrackLength - ThumbLength;
                if (!CanScroll || free <= 0) return UiTheme.ScrollBarEndPad;
                double t = (double)(_value - _minimum) / (MaxValue - _minimum);
                return UiTheme.ScrollBarEndPad + (int)Math.Round(t * free);
            }
        }

        /// <summary>Tutamak kalınlığı (px); 0 = UiTheme.ScrollBarThickness (G43-c: zaman çizgisinde kalın, tutulabilir çubuk).</summary>
        [DefaultValue(0)]
        public int ThumbThickness { get; set; }
        /// <summary>Fare üstündeyken/sürüklerken tutamak kalınlığı; 0 = ThumbThickness.</summary>
        [DefaultValue(0)]
        public int ThumbHoverThickness { get; set; }

        /// <summary>Tutamağın dikdörtgeni (kontrol koordinatlarında; kalınlık ekseninde ortalı, ScrollBarThickness kalın).</summary>
        [Browsable(false)]
        public Rectangle ThumbRectangle
        {
            get
            {
                int cross = Horizontal ? Height : Width;
                int baseThick = ThumbThickness > 0 ? ThumbThickness : UiTheme.ScrollBarThickness;
                int hoverThick = ThumbHoverThickness > 0 ? ThumbHoverThickness : baseThick;
                int thick = Math.Min((_hover || _dragging) ? hoverThick : baseThick, cross);
                int off = (cross - thick) / 2;
                return Horizontal ? new Rectangle(ThumbStart, off, ThumbLength, thick) : new Rectangle(off, ThumbStart, thick, ThumbLength);
            }
        }

        private int Along(Point p) { return Horizontal ? p.X : p.Y; }

        // ---------------------------------------------------------------- Etkileşim

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !CanScroll) return;
            Rectangle thumb = ThumbRectangle;
            int pos = Along(e.Location);
            int thumbStart = Horizontal ? thumb.Left : thumb.Top;
            if (pos >= thumbStart && pos < thumbStart + ThumbLength)
            {
                _dragging = true;
                _dragGrab = pos - thumbStart;
                Capture = true;
                Invalidate();
            }
            else
            {
                // izde tutamağın dışına tıklama: bir "sayfa" (LargeChange) kadar o yöne git
                SetValue(_value + (pos < thumbStart ? -_largeChange : _largeChange), true);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging)
            {
                int free = TrackLength - ThumbLength;
                if (free <= 0) return;
                int start = Along(e.Location) - _dragGrab - UiTheme.ScrollBarEndPad;
                double t = Math.Max(0.0, Math.Min(1.0, start / (double)free));
                SetValue(_minimum + (int)Math.Round(t * (MaxValue - _minimum)), true);
                return;
            }
            bool over = CanScroll && ThumbRectangle.Contains(e.Location);
            if (over != _hover) { _hover = over; Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragging) { _dragging = false; Capture = false; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover) { _hover = false; Invalidate(); }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!CanScroll) return;
            // bir tekerlek adımı (120) = ScrollBarWheelLines × SmallChange; yukarı/ileri döndürmek değeri azaltır
            SetValue(_value - e.Delta / 120 * UiTheme.ScrollBarWheelLines * _smallChange, true);
        }

        // ---------------------------------------------------------------- Çizim

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            RoundRect.Smooth(g);
            if (TrackLength <= 0) return;

            Color color = (_hover || _dragging) && CanScroll ? UiTheme.MutedText : UiTheme.Border;
            if (!Enabled) color = UiTheme.Blend(color, RoundRect.ParentBack(this), 0.5);
            Rectangle thumb = ThumbRectangle;
            RoundRect.Fill(g, thumb, Math.Min(thumb.Width, thumb.Height) / 2f, color);   // yarıçap = kalınlığın yarısı: tam yuvarlak uçlar
        }
    }
}
