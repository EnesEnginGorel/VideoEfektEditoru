using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using MyProject.UI.Theme;

namespace MyProject.UI.Controls
{
    /// <summary>
    /// Yumuşak kaydırıcı (TrackBar'ın yerine): 4 px yuvarlak iz, Minimum→Value arası Accent dolgu, 14 px daire tutamak (üstünde 16 px).
    /// Fare: sürükle, iz üzerine tıklayınca oraya atla, çift tık = DefaultValue. Klavye: ← → ↑ ↓ SmallStep, PageUp/PageDown LargeStep, Home/End uçlar.
    /// Tekerlek SmallStep (kaydırılan panelin içindeyse yalnız Ctrl+tekerlek; çıplak tekerlek paneli kaydırır). ValueChanged her değişimde, ValueCommitted fare bırakılınca / tuş / tekerlekte bir kez tetiklenir
    /// (sürüklerken yalnız önizleme, bırakınca kayıt).
    /// </summary>
    [DefaultEvent("ValueChanged")]
    public class ModernSlider : Control, IThemeAware
    {
        private double _min;
        private double _max = 100;
        private double _value;
        private double _smallStep = 1;
        private double _largeStep = 10;
        private double _default;
        private bool _hover;
        private bool _dragging;
        private int _grabOffset;

        public event EventHandler ValueChanged;
        public event EventHandler ValueCommitted;

        public ModernSlider()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.Slider;
        }

        protected override Size DefaultSize { get { return new Size(UiTheme.SidePanelWidth / 2, UiTheme.SliderHeight); } }

        [DefaultValue(0.0)]
        public double Minimum { get { return _min; } set { _min = value; if (_max < _min) _max = _min; Value = _value; Invalidate(); } }

        [DefaultValue(100.0)]
        public double Maximum { get { return _max; } set { _max = value; if (_min > _max) _min = _max; Value = _value; Invalidate(); } }

        /// <summary>Şimdiki değer; [Minimum, Maximum] aralığına kırpılır.</summary>
        [DefaultValue(0.0)]
        public double Value
        {
            get { return _value; }
            set
            {
                double v = Math.Max(_min, Math.Min(_max, value));
                if (double.IsNaN(v)) v = _min;
                if (v == _value) return;
                _value = v;
                Invalidate();
                var h = ValueChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        [DefaultValue(1.0)]
        public double SmallStep { get { return _smallStep; } set { _smallStep = Math.Max(1e-9, value); } }

        [DefaultValue(10.0)]
        public double LargeStep { get { return _largeStep; } set { _largeStep = Math.Max(1e-9, value); } }

        /// <summary>Çift tıklayınca dönülen değer.</summary>
        [DefaultValue(0.0)]
        public double DefaultValue { get { return _default; } set { _default = value; } }

        public void ApplyTheme() { Invalidate(); }

        /// <summary>Kullanıcı şu an tutamağı sürüklüyor mu? (Salt okunur; oynatma çubuğu sürüklerken değeri koddan atmaz.)</summary>
        [Browsable(false)]
        public bool IsDragging { get { return _dragging; } }

        // ---------------------------------------------------------------- Geometri

        // Tutamak kenara taşmasın ve odak halkası sığsın diye iz, kontrol yüksekliğinin yarısı kadar içeriden başlar
        private float TrackLeft { get { return Height / 2f; } }
        private float TrackRight { get { return Width - Height / 2f; } }

        private float ThumbX
        {
            get
            {
                double span = _max - _min;
                double t = span <= 0 ? 0 : (_value - _min) / span;
                return (float)(TrackLeft + t * (TrackRight - TrackLeft));
            }
        }

        private float ThumbDiameter { get { return _hover || _dragging ? UiTheme.SliderThumbHoverSize : UiTheme.SliderThumbSize; } }

        private double ValueAt(float x)
        {
            float width = TrackRight - TrackLeft;
            if (width <= 0) return _min;
            double t = (x - TrackLeft) / width;
            return _min + Math.Max(0, Math.Min(1, t)) * (_max - _min);
        }

        private bool OnThumb(Point p)
        {
            float r = UiTheme.SliderThumbHoverSize / 2f;
            float dx = p.X - ThumbX, dy = p.Y - Height / 2f;
            return dx * dx + dy * dy <= r * r;
        }

        // ---------------------------------------------------------------- Fare

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !Enabled) return;
            Focus();
            if (e.Clicks >= 2)   // çift tık: varsayılan değere dön (sürükleme başlamaz)
            {
                Value = _default;
                RaiseCommitted();
                return;
            }
            if (OnThumb(e.Location)) _grabOffset = (int)Math.Round(e.X - ThumbX);
            else { _grabOffset = 0; Value = ValueAt(e.X); }   // iz üzerine tıklama: oraya atla
            _dragging = true;
            Capture = true;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging) Value = ValueAt(e.X - _grabOffset);
            bool over = OnThumb(e.Location);
            if (over != _hover) { _hover = over; Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!_dragging) return;
            _dragging = false;
            Capture = false;
            Invalidate();
            RaiseCommitted();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover) { _hover = false; Invalidate(); }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!Enabled || e.Delta == 0) return;
            // Kaydırılan bir panelin içindeyken çıplak tekerlek PANELİ kaydırır (değer yanlışlıkla bozulmasın); değer adımı için Ctrl+tekerlek.
            // Kaydırılmayan yerde (taşıma çubuğu) eski davranış: tekerlek değeri değiştirir.
            if ((ModifierKeys & Keys.Control) == 0 && InScrollablePanel()) return;
            var he = e as HandledMouseEventArgs;
            if (he != null) he.Handled = true;
            Value = _value + (e.Delta > 0 ? _smallStep : -_smallStep);
            RaiseCommitted();
        }

        private bool InScrollablePanel()
        {
            for (Control p = Parent; p != null; p = p.Parent)
            {
                var sc = p as ScrollableControl;
                if (sc != null && sc.AutoScroll) return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- Klavye

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down:
                case Keys.PageUp: case Keys.PageDown: case Keys.Home: case Keys.End:
                    return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (!Enabled) return;
            double target;
            switch (e.KeyCode)
            {
                case Keys.Left: case Keys.Down: target = _value - _smallStep; break;
                case Keys.Right: case Keys.Up: target = _value + _smallStep; break;
                case Keys.PageUp: target = _value + _largeStep; break;
                case Keys.PageDown: target = _value - _largeStep; break;
                case Keys.Home: target = _min; break;
                case Keys.End: target = _max; break;
                default: return;
            }
            e.Handled = true;
            Value = target;
            RaiseCommitted();
        }

        private void RaiseCommitted()
        {
            var h = ValueCommitted;
            if (h != null) h(this, EventArgs.Empty);
        }

        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        // ---------------------------------------------------------------- Çizim

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            RoundRect.Smooth(g);

            float cy = Height / 2f;
            float trackH = UiTheme.SliderTrackHeight;
            float x = ThumbX;
            Color track = Enabled ? UiTheme.Border : UiTheme.WithOpacity(UiTheme.Border, UiTheme.DisabledOpacity);
            Color fill = Enabled ? UiTheme.Accent : UiTheme.WithOpacity(UiTheme.Accent, UiTheme.DisabledOpacity);
            Color thumb = Enabled ? UiTheme.Accent : UiTheme.WithOpacity(UiTheme.Accent, UiTheme.DisabledOpacity);

            var trackRect = new RectangleF(TrackLeft, cy - trackH / 2f, TrackRight - TrackLeft, trackH);
            RoundRect.Fill(g, trackRect, trackH / 2f, track);
            if (x > TrackLeft)
                RoundRect.Fill(g, new RectangleF(TrackLeft, trackRect.Top, x - TrackLeft, trackH), trackH / 2f, fill);

            float d = ThumbDiameter;
            var thumbRect = new RectangleF(x - d / 2f, cy - d / 2f, d, d);
            using (var brush = new SolidBrush(thumb)) g.FillEllipse(brush, thumbRect);

            if (Focused && Enabled && ShowFocusCues)
            {
                float grow = UiTheme.FocusRingGap + UiTheme.FocusRingWidth / 2f;
                var ring = RectangleF.Inflate(thumbRect, grow, grow);
                using (var pen = new Pen(UiTheme.Accent, UiTheme.FocusRingWidth)) g.DrawEllipse(pen, ring);
            }
        }
    }
}
