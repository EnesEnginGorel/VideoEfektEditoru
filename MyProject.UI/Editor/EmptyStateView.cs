using System;
using System.Drawing;
using System.Windows.Forms;
using MyProject.UI.Controls;
using MyProject.UI.Theme;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// Video açılmamışken önizleme yerinde görünen boş durum: yuvarlak köşeli yüzey, ortada büyük başlık,
    /// altında birincil "Video Aç…" düğmesi ve soluk "ya da bir video dosyasını buraya sürükleyin" ipucu.
    /// Yalnız çizer ve OpenRequested olayı verir (iş mantığı formda).
    /// </summary>
    public sealed class EmptyStateView : Control, IThemeAware
    {
        public const string TitleText = "Başlamak için bir video açın";
        public const string HintText = "ya da bir video dosyasını buraya sürükleyin";

        private readonly RoundButton _open = new RoundButton { Text = "Video Aç…", Kind = ButtonKind.Primary };

        /// <summary>"Video Aç…" düğmesine basıldı.</summary>
        public event EventHandler OpenRequested;

        public EmptyStateView()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Font = UiTheme.BodyFont;
            _open.AccessibleName = "Video Aç";
            _open.Click += (s, e) => { var h = OpenRequested; if (h != null) h(this, EventArgs.Empty); };
            Controls.Add(_open);
        }

        /// <summary>Başlık metni (test: boş durum görünüyor mu).</summary>
        public string Title { get { return TitleText; } }

        public RoundButton OpenButton { get { return _open; } }

        public void ApplyTheme() { Invalidate(); }

        private Rectangle SurfaceRect
        {
            get
            {
                int pad = UiTheme.Space2;
                return new Rectangle(pad, pad, Math.Max(1, Width - 2 * pad), Math.Max(1, Height - 2 * pad));
            }
        }

        // Dikey yığın: başlık, boşluk, düğme, boşluk, ipucu — yüzeyin ortasında
        private void Measure(out Rectangle title, out Rectangle button, out Rectangle hint)
        {
            int titleH = UiTheme.TitleFont.Height;
            int hintH = UiTheme.BodyFont.Height;
            int buttonW = UiTheme.ButtonWidth + UiTheme.Space5;
            int total = titleH + UiTheme.Space4 + UiTheme.ControlHeight + UiTheme.Space3 + hintH;
            Rectangle s = SurfaceRect;
            int y = s.Top + Math.Max(0, (s.Height - total) / 2);
            title = new Rectangle(s.Left, y, s.Width, titleH);
            button = new Rectangle(s.Left + (s.Width - buttonW) / 2, title.Bottom + UiTheme.Space4, buttonW, UiTheme.ControlHeight);
            hint = new Rectangle(s.Left, button.Bottom + UiTheme.Space3, s.Width, hintH);
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            Rectangle t, b, h;
            Measure(out t, out b, out h);
            _open.SetBounds(b.X, b.Y, b.Width, b.Height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            RoundRect.Smooth(g);
            Rectangle s = SurfaceRect;
            RoundRect.Fill(g, s, UiTheme.RadiusLarge, UiTheme.Surface);
            RoundRect.Stroke(g, s, UiTheme.RadiusLarge, UiTheme.Border, UiTheme.InputBorderWidth);

            Rectangle title, button, hint;
            Measure(out title, out button, out hint);
            var flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            TextRenderer.DrawText(g, TitleText, UiTheme.TitleFont, title, UiTheme.Text, flags);
            TextRenderer.DrawText(g, HintText, UiTheme.BodyFont, hint, UiTheme.MutedText, flags);
        }
    }
}
