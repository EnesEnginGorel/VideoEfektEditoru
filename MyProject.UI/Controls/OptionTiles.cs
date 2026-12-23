using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using MyProject.UI.Theme;

namespace MyProject.UI.Controls
{
    /// <summary>
    /// Yan yana resimli seçenek karoları (G88): tek seçim, her karoda küçük çizim + altında yazı (oran, tema, dil). Seçili karo Accent KENARLIDIR,
    /// dolgulu değil: yanındaki birincil düğmeyle yarışmasın. Klavye: ← → seçimi değiştirir.
    /// </summary>
    [DefaultEvent("SelectedIndexChanged")]
    public class OptionTiles : Control, IThemeAware
    {
        private sealed class Option { public string Text; public string Tip; }

        private readonly List<Option> _options = new List<Option>();
        private readonly Action<Graphics, int, Rectangle, Color> _painter;
        private readonly ToolTip _tip = new ToolTip();
        private int _selected;
        private int _hover = -1;
        private int _pressed = -1;

        /// <summary>Seçim değişti (fare, klavye ya da koddan).</summary>
        public event EventHandler SelectedIndexChanged;

        /// <param name="painter">(g, dizin, çizim alanı, yazı rengi) → karonun küçük çizimi.</param>
        public OptionTiles(Action<Graphics, int, Rectangle, Color> painter)
        {
            _painter = painter;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            Font = UiTheme.BodyFont;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.List;
        }

        protected override Size DefaultSize { get { return new Size(UiTheme.SidePanelWidth, UiTheme.HomeTileHeight); } }

        public void Add(string text, string tip = null)
        {
            _options.Add(new Option { Text = text, Tip = tip });
            DescribeSelection();
            Invalidate();
        }

        public int Count { get { return _options.Count; } }
        public string TextOf(int index) { return _options[index].Text; }

        [DefaultValue(0)]
        public int SelectedIndex
        {
            get { return _selected; }
            set
            {
                int v = Math.Max(0, Math.Min(_options.Count - 1, value));
                if (v == _selected) return;
                _selected = v;
                DescribeSelection();
                Invalidate();
                var h = SelectedIndexChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        private void DescribeSelection()
        {
            // Ekran okuyucu seçili karoyu da söylesin
            if (_selected < _options.Count) AccessibleDescription = _options[_selected].Tip ?? _options[_selected].Text;
        }

        public void ApplyTheme() { Invalidate(); }

        /// <summary>Karonun dikdörtgeni; dört yanda odak halkasına yer kalır.</summary>
        public Rectangle TileRect(int index)
        {
            int inset = UiTheme.FocusRingWidth + UiTheme.FocusRingGap, gap = UiTheme.Space2, n = Math.Max(1, _options.Count);
            int usable = Width - 2 * inset - (n - 1) * gap;
            int left = inset + index * gap + usable * index / n, right = inset + index * gap + usable * (index + 1) / n;
            return Rectangle.FromLTRB(left, inset, right, Height - inset);
        }

        private int HitTest(Point p)
        {
            for (int i = 0; i < _options.Count; i++) if (TileRect(i).Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = HitTest(e.Location);
            if (h == _hover) return;
            _hover = h;
            _tip.SetToolTip(this, h >= 0 ? _options[h].Tip : null);
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = -1; _pressed = -1; Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            _pressed = HitTest(e.Location);
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            int pressed = _pressed;
            _pressed = -1;
            Invalidate();
            if (e.Button == MouseButtons.Left && pressed >= 0 && HitTest(e.Location) == pressed) SelectedIndex = pressed;
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys k = keyData & Keys.KeyCode;
            return k == Keys.Left || k == Keys.Right || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Left) { SelectedIndex = _selected - 1; e.Handled = true; }
            else if (e.KeyCode == Keys.Right) { SelectedIndex = _selected + 1; e.Handled = true; }
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            RoundRect.Smooth(g);
            for (int i = 0; i < _options.Count; i++)
            {
                Rectangle r = TileRect(i);
                bool selected = i == _selected;
                Color fill = i == _pressed ? UiTheme.Darken(UiTheme.SurfaceHover, UiTheme.PressedDarken) : i == _hover ? UiTheme.SurfaceHover : UiTheme.SurfaceRaised;
                RoundRect.Fill(g, r, UiTheme.Radius, fill);
                RoundRect.Stroke(g, r, UiTheme.Radius, selected ? UiTheme.Accent : UiTheme.Border, selected ? UiTheme.SelectedCardBorderWidth : UiTheme.InputBorderWidth);
                if (selected && Focused && ShowFocusCues) RoundRect.FocusRing(g, r, UiTheme.Radius);

                Color text = selected ? UiTheme.Text : UiTheme.MutedText;
                int label = UiTheme.CardTextLineHeight;
                var picture = new Rectangle(r.Left + UiTheme.Space2, r.Top + UiTheme.Space2, r.Width - 2 * UiTheme.Space2, r.Height - label - 3 * UiTheme.Space1 - UiTheme.Space1);
                _painter(g, i, picture, text);
                TextRenderer.DrawText(g, _options[i].Text, selected ? UiTheme.BoldFont : Font, new Rectangle(r.Left + 1, r.Bottom - label - UiTheme.Space1, r.Width - 2, label), text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _tip.Dispose();
            base.Dispose(disposing);
        }
    }
}
