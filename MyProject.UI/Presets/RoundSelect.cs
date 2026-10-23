using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using MyProject.UI.Controls;
using MyProject.UI.Theme;

namespace MyProject.UI.Presets
{
    /// <summary>
    /// Yuvarlak çerçeveli seçim kutusu (ComboBox'ın yerine): kapalıyken seçili öğenin metni + ▾; tıklayınca (ya da Boşluk/Enter/Alt+↓)
    /// listeyi temalı bir açılır menü olarak gösterir. ↑ ↓ seçimi doğrudan değiştirir. Öğeler ToString() ile görünür.
    /// </summary>
    [DefaultEvent("SelectedIndexChanged")]
    public class RoundSelect : Control, IThemeAware
    {
        private readonly List<object> _items = new List<object>();
        private int _selected = -1;
        private bool _hover;

        public event EventHandler SelectedIndexChanged;

        public RoundSelect()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
            TabStop = true;
            Font = UiTheme.BodyFont;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.ComboBox;
            Height = UiTheme.ControlHeight;
        }

        protected override Size DefaultSize { get { return new Size(UiTheme.LabelWidth * 2, UiTheme.ControlHeight); } }

        /// <summary>Seçilebilir öğeler (ekle/çıkar sonrası SelectedIndex'i çağıran düzenler).</summary>
        [Browsable(false)]
        public IList<object> Items { get { return _items; } }

        [Browsable(false)]
        public int SelectedIndex
        {
            get { return _selected; }
            set
            {
                int v = _items.Count == 0 ? -1 : Math.Max(-1, Math.Min(_items.Count - 1, value));
                if (v == _selected) return;
                _selected = v;
                Invalidate();
                var h = SelectedIndexChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        [Browsable(false)]
        public object SelectedItem { get { return _selected >= 0 && _selected < _items.Count ? _items[_selected] : null; } }

        public void ApplyTheme() { Invalidate(); }

        // ---------------------------------------------------------------- Açılır liste

        /// <summary>Listeyi açar; kullanıcı bir öğe seçerse SelectedIndex değişir.</summary>
        public void DropDown()
        {
            if (!Enabled || _items.Count == 0) return;
            var menu = new ContextMenuStrip { MinimumSize = new Size(Width, 0), ShowCheckMargin = false, ShowImageMargin = false };
            for (int i = 0; i < _items.Count; i++)
            {
                int index = i;
                var item = new ToolStripMenuItem(Convert.ToString(_items[i]) ?? string.Empty) { Checked = i == _selected };
                item.Click += (s, e) => SelectedIndex = index;
                menu.Items.Add(item);
            }
            ThemeToolStripRenderer.Style(menu);
            menu.Closed += (s, e) => menu.BeginInvoke(new Action(menu.Dispose));
            menu.Show(this, new Point(0, Height));
        }

        // ---------------------------------------------------------------- Etkileşim

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            Focus();
            DropDown();
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys code = keyData & Keys.KeyCode;
            return code == Keys.Up || code == Keys.Down || code == Keys.Enter || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (!Enabled) return;
            if (e.KeyCode == Keys.Up) { SelectedIndex = _selected - 1; e.Handled = true; }
            else if (e.KeyCode == Keys.Down && !e.Alt) { SelectedIndex = _selected + 1; e.Handled = true; }
            else if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter || (e.KeyCode == Keys.Down && e.Alt)) { DropDown(); e.Handled = true; }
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

            var box = new RectangleF(0, 0, Width, Height);
            Color back = !Enabled ? UiTheme.Blend(UiTheme.InputBackground, RoundRect.ParentBack(this), 0.5) : _hover ? UiTheme.SurfaceHover : UiTheme.InputBackground;
            RoundRect.Fill(g, box, UiTheme.RadiusSmall, back);
            bool focused = Focused && Enabled && ShowFocusCues;
            RoundRect.Stroke(g, box, UiTheme.RadiusSmall, focused ? UiTheme.Accent : UiTheme.Border, focused ? UiTheme.InputFocusBorderWidth : UiTheme.InputBorderWidth);

            int arrowArea = UiTheme.SpinnerWidth + UiTheme.Space2;
            Color text = Enabled ? UiTheme.Text : UiTheme.WithOpacity(UiTheme.Text, UiTheme.DisabledOpacity);
            var textRect = new Rectangle(UiTheme.Space2, 0, Math.Max(0, Width - arrowArea - UiTheme.Space2), Height);
            TextRenderer.DrawText(g, Convert.ToString(SelectedItem) ?? string.Empty, Font, textRect, text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);

            // ▾ işareti
            float cx = Width - arrowArea / 2f - UiTheme.Space1 / 2f, cy = Height / 2f, w = 4f, h = 2.5f;
            var pts = new[] { new PointF(cx - w, cy - h / 2f), new PointF(cx + w, cy - h / 2f), new PointF(cx, cy + h) };
            Color arrow = Enabled ? UiTheme.MutedText : UiTheme.WithOpacity(UiTheme.MutedText, UiTheme.DisabledOpacity);
            using (var brush = new SolidBrush(arrow)) g.FillPolygon(brush, pts);
        }
    }
}
