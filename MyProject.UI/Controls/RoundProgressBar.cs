using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MyProject.UI.Theme;

namespace MyProject.UI.Controls
{
    /// <summary>
    /// Yuvarlak uçlu ilerleme çubuğu (ProgressBar'ın yerine): 8 px yüksekliğinde hap, iz Border, dolgu Accent, Value 0..100.
    /// Indeterminate iken (ne kadar süreceği bilinmiyor) iz üzerinde bir parça kayar; 30 fps zamanlayıcı yalnız çubuk
    /// görünürken çalışır (gizli çubuk işlemciyi boşuna uğraştırmaz).
    /// </summary>
    [DefaultProperty("Value")]
    public class RoundProgressBar : Control, IThemeAware
    {
        private double _value;
        private bool _indeterminate;
        private double _phase;                       // kayan parçanın konumu, iz uzunluğunun kesri (negatiften başlar: soldan girer)
        private readonly Timer _timer = new Timer();

        public RoundProgressBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw, true);
            TabStop = false;
            AccessibleRole = AccessibleRole.ProgressBar;
            _timer.Interval = UiTheme.ProgressIndeterminateMs;
            _timer.Tick += (s, e) => Step();
        }

        protected override Size DefaultSize { get { return new Size(UiTheme.SidePanelWidth, UiTheme.ProgressHeight); } }

        /// <summary>İlerleme yüzdesi, 0..100 (dışına çıkan değer uca kırpılır).</summary>
        [DefaultValue(0.0)]
        public double Value
        {
            get { return _value; }
            set
            {
                double v = double.IsNaN(value) ? 0 : Math.Max(0, Math.Min(100, value));
                if (v == _value) return;
                _value = v;
                Invalidate();
            }
        }

        /// <summary>Süre bilinmiyor: dolgu yerine iz üzerinde kayan bir parça çizilir.</summary>
        [DefaultValue(false)]
        public bool Indeterminate
        {
            get { return _indeterminate; }
            set
            {
                if (_indeterminate == value) return;
                _indeterminate = value;
                _phase = -UiTheme.ProgressIndeterminateWidth;
                UpdateTimer();
                Invalidate();
            }
        }

        /// <summary>Dolgunun piksel genişliği (Value'nun izdeki payı); belirsiz modda kayan parçanın genişliği. Test için de kullanılır.</summary>
        public int FillWidth
        {
            get
            {
                double share = _indeterminate ? UiTheme.ProgressIndeterminateWidth : _value / 100.0;
                return (int)Math.Round(Width * share);
            }
        }

        /// <summary>Zamanlayıcı şu an çalışıyor mu (yalnız belirsiz ve görünürken true olmalı). Test için.</summary>
        public bool IsAnimating { get { return _timer.Enabled; } }

        public void ApplyTheme() { Invalidate(); }

        // ---------------------------------------------------------------- Animasyon

        private void UpdateTimer()
        {
            bool run = _indeterminate && Visible && IsHandleCreated;
            if (run != _timer.Enabled) _timer.Enabled = run;
        }

        private void Step()
        {
            // Üst pencere gizlendiyse VisibleChanged her yolda gelmeyebilir: bir sonraki adımda kendimiz durup çizmeyiz
            if (!Visible || !IsHandleCreated) { _timer.Enabled = false; return; }
            _phase += UiTheme.ProgressIndeterminateStep;
            if (_phase > 1.0) _phase = -UiTheme.ProgressIndeterminateWidth;
            Invalidate();
        }

        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); UpdateTimer(); }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); UpdateTimer(); }
        protected override void OnHandleDestroyed(EventArgs e) { _timer.Enabled = false; base.OnHandleDestroyed(e); }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }

        // ---------------------------------------------------------------- Çizim

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            RoundRect.Smooth(g);

            int h = Math.Min(Height, UiTheme.ProgressHeight);
            var track = new RectangleF(0, (Height - h) / 2f, Width, h);
            RoundRect.Fill(g, track, h / 2f, UiTheme.Border);

            if (_indeterminate)
            {
                // Parça izin dışına taşarken kesilsin: çizimi iz şekline kırp
                float segW = (float)(Width * UiTheme.ProgressIndeterminateWidth);
                var seg = new RectangleF((float)(_phase * Width), track.Top, segW, h);
                using (var clip = RoundRect.Path(track, h / 2f))
                {
                    GraphicsState state = g.Save();
                    g.SetClip(clip, CombineMode.Intersect);
                    RoundRect.Fill(g, seg, h / 2f, UiTheme.Accent);
                    g.Restore(state);
                }
                return;
            }

            if (_value <= 0) return;
            float fillW = (float)(Width * _value / 100.0);
            RoundRect.Fill(g, new RectangleF(0, track.Top, Math.Max(fillW, 0f), h), h / 2f, UiTheme.Accent);
        }
    }
}
