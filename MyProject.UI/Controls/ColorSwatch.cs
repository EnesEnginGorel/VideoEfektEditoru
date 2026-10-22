using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using MyProject.UI.Theme;

namespace MyProject.UI.Controls
{
    /// <summary>
    /// Renk seçici düğme: yuvarlak renk karesi + onaltılık metin ("#RRGGBB", MonoFont). Tıklayınca ColorDialog açılır.
    /// Color atanınca ColorChanged tetiklenir.
    /// </summary>
    [DefaultEvent("ColorChanged")]
    public class ColorSwatch : Control, IThemeAware
    {
        private Color _color = Color.White;
        private bool _hover;

        public event EventHandler ColorChanged;

        public ColorSwatch()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
            TabStop = true;
            Cursor = Cursors.Hand;
        }

        protected override Size DefaultSize { get { return new Size(UiTheme.ButtonWidth, UiTheme.ControlHeight); } }

        /// <summary>Seçili renk (alfa yok sayılır; hep opak).</summary>
        public Color Color
        {
            get { return _color; }
            set
            {
                Color v = UiTheme.Opaque(value);
                if (v.ToArgb() == _color.ToArgb()) return;
                _color = v;
                Invalidate();
                var h = ColorChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        /// <summary>"#RRGGBB" biçimli metin.</summary>
        public string Hex { get { return "#" + _color.R.ToString("X2") + _color.G.ToString("X2") + _color.B.ToString("X2"); } }

        public void ApplyTheme() { Invalidate(); }

        /// <summary>Renk penceresini açar; kullanıcı Tamam derse rengi değiştirir.</summary>
        public void PickColor()
        {
            using (var dlg = new ColorDialog { Color = _color, FullOpen = true })
                if (dlg.ShowDialog(FindForm()) == DialogResult.OK) Color = dlg.Color;
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (Enabled) PickColor();
        }

        protected override bool IsInputKey(Keys keyData) { return keyData == Keys.Enter || base.IsInputKey(keyData); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (Enabled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)) { PickColor(); e.Handled = true; }
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            RoundRect.Smooth(g);

            int inset = UiTheme.FocusRingWidth + UiTheme.FocusRingGap;
            var body = new RectangleF(inset, inset, Width - 2 * inset, Height - 2 * inset);
            RoundRect.Fill(g, body, UiTheme.RadiusSmall, _hover && Enabled ? UiTheme.SurfaceHover : UiTheme.InputBackground);
            RoundRect.Stroke(g, body, UiTheme.RadiusSmall, UiTheme.Border, UiTheme.InputBorderWidth);

            // Renk karesi: gövdenin solunda, kenardan Space1 içeride
            float chipSize = body.Height - 2 * UiTheme.Space1;
            var chip = new RectangleF(body.Left + UiTheme.Space1, body.Top + UiTheme.Space1, chipSize, chipSize);
            Color shown = Enabled ? _color : UiTheme.WithOpacity(_color, UiTheme.DisabledOpacity);
            RoundRect.Fill(g, chip, UiTheme.RadiusSmall - 2, shown);
            RoundRect.Stroke(g, chip, UiTheme.RadiusSmall - 2, UiTheme.Border, UiTheme.InputBorderWidth);   // açık renkler zeminde kaybolmasın

            var textRect = new Rectangle((int)chip.Right + UiTheme.Space2, (int)body.Top, Math.Max(0, (int)(body.Right - chip.Right) - UiTheme.Space2 - UiTheme.Space1), (int)body.Height);
            Color tc = Enabled ? UiTheme.Text : UiTheme.WithOpacity(UiTheme.Text, UiTheme.DisabledOpacity);
            TextRenderer.DrawText(g, Hex, UiTheme.MonoFont, textRect, tc,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

            if (Focused && Enabled && ShowFocusCues) RoundRect.FocusRing(g, body, UiTheme.RadiusSmall);
        }
    }
}
