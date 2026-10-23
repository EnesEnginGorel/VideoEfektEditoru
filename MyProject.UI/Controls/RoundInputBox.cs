using System;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MyProject.UI.Theme;

namespace MyProject.UI.Controls
{
    /// <summary>
    /// Yuvarlak çerçeveli tek satırlık metin kutusu (arama, dosya yolu): çerçeve bu kontrolün, içinde kenarlıksız TextBox durur.
    /// Odakta çerçeve Accent olur. NumberBox ile aynı görünüm; boşken soluk "ipucu" yazısı (PlaceholderText) gösterilir.
    /// </summary>
    [DefaultEvent("TextChanged")]
    public class RoundInputBox : UserControl, IThemeAware
    {
        private const int EmSetCueBanner = 0x1501;   // EM_SETCUEBANNER: boş kutuda soluk ipucu yazısı

        private readonly TextBox _text = new TextBox();
        private string _placeholder = string.Empty;

        public RoundInputBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw, true);
            _text.BorderStyle = BorderStyle.None;
            _text.GotFocus += (s, e) => Invalidate();
            _text.LostFocus += (s, e) => Invalidate();
            _text.TextChanged += (s, e) => OnTextChanged(EventArgs.Empty);
            _text.HandleCreated += (s, e) => ApplyPlaceholder();
            Controls.Add(_text);
            AccessibleRole = AccessibleRole.Text;
            ApplyTheme();
            Height = UiTheme.ControlHeight;
            LayoutParts();
        }

        protected override Size DefaultSize { get { return new Size(UiTheme.SidePanelWidth, UiTheme.ControlHeight); } }

        public override string Text
        {
            get { return _text.Text; }
            set { _text.Text = value ?? string.Empty; }
        }

        /// <summary>Boşken gösterilen soluk ipucu ("Ara…").</summary>
        [DefaultValue("")]
        public string PlaceholderText
        {
            get { return _placeholder; }
            set { _placeholder = value ?? string.Empty; ApplyPlaceholder(); }
        }

        [DefaultValue(false)]
        public bool ReadOnly
        {
            get { return _text.ReadOnly; }
            set { _text.ReadOnly = value; }
        }

        /// <summary>İç metin kutusu (odak ve test için).</summary>
        [Browsable(false)]
        public TextBox InnerTextBox { get { return _text; } }

        public void ApplyTheme()
        {
            _text.BackColor = UiTheme.InputBackground;
            _text.ForeColor = UiTheme.Text;
            _text.Font = UiTheme.BodyFont;
            Invalidate();
        }

        public new bool Focus() { return _text.Focus(); }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        private void ApplyPlaceholder()
        {
            if (_text.IsHandleCreated) SendMessage(_text.Handle, EmSetCueBanner, IntPtr.Zero, _placeholder);
        }

        // ---------------------------------------------------------------- Yerleşim ve çizim

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutParts();
        }

        private void LayoutParts()
        {
            int pad = UiTheme.Space2;
            _text.Width = Math.Max(10, Width - 2 * pad);
            _text.Location = new Point(pad, (Height - _text.Height) / 2);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            _text.Focus();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            _text.Enabled = Enabled;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            RoundRect.Smooth(g);

            var box = new RectangleF(0, 0, Width, Height);
            Color back = Enabled ? UiTheme.InputBackground : UiTheme.Blend(UiTheme.InputBackground, RoundRect.ParentBack(this), 0.5);
            RoundRect.Fill(g, box, UiTheme.RadiusSmall, back);
            bool focused = _text.Focused;
            RoundRect.Stroke(g, box, UiTheme.RadiusSmall, focused ? UiTheme.Accent : UiTheme.Border,
                focused ? UiTheme.InputFocusBorderWidth : UiTheme.InputBorderWidth);
        }
    }
}
