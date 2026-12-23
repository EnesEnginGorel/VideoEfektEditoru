using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MyProject.UI.Theme;

namespace MyProject.UI.Controls
{
    /// <summary>
    /// Eğri seçici düğme: solda eğrinin minik resmi, yanında adı ("outQuad", özel eğride "Özel Bezier"), sağda ▾.
    /// Tıklayınca (ya da Boşluk/Enter) Click tetiklenir; galeriyi açmak kapsayıcının işidir. Zarf satırının yanında durur.
    /// </summary>
    public class CurveButton : Control, IThemeAware
    {
        private string _curve = "linear";
        private bool _hover;
        private bool _pressed;
        private readonly ToolTip _tip = new ToolTip();

        public CurveButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            SetStyle(ControlStyles.StandardClick, false);
            TabStop = true;
            Cursor = Cursors.Hand;
            Size = new Size(UiTheme.CurveButtonWidth, UiTheme.ControlHeight);
            AccessibleRole = AccessibleRole.PushButton;
            UpdateTexts();
        }

        protected override Size DefaultSize { get { return new Size(UiTheme.CurveButtonWidth, UiTheme.ControlHeight); } }

        /// <summary>Gösterilen eğri (Easing adı ya da cubic-bezier(...)).</summary>
        [DefaultValue("linear")]
        public string Curve
        {
            get { return _curve; }
            set { _curve = value ?? "linear"; UpdateTexts(); Invalidate(); }
        }

        /// <summary>Düğmede görünen ad: özel Bezier uzun metin yerine "Özel Bezier".</summary>
        [Browsable(false)]
        public string DisplayName
        {
            get { return _curve.StartsWith("cubic-bezier", StringComparison.Ordinal) ? UiText.T("curve.customBezier") : _curve; }
        }

        /// <summary>Kimin eğrisi (ör. "Yükseliş eğrisi"): erişilebilirlik adı ve ipucu başı.</summary>
        [DefaultValue("")]
        public string Caption { get; set; } = string.Empty;

        private void UpdateTexts()
        {
            string tip = (string.IsNullOrEmpty(Caption) ? UiText.T("params.curve") : Caption) + ": " + _curve + " — " + EngineText.Of(MyProject.Effects.Easing.DescribeText(_curve)) + " " + UiText.T("curve.clickForGallery");
            _tip.SetToolTip(this, tip);
            AccessibleName = (string.IsNullOrEmpty(Caption) ? UiText.T("params.curve") : Caption) + " " + DisplayName;
        }

        public void ApplyTheme() { Invalidate(); }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (Enabled && e.Button == MouseButtons.Left) { _pressed = true; Focus(); Invalidate(); }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            bool click = _pressed && e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location);
            _pressed = false;
            Invalidate();
            base.OnMouseUp(e);
            if (click) OnClick(EventArgs.Empty);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return keyData == Keys.Enter || keyData == Keys.Space || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (Enabled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)) { e.Handled = true; OnClick(EventArgs.Empty); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            RoundRect.Smooth(g);

            int inset = Focused && Enabled ? UiTheme.FocusRingWidth + UiTheme.FocusRingGap : 0;
            var body = new RectangleF(inset, inset, Width - 2 * inset, Height - 2 * inset);
            Color fill = _pressed ? UiTheme.Darken(UiTheme.InputBackground, UiTheme.PressedDarken) : _hover ? UiTheme.SurfaceHover : UiTheme.InputBackground;
            Color line = _hover || Focused ? UiTheme.Accent : UiTheme.Border;
            Color ink = Enabled ? UiTheme.Text : UiTheme.WithOpacity(UiTheme.Text, UiTheme.DisabledOpacity);
            RoundRect.Fill(g, body, UiTheme.RadiusSmall, fill);
            RoundRect.Stroke(g, body, UiTheme.RadiusSmall, line, UiTheme.InputBorderWidth);
            if (Focused && Enabled) RoundRect.FocusRing(g, body, UiTheme.RadiusSmall);

            // eğri resmi
            var icon = new RectangleF(body.Left + UiTheme.Space2, body.Top + (body.Height - UiTheme.CurveIconHeight) / 2f, UiTheme.CurveIconWidth, UiTheme.CurveIconHeight);
            CurveDrawing.Draw(g, _curve, icon, Enabled ? UiTheme.Accent : UiTheme.WithOpacity(UiTheme.Accent, UiTheme.DisabledOpacity), UiTheme.InputFocusBorderWidth, false);

            // ▾
            float cx = body.Right - UiTheme.Space2 - UiTheme.CollapseArrowSize / 2f, cy = body.Top + body.Height / 2f, h = UiTheme.CollapseArrowSize / 4f;
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(UiTheme.MutedText, UiTheme.InputFocusBorderWidth) { LineJoin = LineJoin.Round })
                g.DrawLines(pen, new[] { new PointF(cx - h * 1.5f, cy - h * 0.5f), new PointF(cx, cy + h), new PointF(cx + h * 1.5f, cy - h * 0.5f) });
            g.SmoothingMode = old;

            float textLeft = icon.Right + UiTheme.Space2;
            var textRect = new Rectangle((int)textLeft, (int)body.Top, Math.Max(0, (int)(cx - h * 2 - textLeft)), (int)body.Height);
            TextRenderer.DrawText(g, DisplayName, UiTheme.CaptionFont, textRect, ink,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _tip.Dispose();
            base.Dispose(disposing);
        }
    }
}
