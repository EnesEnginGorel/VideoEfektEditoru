using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using MyProject.UI.Controls;
using MyProject.UI.Theme;

namespace MyProject.UI.Presets
{
    /// <summary>
    /// Yuvarlak çerçeveli metin kutusu (NumberBox'ın çerçevesinin metin karşılığı): yuvarlak giriş zemini + kenarlıksız TextBox.
    /// Odaktayken kenar Accent olur. Çok satırlı kullanım için Multiline = true ve yüksekliği ayarla.
    /// </summary>
    [DefaultEvent("TextChanged")]
    public class RoundTextBox : UserControl, IThemeAware
    {
        private readonly TextBox _text = new TextBox();

        public RoundTextBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw, true);
            _text.BorderStyle = BorderStyle.None;
            _text.GotFocus += (s, e) => Invalidate();
            _text.LostFocus += (s, e) => Invalidate();
            _text.TextChanged += (s, e) => OnTextChanged(EventArgs.Empty);
            Controls.Add(_text);
            ApplyTheme();
            Height = UiTheme.ControlHeight;
            LayoutParts();
        }

        protected override Size DefaultSize { get { return new Size(UiTheme.LabelWidth * 2, UiTheme.ControlHeight); } }

        [Browsable(true), EditorBrowsable(EditorBrowsableState.Always), DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
        public override string Text
        {
            get { return _text.Text; }
            set { _text.Text = value ?? string.Empty; }
        }

        [DefaultValue(32767)]
        public int MaxLength { get { return _text.MaxLength; } set { _text.MaxLength = value; } }

        [DefaultValue(false)]
        public bool Multiline
        {
            get { return _text.Multiline; }
            set { _text.Multiline = value; _text.WordWrap = value; LayoutParts(); }
        }

        [DefaultValue(false)]
        public bool ReadOnly { get { return _text.ReadOnly; } set { _text.ReadOnly = value; } }

        /// <summary>İç metin kutusu (olay bağlama, odak testi).</summary>
        [Browsable(false)]
        public TextBox InnerTextBox { get { return _text; } }

        public void SelectAll() { _text.SelectAll(); }

        public void ApplyTheme()
        {
            _text.BackColor = UiTheme.InputBackground;
            _text.ForeColor = UiTheme.Text;
            _text.Font = UiTheme.BodyFont;
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutParts();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            _text.Enabled = Enabled;
            Invalidate();
        }

        private void LayoutParts()
        {
            int side = UiTheme.Space2;
            if (_text.Multiline)
            {
                _text.SetBounds(side, UiTheme.Space1 + 2, Math.Max(10, Width - 2 * side), Math.Max(10, Height - 2 * (UiTheme.Space1 + 2)));
            }
            else
            {
                _text.Width = Math.Max(10, Width - 2 * side);
                _text.Location = new Point(side, (Height - _text.Height) / 2);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            _text.Focus();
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
