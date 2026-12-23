using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MyProject.UI.Controls;
using MyProject.UI.Theme;

namespace MyProject.UI.Editor.Shell
{
    /// <summary>Kabuğun yuvarlak köşeli kartı (sol panel, sağ panel, zaman çizgisi): Surface zemin, köşelerin dışı pencerenin zemini. Çizgi ve gölge yok.</summary>
    public class ShellCard : Panel, IThemeSurface
    {
        public ShellCard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            ApplyTheme();
        }

        public void ApplyTheme() { BackColor = UiTheme.Surface; ForeColor = UiTheme.Text; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(RoundRect.ParentBack(this));
            RoundRect.Smooth(e.Graphics);
            RoundRect.Fill(e.Graphics, new RectangleF(0, 0, Width, Height), UiTheme.RadiusLarge, UiTheme.Surface);
        }
    }

    /// <summary>Sağ kartın sayfası (TabPage): zemini kartınkiyle aynıdır; yoksa sayfa, kartın içinde ayrı renkte bir kutu gibi durur.</summary>
    public sealed class ShellPage : TabPage, IThemeSurface
    {
        public ShellPage(string text) : base(text) { UseVisualStyleBackColor = false; ApplyTheme(); }
        public void ApplyTheme() { BackColor = UiTheme.Surface; ForeColor = UiTheme.Text; }
    }

    /// <summary>Sol şeridin çizilmiş simgeleri (simge yazı tipinde karşılığı olmayanlar tek kalınlıkta çizgiyle).</summary>
    public enum RailIcon { Media, Effect, Transition, Combo, Text, Sound, Beat }

    /// <summary>Sol şeritteki bir bölüm: üstte simge, altında adı. Checked = paneli açık. Yer dar olunca yalnız simge kalır, adı ipucundadır.</summary>
    public sealed class RailButton : RoundButton
    {
        private readonly RailIcon _icon;
        private bool _checked, _hot;

        public RailButton(RailIcon icon, string text)
        {
            _icon = icon;
            Text = text;
            AccessibleName = text;
            AccessibleRole = AccessibleRole.PageTab;
            Kind = ButtonKind.Ghost;
        }

        public bool Checked
        {
            get { return _checked; }
            set { if (_checked == value) return; _checked = value; Invalidate(); }
        }

        /// <summary>Adın altında kalan yer yetiyor mu (yetmezse yalnız simge)?</summary>
        public bool ShowsText { get { return Height >= UiTheme.RailItemMinTextHeight; } }
        /// <summary>Adın kesilmeden sığması için gereken genişlik (kesik yazı denetimi).</summary>
        public int NeededWidth { get { return TextRenderer.MeasureText(Text, UiTheme.CaptionFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width + UiTheme.Space1; } }

        protected override void OnMouseEnter(EventArgs e) { _hot = true; base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hot = false; base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            RoundRect.Smooth(g);
            var body = new RectangleF(0, 1, Width, Height - 2);
            if (_checked) RoundRect.Fill(g, body, UiTheme.Radius, UiTheme.Blend(RoundRect.ParentBack(this), UiTheme.Text, 0.12));   // iki temada da zeminden seçilir
            else if (_hot) RoundRect.Fill(g, body, UiTheme.Radius, UiTheme.Surface);
            if (Focused && ShowFocusCues || ForceFocusRing) RoundRect.Stroke(g, RoundRect.Inset(body, 1), UiTheme.Radius, UiTheme.Accent, UiTheme.FocusRingWidth);

            Color fore = !Enabled ? UiTheme.Border : _checked || _hot ? UiTheme.Text : UiTheme.MutedText;
            int size = UiTheme.Space4;
            int textH = ShowsText ? UiTheme.CaptionFont.Height : 0;
            int gap = ShowsText ? Math.Min(UiTheme.Space1 + 1, Math.Max(1, Height - size - textH - 4)) : 0;
            int top = (Height - size - gap - textH) / 2;
            DrawIcon(g, _icon, new RectangleF((Width - size) / 2f, top, size, size), fore);
            if (ShowsText)
                TextRenderer.DrawText(g, Text, UiTheme.CaptionFont, new Rectangle(0, top + size + gap, Width, textH), fore,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }

        private static void DrawIcon(Graphics g, RailIcon icon, RectangleF r, Color color)
        {
            using (var pen = new Pen(color, 1.4f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var fill = new SolidBrush(color))
            {
                Func<float, float, PointF> p = (x, y) => new PointF(r.X + x * r.Width, r.Y + y * r.Height);   // 0–1 koordinat
                switch (icon)
                {
                    case RailIcon.Media:   // çerçeve + oynat üçgeni
                        using (GraphicsPath box = RoundRect.Path(new RectangleF(r.X, r.Y + 1.5f, r.Width, r.Height - 3), 3)) g.DrawPath(pen, box);
                        g.FillPolygon(fill, new[] { p(0.40f, 0.32f), p(0.40f, 0.68f), p(0.68f, 0.5f) });
                        break;
                    case RailIcon.Effect:   // dört köşeli yıldız parıltısı
                        using (var star = new GraphicsPath())
                        {
                            star.AddCurve(new[] { p(0.5f, 0), p(0.60f, 0.40f), p(1, 0.5f) }, 0.15f);
                            star.AddCurve(new[] { p(1, 0.5f), p(0.60f, 0.60f), p(0.5f, 1) }, 0.15f);
                            star.AddCurve(new[] { p(0.5f, 1), p(0.40f, 0.60f), p(0, 0.5f) }, 0.15f);
                            star.AddCurve(new[] { p(0, 0.5f), p(0.40f, 0.40f), p(0.5f, 0) }, 0.15f);
                            star.CloseFigure();
                            g.DrawPath(pen, star);
                        }
                        break;
                    case RailIcon.Transition:   // iki klibin buluştuğu papyon
                        g.DrawPolygon(pen, new[] { p(0.02f, 0.18f), p(0.5f, 0.5f), p(0.02f, 0.82f) });
                        g.DrawPolygon(pen, new[] { p(0.98f, 0.18f), p(0.5f, 0.5f), p(0.98f, 0.82f) });
                        break;
                    case RailIcon.Combo:   // üst üste iki kutu
                        using (GraphicsPath a = RoundRect.Path(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width * 0.62f, r.Height * 0.62f), 3)) g.DrawPath(pen, a);
                        using (GraphicsPath b = RoundRect.Path(new RectangleF(r.X + r.Width * 0.36f, r.Y + r.Height * 0.36f, r.Width * 0.62f, r.Height * 0.62f), 3)) g.DrawPath(pen, b);
                        break;
                    case RailIcon.Text:
                        g.DrawLines(pen, new[] { p(0.08f, 0.26f), p(0.08f, 0.06f), p(0.92f, 0.06f), p(0.92f, 0.26f) });
                        g.DrawLine(pen, p(0.5f, 0.06f), p(0.5f, 0.94f));
                        g.DrawLine(pen, p(0.34f, 0.94f), p(0.66f, 0.94f));
                        break;
                    case RailIcon.Sound:   // çift nota
                        g.DrawLines(pen, new[] { p(0.30f, 0.80f), p(0.30f, 0.14f), p(0.94f, 0.04f), p(0.94f, 0.68f) });
                        g.DrawEllipse(pen, r.X, r.Y + r.Height * 0.66f, r.Width * 0.30f, r.Height * 0.30f);
                        g.DrawEllipse(pen, r.X + r.Width * 0.64f, r.Y + r.Height * 0.54f, r.Width * 0.30f, r.Height * 0.30f);
                        break;
                    default:   // nabız çizgisi
                        g.DrawLines(pen, new[] { p(0, 0.56f), p(0.22f, 0.56f), p(0.38f, 0.10f), p(0.60f, 0.92f), p(0.76f, 0.44f), p(1, 0.44f) });
                        break;
                }
            }
        }
    }

    /// <summary>Başlık + soluk alt yazılı geniş düğme: Vuruş araçları ve "Ne yapalım?" adımları. Kapalıysa alt yazı nedenini söyler.</summary>
    public sealed class ToolCard : RoundButton
    {
        private string _subtitle = "";
        private bool _hot;

        public ToolCard(string title, string subtitle)
        {
            Text = title;
            Subtitle = subtitle;
            Height = UiTheme.ToolCardHeight;
        }

        public string Subtitle
        {
            get { return _subtitle; }
            set { value = value ?? ""; if (_subtitle == value) return; _subtitle = value; AccessibleDescription = value; Invalidate(); }
        }

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); AccessibleName = Text; }
        protected override void OnMouseEnter(EventArgs e) { _hot = true; base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hot = false; base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            RoundRect.Smooth(g);
            var body = new RectangleF(0, 0, Width, Height);
            // Açık temada Surface ile SurfaceRaised ikisi de beyaz: kart çerçevesiz kalırsa görünmez, o yüzden dolgu SurfaceHover'dan türetilir
            Color rest = UiTheme.Blend(UiTheme.Surface, UiTheme.SurfaceHover, 0.55);
            RoundRect.Fill(g, body, UiTheme.Radius, Enabled && _hot ? UiTheme.SurfaceHover : rest);
            if (Focused && ShowFocusCues) RoundRect.Stroke(g, RoundRect.Inset(body, 1), UiTheme.Radius, UiTheme.Accent, UiTheme.FocusRingWidth);
            int x = UiTheme.Space3, w = Width - 2 * x;
            int titleH = UiTheme.BoldFont.Height, subH = _subtitle.Length == 0 ? 0 : UiTheme.CaptionFont.Height;
            int y = (Height - titleH - subH) / 2;
            var flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
            FitText.Draw(g, Text, new Rectangle(x, y, w, titleH), Enabled ? UiTheme.Text : UiTheme.Blend(UiTheme.MutedText, rest, 0.35));
            if (subH > 0) TextRenderer.DrawText(g, _subtitle, UiTheme.CaptionFont, new Rectangle(x, y + titleH, w, subH), UiTheme.MutedText, flags);
        }
    }

    /// <summary>
    /// Süzgeç çipleri: yan yana yuvarlak düğmeler, tek seçim. Sığmayan alt satıra geçer; MaxRows'u aşarsa son çip "Daha ▾" olur ve kalanlar
    /// menüde durur. Klavye: Tab ile girilir, oklar seçimi gezdirir.
    /// </summary>
    public sealed class ChipBar : Control, IThemeAware
    {
        private sealed class Chip { public string Key, Text; public Rectangle Bounds; public bool Shown; }

        private readonly List<Chip> _chips = new List<Chip>();
        private readonly ContextMenuStrip _more = new ContextMenuStrip();
        private Rectangle _moreRect;
        private string _selected, _hotKey;
        private int _maxRows = 2;
        private const string MoreKey = "\u0001more";

        public event EventHandler SelectionChanged;

        public ChipBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            AccessibleRole = AccessibleRole.PageTabList;
            ThemeToolStripRenderer.Style(_more);
        }

        public int MaxRows { get { return _maxRows; } set { if (_maxRows == value) return; _maxRows = value; Arrange(); } }
        public IList<string> ChipKeys { get { return _chips.ConvertAll(c => c.Key); } }

        public string Selected
        {
            get { return _selected; }
            set
            {
                if (_selected == value) return;
                _selected = value;
                Arrange();
                var h = SelectionChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        public void SetChips(IEnumerable<KeyValuePair<string, string>> chips, string selected)
        {
            _chips.Clear();
            foreach (var c in chips) _chips.Add(new Chip { Key = c.Key, Text = c.Value });
            _selected = selected;
            Arrange();
        }

        /// <summary>Test/tanı: çipin yeri; "Daha ▾" altındaysa Empty.</summary>
        public Rectangle BoundsOf(string key) { Chip c = _chips.Find(x => x.Key == key); return c == null || !c.Shown ? Rectangle.Empty : c.Bounds; }

        public void ApplyTheme() { Invalidate(); }

        private static int WidthOf(string text)
        {
            return TextRenderer.MeasureText(text, UiTheme.BodyFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width + UiTheme.Space2 * 2 + 2;
        }

        private static string MoreText { get { return UiText.T("shell.more"); } }

        private bool _arranging;
        private void Arrange()
        {
            if (_arranging || Width < UiTheme.ButtonWidth) return;
            _arranging = true;
            try
            {
                int gap = UiTheme.Space1 + 2, moreW = WidthOf(MoreText);
                _moreRect = Rectangle.Empty;
                // Seçili çip menüde saklı kalmasın: sığmıyorsa başa yakın bir yere alınır
                var order = new List<Chip>(_chips);
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    int x = 0, row = 0;
                    bool overflow = false;
                    for (int i = 0; i < order.Count; i++)
                    {
                        Chip c = order[i];
                        int w = Math.Min(Width, WidthOf(c.Text));
                        if (x > 0 && x + w > Width) { x = 0; row++; }
                        c.Shown = !overflow && row < _maxRows;
                        if (!c.Shown) { overflow = true; continue; }
                        c.Bounds = new Rectangle(x, row * (UiTheme.ChipHeight + gap), w, UiTheme.ChipHeight);
                        x += w + gap;
                    }
                    if (!overflow) break;
                    // "Daha ▾" son satırın sonuna sığana kadar oradaki çipler menüye geçer
                    int lastY = (_maxRows - 1) * (UiTheme.ChipHeight + gap), right = 0;
                    for (int i = order.Count - 1; i >= 0; i--)
                    {
                        Chip c = order[i];
                        if (!c.Shown) continue;
                        if (c.Bounds.Y < lastY) break;
                        if (c.Bounds.Right + gap + moreW <= Width) { right = c.Bounds.Right + gap; break; }
                        c.Shown = false;
                    }
                    _moreRect = new Rectangle(right, lastY, moreW, UiTheme.ChipHeight);
                    Chip sel = order.Find(c => c.Key == _selected);
                    if (sel == null || sel.Shown) break;
                    order.Remove(sel);
                    order.Insert(Math.Min(2, order.Count), sel);
                }
                int bottom = _moreRect.Bottom;
                foreach (Chip c in _chips) if (c.Shown) bottom = Math.Max(bottom, c.Bounds.Bottom);
                if (Height != bottom && bottom > 0) Height = bottom;
            }
            finally { _arranging = false; }
            Invalidate();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Arrange(); }

        private string KeyAt(Point p)
        {
            if (_moreRect.Contains(p)) return MoreKey;
            Chip c = _chips.Find(x => x.Shown && x.Bounds.Contains(p));
            return c == null ? null : c.Key;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            string k = KeyAt(e.Location);
            if (k == _hotKey) return;
            _hotKey = k;
            Cursor = k == null ? Cursors.Default : Cursors.Hand;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hotKey = null; Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            string k = KeyAt(e.Location);
            if (k == MoreKey) ShowMore();
            else if (k != null) Selected = k;
        }

        private void ShowMore()
        {
            _more.Items.Clear();
            foreach (Chip c in _chips)
            {
                if (c.Shown) continue;
                string key = c.Key;
                _more.Items.Add(c.Text, null, (s, e) => Selected = key);
            }
            _more.Show(this, new Point(_moreRect.Left, _moreRect.Bottom));
        }

        protected override bool IsInputKey(Keys keyData) { return base.IsInputKey(keyData) || keyData == Keys.Left || keyData == Keys.Right; }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Left || keyData == Keys.Right)   // formun "kare atla" kısayolundan önce
            {
                int i = _chips.FindIndex(c => c.Key == _selected) + (keyData == Keys.Left ? -1 : 1);
                if (i >= 0 && i < _chips.Count) Selected = _chips[i].Key;
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            RoundRect.Smooth(g);
            foreach (Chip c in _chips)
                if (c.Shown) DrawChip(g, c.Bounds, c.Text, c.Key == _selected, c.Key == _hotKey);
            if (!_moreRect.IsEmpty) DrawChip(g, _moreRect, MoreText, false, _hotKey == MoreKey);
        }

        private void DrawChip(Graphics g, Rectangle r, string text, bool selected, bool hot)
        {
            // Seçili çip yazı renginde dolu (koyuda beyaz, açıkta siyah): vurgu mavisi yalnız ana eyleme kalır
            Color fill = selected ? UiTheme.Text : hot ? UiTheme.SurfaceHover : UiTheme.Blend(UiTheme.Surface, UiTheme.SurfaceHover, 0.55);
            RoundRect.Fill(g, r, r.Height / 2f, fill);
            if (selected && Focused && ShowFocusCues) RoundRect.Stroke(g, RoundRect.Inset(r, 1), r.Height / 2f, UiTheme.Accent, UiTheme.FocusRingWidth);
            TextRenderer.DrawText(g, text, UiTheme.BodyFont, r, selected ? UiTheme.Surface : UiTheme.Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _more.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>Panel içinde alt başlık ("Hazır arka planlar") ya da soluk açıklama satırı; yüksekliğini genişliğe göre kendisi ayarlar.</summary>
    public sealed class ShellLabel : Control, IThemeAware
    {
        private readonly bool _heading;

        public ShellLabel(string text, bool heading)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            _heading = heading;
            AccessibleRole = AccessibleRole.StaticText;
            Text = text;
        }

        private TextFormatFlags Flags { get { return TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | (_heading ? TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis : TextFormatFlags.WordBreak); } }
        private Font TextFont { get { return _heading ? UiTheme.BoldFont : UiTheme.CaptionFont; } }

        public int HeightFor(int width)
        {
            return Text.Length == 0 ? 0 : TextRenderer.MeasureText(Text, TextFont, new Size(Math.Max(1, width), int.MaxValue), Flags).Height + 1;
        }

        public void ApplyTheme() { Invalidate(); }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); AccessibleName = Text; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(RoundRect.ParentBack(this));
            TextRenderer.DrawText(e.Graphics, Text, TextFont, ClientRectangle, _heading ? UiTheme.Text : UiTheme.MutedText, Flags);
        }
    }

    /// <summary>Çocuklarını tam genişlikte alt alta dizen, sığmazsa kaydıran sütun. Kart ızgarası gibi değişken yükseklikli çocuklar HeightFor verir.</summary>
    public sealed class StackPanel : SmoothScrollPanel
    {
        private sealed class Row { public Control Control; public Func<int, int> HeightFor; public int GapAfter; }

        private readonly List<Row> _rows = new List<Row>();
        private bool _busy;

        public StackPanel()
        {
            SetStyle(ControlStyles.Selectable, true);
            TabStop = false;
            Dock = DockStyle.Fill;
        }

        public void Add(Control c, Func<int, int> heightFor = null, int gapAfter = UiTheme.Space2)
        {
            var label = c as ShellLabel;
            if (heightFor == null && label != null) heightFor = label.HeightFor;
            _rows.Add(new Row { Control = c, HeightFor = heightFor, GapAfter = gapAfter });
            c.TabIndex = _rows.Count;
            Controls.Add(c);
            Arrange();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Arrange(); }

        public void Arrange()
        {
            if (_busy || Width <= UiTheme.ScrollBarAllowance) return;
            _busy = true;
            try
            {
                SuspendLayout();
                // Kaydırma çubuğu gerekmiyorsa genişliğin tamamı kullanılır; gerekiyorsa çubuğa yer bırakılır (iki geçiş)
                int w = Width;
                if (Total(w) > Height) w -= UiTheme.ScrollBarAllowance;
                int y0 = AutoScrollPosition.Y, y = y0;
                foreach (Row r in _rows)
                {
                    int h = r.HeightFor == null ? r.Control.Height : r.HeightFor(w);
                    r.Control.SetBounds(0, y, w, h);
                    y += h + (h > 0 ? r.GapAfter : 0);
                }
                ResumeLayout(false);
                AutoScrollMinSize = new Size(0, Math.Max(0, y - y0));   // yerleşim açıkken: yoksa pencere büyüyünce eski çubuk düğmelerin üstünde kalır
            }
            finally { _busy = false; }
        }

        private int Total(int w)
        {
            int y = 0;
            foreach (Row r in _rows)
            {
                int h = r.HeightFor == null ? r.Control.Height : r.HeightFor(w);
                y += h + (h > 0 ? r.GapAfter : 0);
            }
            return y;
        }
    }
}
