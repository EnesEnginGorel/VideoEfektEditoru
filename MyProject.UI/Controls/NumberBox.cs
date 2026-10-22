using System;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using MyProject.UI.Theme;

namespace MyProject.UI.Controls
{
    /// <summary>
    /// Sayı kutusu (NumericUpDown'ın yerine): yuvarlak çerçeve içinde kenarlıksız metin kutusu + sağda birim yazısı ("px") + küçük ▲▼.
    /// "12,5" ve "12.5" ikisi de kabul edilir (Türkçe ve Invariant). Geçersiz girişte eski değere dönülür ve kenar 1 sn Danger renginde yanar.
    /// Değer [Minimum, Maximum] aralığına kırpılır ve DecimalPlaces basamağa yuvarlanır. ↑↓ tuşları Increment kadar değiştirir.
    /// </summary>
    [DefaultEvent("ValueChanged")]
    public class NumberBox : UserControl, IThemeAware
    {
        private readonly TextBox _text = new TextBox();
        private readonly Timer _repeat = new Timer();
        private readonly Timer _errorTimer = new Timer();
        private decimal _value;
        private decimal _min;
        private decimal _max = 100;
        private decimal _increment = 1;
        private int _places;
        private string _unit = string.Empty;
        private bool _error;
        private int _spinDirection;      // +1 ▲ basılı, -1 ▼ basılı, 0 yok
        private bool _repeating;
        private bool _syncing;

        public event EventHandler ValueChanged;

        public NumberBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw, true);
            _text.BorderStyle = BorderStyle.None;
            _text.TextAlign = HorizontalAlignment.Left;
            _text.GotFocus += (s, e) => { _text.SelectAll(); Invalidate(); };
            _text.LostFocus += (s, e) => { CommitText(); Invalidate(); };
            _text.KeyDown += OnTextKeyDown;
            Controls.Add(_text);
            AccessibleRole = AccessibleRole.SpinButton;

            _repeat.Tick += (s, e) =>
            {
                if (!_repeating) { _repeating = true; _repeat.Interval = UiTheme.SpinnerRepeatIntervalMs; }
                Step(_spinDirection);
            };
            _errorTimer.Interval = UiTheme.ErrorFlashMs;
            _errorTimer.Tick += (s, e) => { _errorTimer.Stop(); _error = false; Invalidate(); };

            ApplyTheme();
            Height = UiTheme.ControlHeight;
            ShowValue();
        }

        protected override Size DefaultSize { get { return new Size(UiTheme.ButtonWidth + UiTheme.Space5, UiTheme.ControlHeight); } }

        // ---------------------------------------------------------------- Özellikler

        [DefaultValue(typeof(decimal), "0")]
        public decimal Minimum { get { return _min; } set { _min = value; if (_max < _min) _max = _min; Value = _value; ShowValue(); } }

        [DefaultValue(typeof(decimal), "100")]
        public decimal Maximum { get { return _max; } set { _max = value; if (_min > _max) _min = _max; Value = _value; ShowValue(); } }

        [DefaultValue(0)]
        public int DecimalPlaces
        {
            get { return _places; }
            set { _places = Math.Max(0, Math.Min(10, value)); Value = _value; ShowValue(); }
        }

        [DefaultValue(typeof(decimal), "1")]
        public decimal Increment { get { return _increment; } set { _increment = value <= 0 ? 1 : value; } }

        /// <summary>Sağdaki birim yazısı (ör. "px"); MutedText ile çizilir.</summary>
        [DefaultValue("")]
        public string Unit { get { return _unit; } set { _unit = value ?? string.Empty; LayoutParts(); Invalidate(); } }

        /// <summary>Şimdiki değer; aralığa kırpılır, DecimalPlaces basamağa yuvarlanır.</summary>
        [DefaultValue(typeof(decimal), "0")]
        public decimal Value
        {
            get { return _value; }
            set
            {
                decimal v = Math.Round(Math.Max(_min, Math.Min(_max, value)), _places, MidpointRounding.AwayFromZero);
                bool changed = v != _value;
                _value = v;
                ShowValue();
                if (changed)
                {
                    var h = ValueChanged;
                    if (h != null) h(this, EventArgs.Empty);
                }
            }
        }

        /// <summary>Kutuda yazan ham metin (test ve kodla giriş için); CommitText ile işlenir.</summary>
        [Browsable(false)]
        public string EditText { get { return _text.Text; } set { _text.Text = value ?? string.Empty; } }

        /// <summary>Son girişte hata oldu ve kenar hâlâ Danger renginde mi?</summary>
        [Browsable(false)]
        public bool HasError { get { return _error; } }

        /// <summary>İç metin kutusu (odak testi için).</summary>
        [Browsable(false)]
        public TextBox InnerTextBox { get { return _text; } }

        public void ApplyTheme()
        {
            _text.BackColor = UiTheme.InputBackground;
            _text.ForeColor = UiTheme.Text;
            _text.Font = UiTheme.BodyFont;
            Invalidate();
        }

        // ---------------------------------------------------------------- Giriş işleme

        /// <summary>Kutudaki metni değere çevirir: geçerliyse uygular, değilse eski değere döner ve hata kenarını yakar.</summary>
        public void CommitText()
        {
            if (_syncing) return;
            decimal parsed;
            if (TryParse(_text.Text, out parsed)) Value = parsed;
            else FlashError();
            ShowValue();
        }

        /// <summary>"12,5" ve "12.5" → 12.5. İkisinden biri ondalık ayraç sayılır; binlik ayraç desteklenmez.</summary>
        public static bool TryParse(string text, out decimal value)
        {
            value = 0;
            if (string.IsNullOrWhiteSpace(text)) return false;
            string s = text.Trim().Replace(',', '.');
            int firstDot = s.IndexOf('.');
            if (firstDot >= 0 && s.IndexOf('.', firstDot + 1) >= 0) return false;   // "1.2.3" geçersiz
            return decimal.TryParse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);
        }

        private void Step(int direction)
        {
            CommitText();
            Value = _value + direction * _increment;
        }

        private void FlashError()
        {
            _error = true;
            _errorTimer.Stop();
            _errorTimer.Start();
            Invalidate();
        }

        private void ShowValue()
        {
            _syncing = true;
            try { _text.Text = _value.ToString("F" + _places, CultureInfo.CurrentCulture); }
            finally { _syncing = false; }
        }

        private void OnTextKeyDown(object sender, KeyEventArgs e)
        {
            switch (e.KeyCode)
            {
                case Keys.Up: Step(+1); e.Handled = true; e.SuppressKeyPress = true; break;
                case Keys.Down: Step(-1); e.Handled = true; e.SuppressKeyPress = true; break;
                case Keys.Enter: CommitText(); _text.SelectAll(); e.Handled = true; e.SuppressKeyPress = true; break;
            }
        }

        // ---------------------------------------------------------------- Yerleşim ve fare

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutParts();
        }

        private int UnitWidth
        {
            get
            {
                return _unit.Length == 0 ? 0 : TextRenderer.MeasureText(_unit, UiTheme.BodyFont, new Size(int.MaxValue, Height), UnitFlags).Width;
            }
        }

        private const TextFormatFlags UnitFlags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;

        private Rectangle SpinnerRect { get { return new Rectangle(Width - UiTheme.SpinnerWidth - UiTheme.Space1, UiTheme.FocusRingWidth, UiTheme.SpinnerWidth, Height - 2 * UiTheme.FocusRingWidth); } }

        private void LayoutParts()
        {
            int unit = UnitWidth;
            int left = UiTheme.Space2;
            int right = SpinnerRect.Left - (unit > 0 ? unit + UiTheme.Space1 : 0) - UiTheme.Space1;
            _text.Width = Math.Max(10, right - left);
            _text.Location = new Point(left, (Height - _text.Height) / 2);
        }

        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); LayoutParts(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !Enabled) return;
            Rectangle sp = SpinnerRect;
            if (sp.Contains(e.Location))
            {
                _spinDirection = e.Y < sp.Top + sp.Height / 2 ? +1 : -1;
                Step(_spinDirection);
                _repeating = false;
                _repeat.Interval = UiTheme.SpinnerRepeatDelayMs;
                _repeat.Start();
                Capture = true;
            }
            else _text.Focus();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            StopRepeat();
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture) StopRepeat();
        }

        private void StopRepeat()
        {
            _repeat.Stop();
            _spinDirection = 0;
            _repeating = false;
            Capture = false;
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            _text.Enabled = Enabled;
            Invalidate();
        }

        // ---------------------------------------------------------------- Çizim

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            RoundRect.Smooth(g);

            bool focused = _text.Focused;
            var box = new RectangleF(0, 0, Width, Height);
            Color back = Enabled ? UiTheme.InputBackground : UiTheme.Blend(UiTheme.InputBackground, RoundRect.ParentBack(this), 0.5);
            RoundRect.Fill(g, box, UiTheme.RadiusSmall, back);
            Color edge = _error ? UiTheme.Danger : focused ? UiTheme.Accent : UiTheme.Border;
            float edgeW = _error || focused ? UiTheme.InputFocusBorderWidth : UiTheme.InputBorderWidth;
            RoundRect.Stroke(g, box, UiTheme.RadiusSmall, edge, edgeW);

            int unit = UnitWidth;
            Rectangle sp = SpinnerRect;
            if (unit > 0)
            {
                var unitRect = new Rectangle(sp.Left - unit - UiTheme.Space1, 0, unit, Height);
                TextRenderer.DrawText(g, _unit, UiTheme.BodyFont, unitRect, UiTheme.MutedText, UnitFlags | TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            }
            DrawTriangle(g, new Rectangle(sp.Left, sp.Top, sp.Width, sp.Height / 2), true);
            DrawTriangle(g, new Rectangle(sp.Left, sp.Top + sp.Height / 2, sp.Width, sp.Height / 2), false);
        }

        private void DrawTriangle(Graphics g, Rectangle cell, bool up)
        {
            float cx = cell.Left + cell.Width / 2f, cy = cell.Top + cell.Height / 2f, w = 3.5f, h = 2.5f;
            PointF[] pts = up
                ? new[] { new PointF(cx - w, cy + h / 2f), new PointF(cx + w, cy + h / 2f), new PointF(cx, cy - h) }
                : new[] { new PointF(cx - w, cy - h / 2f), new PointF(cx + w, cy - h / 2f), new PointF(cx, cy + h) };
            Color c = _spinDirection == (up ? 1 : -1) ? UiTheme.Accent : UiTheme.MutedText;
            using (var brush = new SolidBrush(Enabled ? c : UiTheme.WithOpacity(c, UiTheme.DisabledOpacity))) g.FillPolygon(brush, pts);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _repeat.Dispose(); _errorTimer.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
