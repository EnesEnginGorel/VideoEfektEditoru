using System;
using System.Drawing;
using System.Windows.Forms;
using MyProject.UI.Controls;
using MyProject.UI.Theme;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// Boş projede önizlemenin yeri (G98, prototip 02): kesik çerçeveli bırakma alanı, "Videonu buraya bırak", tek birincil düğme ve altında iki
    /// ikincil yol: videosuz başlamak (hazır arka plan) ve var olan projeyi açmak. Yalnız çizer ve olay verir (iş mantığı formda).
    /// </summary>
    public sealed class EmptyStateView : Control, IThemeAware
    {
        public static string TitleText { get { return UiText.T("editor.emptyTitle"); } }
        public static string HintText { get { return UiText.T("editor.emptyHint"); } }

        private readonly RoundButton _open = new RoundButton { Text = UiText.T("editor.emptyAdd"), LeadingGlyph = IconGlyphs.Add, Kind = ButtonKind.Primary };
        private readonly RoundButton _background = new RoundButton { Text = UiText.T("editor.emptyBackground"), Kind = ButtonKind.Secondary };
        private readonly RoundButton _project = new RoundButton { Text = UiText.T("editor.emptyOpenProject"), Kind = ButtonKind.Secondary };

        /// <summary>"Video ya da görsel ekle" düğmesine basıldı.</summary>
        public event EventHandler OpenRequested;
        public event EventHandler BackgroundRequested;
        public event EventHandler ProjectRequested;

        public EmptyStateView()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Font = UiTheme.BodyFont;
            foreach (RoundButton b in new[] { _open, _background, _project })
            {
                b.AccessibleName = b.Text;
                b.Size = new Size(TextRenderer.MeasureText(b.Text, UiTheme.BodyFont).Width + 2 * UiTheme.Space4 + (b == _open ? UiTheme.Space5 + UiTheme.Space4 : 0), b == _open ? UiTheme.HomeActionHeight : UiTheme.ControlHeight + 2);
                Controls.Add(b);
            }
            _open.Click += (s, e) => { var h = OpenRequested; if (h != null) h(this, EventArgs.Empty); };
            _background.Click += (s, e) => { var h = BackgroundRequested; if (h != null) h(this, EventArgs.Empty); };
            _project.Click += (s, e) => { var h = ProjectRequested; if (h != null) h(this, EventArgs.Empty); };
        }

        /// <summary>Başlık metni (test: boş durum görünüyor mu).</summary>
        public string Title { get { return TitleText; } }

        public RoundButton OpenButton { get { return _open; } }
        public RoundButton BackgroundButton { get { return _background; } }
        public RoundButton ProjectButton { get { return _project; } }

        public void ApplyTheme() { Invalidate(); }

        // Dikey yığın: başlık, ipucu, birincil düğme, ikincil düğmeler — alanın ortasında
        private void Measure(out Rectangle title, out Rectangle hint)
        {
            int titleH = UiTheme.TitleFont.Height, hintW = Math.Max(1, Width - 2 * UiTheme.Space5);
            int hintH = TextRenderer.MeasureText(HintText, UiTheme.BodyFont, new Size(hintW, int.MaxValue), HintFlags).Height;
            int total = titleH + UiTheme.Space2 + hintH + UiTheme.Space4 + _open.Height + UiTheme.Space3 + _background.Height;
            int y = Math.Max(UiTheme.Space2, (Height - total) / 2);
            title = new Rectangle(UiTheme.Space2, y, Math.Max(1, Width - 2 * UiTheme.Space2), titleH);
            hint = new Rectangle(UiTheme.Space5, title.Bottom + UiTheme.Space2, hintW, hintH);
        }

        private const TextFormatFlags HintFlags = TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix;

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            Rectangle t, h;
            Measure(out t, out h);
            _open.Location = new Point((Width - _open.Width) / 2, h.Bottom + UiTheme.Space4);
            int x = (Width - _background.Width - UiTheme.Space2 - _project.Width) / 2, y = _open.Bottom + UiTheme.Space3;
            _background.Location = new Point(x, y);
            _project.Location = new Point(_background.Right + UiTheme.Space2, y);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            RoundRect.Smooth(g);
            using (System.Drawing.Drawing2D.GraphicsPath path = RoundRect.Path(new RectangleF(1.5f, 1.5f, Width - 3, Height - 3), UiTheme.RadiusLarge))
            using (var pen = new Pen(UiTheme.Border, 2f) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash }) g.DrawPath(pen, path);
            Rectangle title, hint;
            Measure(out title, out hint);
            TextRenderer.DrawText(g, TitleText, UiTheme.TitleFont, title, UiTheme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            TextRenderer.DrawText(g, HintText, UiTheme.BodyFont, hint, UiTheme.MutedText, HintFlags);
        }
    }
}
