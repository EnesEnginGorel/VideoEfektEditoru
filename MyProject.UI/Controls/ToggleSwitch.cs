using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using MyProject.UI.Theme;

namespace MyProject.UI.Controls
{
    /// <summary>
    /// Açma/kapama anahtarı (CheckBox'ın yerine): 36x20 hap + kayan daire; Checked = Accent. Text varsa anahtarın sağında yazılır.
    /// Tıklayınca ya da Boşluk tuşuyla değişir; kayma kısa bir animasyonla olur.
    /// </summary>
    public class ToggleSwitch : CheckBox, IThemeAware
    {
        private readonly Timer _anim = new Timer();
        private float _pos;           // 0 = kapalı (sol), 1 = açık (sağ)
        private bool _hover;

        public ToggleSwitch()
        {
            // StandardClick AÇILMAZ: CheckBox UserPaint iken Click'i kendi OnMouseUp'ında tetikler; ikisi birden açıkken gerçek fare
            // tıkı iki Click (iki kez değiş = değişmemiş) üretirdi (G35, RoundButton'daki çift tık hatasıyla aynı).
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            SetStyle(ControlStyles.StandardClick, false);
            Appearance = Appearance.Normal;
            TabStop = true;
            Font = UiTheme.BodyFont;
            Cursor = Cursors.Hand;
            _anim.Interval = 15;
            _anim.Tick += (s, e) => StepAnimation();
        }

        protected override Size DefaultSize { get { return new Size(UiTheme.ToggleWidth + 2 * (UiTheme.FocusRingWidth + UiTheme.FocusRingGap), UiTheme.ToggleHeight + 2 * (UiTheme.FocusRingWidth + UiTheme.FocusRingGap)); } }

        public void ApplyTheme() { Invalidate(); }

        private float Target { get { return Checked ? 1f : 0f; } }

        protected override void OnCheckedChanged(EventArgs e)
        {
            // Pencere görünürse kay, değilse (kod ile ilk atama) doğrudan yerine koy
            if (IsHandleCreated && Visible) _anim.Start();
            else _pos = Target;
            Invalidate();
            base.OnCheckedChanged(e);
        }

        protected override void OnCreateControl()
        {
            base.OnCreateControl();
            _pos = Target;
        }

        private void StepAnimation()
        {
            float goal = Target;
            float step = 0.2f;
            if (Math.Abs(goal - _pos) <= step) { _pos = goal; _anim.Stop(); }
            else _pos += _pos < goal ? step : -step;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnClick(EventArgs e) { if (Enabled) base.OnClick(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            RoundRect.Smooth(g);

            int margin = UiTheme.FocusRingWidth + UiTheme.FocusRingGap;
            var track = new RectangleF(margin, (Height - UiTheme.ToggleHeight) / 2f, UiTheme.ToggleWidth, UiTheme.ToggleHeight);

            Color off = _hover && Enabled ? UiTheme.Blend(UiTheme.Border, UiTheme.MutedText, 0.25) : UiTheme.Border;
            Color on = _hover && Enabled ? UiTheme.AccentHover : UiTheme.Accent;
            Color trackColor = UiTheme.Blend(off, on, _pos);
            Color knobColor = UiTheme.Blend(UiTheme.MutedText, UiTheme.AccentText, _pos);
            if (!Enabled)
            {
                trackColor = UiTheme.WithOpacity(trackColor, UiTheme.DisabledOpacity);
                knobColor = UiTheme.WithOpacity(knobColor, UiTheme.DisabledOpacity);
            }

            RoundRect.Fill(g, track, track.Height / 2f, trackColor);
            float knob = track.Height - 2 * UiTheme.ToggleKnobGap;
            float knobX = track.Left + UiTheme.ToggleKnobGap + _pos * (track.Width - knob - 2 * UiTheme.ToggleKnobGap);
            using (var brush = new SolidBrush(knobColor))
                g.FillEllipse(brush, knobX, track.Top + UiTheme.ToggleKnobGap, knob, knob);

            if (Focused && Enabled && ShowFocusCues) RoundRect.FocusRing(g, track, track.Height / 2f);

            if (!string.IsNullOrEmpty(Text))
            {
                var textRect = new Rectangle((int)track.Right + UiTheme.Space2, 0, Math.Max(0, Width - (int)track.Right - UiTheme.Space2), Height);
                Color tc = Enabled ? UiTheme.Text : UiTheme.WithOpacity(UiTheme.Text, UiTheme.DisabledOpacity);
                TextRenderer.DrawText(g, Text, Font, textRect, tc,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _anim.Dispose();
            base.Dispose(disposing);
        }
    }
}
