using System;
using System.Drawing;
using System.Windows.Forms;
using MyProject.UI.Controls;
using MyProject.UI.Theme;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// Yuvarlak çerçeveli arama kutusu: içinde çerçevesiz TextBox, boşken solda "Ara…" yer tutucu metni.
    /// Yer tutucu TextBox'ın üstünde duran bir Label'dır (yazınca gizlenir, tıklanınca kutuya odaklanır): DrawToBitmap'te de görünür.
    /// Kendi çizen kontrol (IThemeAware): içindeki kutuyu kendisi boyar.
    /// </summary>
    public sealed class LibrarySearchBox : Control, IThemeAware
    {
        private readonly TextBox _box = new TextBox { BorderStyle = BorderStyle.None };
        private readonly Label _placeholder = new Label { Text = "Ara…", AutoSize = false, Cursor = Cursors.IBeam };

        public LibrarySearchBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Font = UiTheme.BodyFont;
            _box.Font = UiTheme.BodyFont;
            _placeholder.Font = UiTheme.BodyFont;
            _placeholder.TextAlign = ContentAlignment.MiddleLeft;
            _box.AccessibleName = "Ara";
            Controls.Add(_box);
            Controls.Add(_placeholder);   // sonra eklenen üstte durur
            _box.TextChanged += (s, e) => { _placeholder.Visible = _box.TextLength == 0; var h = TextChangedByUser; if (h != null) h(this, EventArgs.Empty); };
            _box.GotFocus += (s, e) => Invalidate();
            _box.LostFocus += (s, e) => Invalidate();
            _placeholder.Click += (s, e) => _box.Focus();
            ApplyTheme();
        }

        /// <summary>Metin değişti (yazarak ya da koddan).</summary>
        public event EventHandler TextChangedByUser;

        protected override Size DefaultSize { get { return new Size(UiTheme.SidePanelWidth, UiTheme.ControlHeight); } }

        public override string Text
        {
            get { return _box.Text; }
            set { _box.Text = value ?? string.Empty; }
        }

        public void ApplyTheme()
        {
            _box.BackColor = UiTheme.InputBackground;
            _box.ForeColor = UiTheme.Text;
            _placeholder.BackColor = UiTheme.InputBackground;
            _placeholder.ForeColor = UiTheme.MutedText;
            Invalidate();
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            int inset = UiTheme.Space3;
            int lineH = _box.PreferredHeight;
            int top = Math.Max(0, (Height - lineH) / 2);
            _box.SetBounds(inset, top, Math.Max(10, Width - 2 * inset), lineH);
            _placeholder.SetBounds(inset, top, _box.Width, lineH);
        }

        protected override void OnParentBackColorChanged(EventArgs e) { Invalidate(); base.OnParentBackColorChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            RoundRect.Smooth(g);
            var body = new RectangleF(0, 0, Width, Height);
            RoundRect.Fill(g, body, UiTheme.Radius, UiTheme.InputBackground);
            bool focus = _box.Focused;
            RoundRect.Stroke(g, body, UiTheme.Radius, focus ? UiTheme.Accent : UiTheme.Border,
                focus ? UiTheme.InputFocusBorderWidth : UiTheme.InputBorderWidth);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            _box.Focus();
        }
    }
}
