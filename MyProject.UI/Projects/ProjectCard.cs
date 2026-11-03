using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using MyProject.Entities;
using MyProject.UI.Controls;
using MyProject.UI.Theme;

namespace MyProject.UI.Projects
{
    /// <summary>
    /// Projelerim ekranındaki tek kart: üstte küçük resim (16:9 ya da 9:16 kutuya sığdırılmış), altında ad, "2 saat önce düzenlendi" ve
    /// "00:12 · 9:16". Tıklama = aç; sağ tık ya da sağ üstteki ⋯ = menü. Kart iş mantığı bilmez: olay verir, form karar verir.
    /// </summary>
    public class ProjectCard : UserControl, IThemeAware
    {
        private const string MoreGlyph = "";   // ⋯ (More)

        private Bitmap _thumb;
        private bool _hover;
        private bool _selected;

        /// <summary>Kartın gövdesine tıklandı (aç).</summary>
        public event EventHandler OpenRequested;
        /// <summary>Sağ tık ya da ⋯ düğmesi: menü iste (ekran koordinatı).</summary>
        public event EventHandler<Point> MenuRequested;

        public ProjectCard(UserProject project, bool fileMissing, DateTime now)
        {
            Project = project;
            FileMissing = fileMissing;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
            TabStop = true;
            Font = UiTheme.BodyFont;
            Size = new Size(UiTheme.ProjectCardWidth,
                UiTheme.Space2 + UiTheme.ProjectThumbHeight + UiTheme.SmallGap + UiTheme.ProjectCardTextLines * UiTheme.CardTextLineHeight + UiTheme.Space2);
            Margin = new Padding(UiTheme.SmallGap);
            AccessibleName = project.Name;
            AccessibleRole = AccessibleRole.PushButton;
            Subtitle = Describe(project, now);
            Details = DescribeDetails(project);
        }

        public UserProject Project { get; private set; }
        public int ProjectId { get { return Project.ProjectId; } }
        public string ProjectName { get { return Project.Name; } }
        /// <summary>Proje dosyası diskte yok: kartta "dosya bulunamadı" görünür, açılamaz.</summary>
        public bool FileMissing { get; private set; }
        /// <summary>"2 saat önce düzenlendi".</summary>
        public string Subtitle { get; private set; }
        /// <summary>"00:12 · 9:16".</summary>
        public string Details { get; private set; }
        public bool HasThumbnail { get { return _thumb != null; } }

        public bool Selected
        {
            get { return _selected; }
            set { if (_selected == value) return; _selected = value; Invalidate(); }
        }

        /// <summary>Küçük resmi verir (kart sahiplenir ve bırakır).</summary>
        public void SetThumbnail(Bitmap bmp)
        {
            if (_thumb != null) _thumb.Dispose();
            _thumb = bmp;
            Invalidate();
        }

        /// <summary>⋯ düğmesinin kart içindeki alanı.</summary>
        public Rectangle MenuRect
        {
            get
            {
                int s = UiTheme.ProjectMenuButtonSize;
                return new Rectangle(Width - UiTheme.Space2 - s - UiTheme.SmallGap, UiTheme.Space2 + UiTheme.SmallGap, s, s);
            }
        }

        /// <summary>Küçük resim kutusu.</summary>
        public Rectangle ThumbRect
        {
            get { return new Rectangle(UiTheme.Space2, UiTheme.Space2, Width - 2 * UiTheme.Space2, UiTheme.ProjectThumbHeight); }
        }

        public void ApplyTheme() { Invalidate(); }

        // ---------- metinler (saf işlevler: testlenir) ----------

        /// <summary>"az önce", "5 dakika önce", "2 saat önce", "dün", "3 gün önce"; bir haftadan eskiyse tarih.</summary>
        public static string RelativeTime(DateTime when, DateTime now)
        {
            TimeSpan d = now - when;
            if (d.TotalSeconds < 60) return "az önce";
            if (d.TotalMinutes < 60) return ((int)d.TotalMinutes).ToString(CultureInfo.InvariantCulture) + " dakika önce";
            if (d.TotalHours < 24 && when.Date == now.Date) return ((int)d.TotalHours).ToString(CultureInfo.InvariantCulture) + " saat önce";
            int days = (int)(now.Date - when.Date).TotalDays;
            if (days <= 1) return days == 1 ? "dün" : ((int)d.TotalHours).ToString(CultureInfo.InvariantCulture) + " saat önce";
            if (days < 7) return days.ToString(CultureInfo.InvariantCulture) + " gün önce";
            return when.ToString("d MMMM yyyy", CultureInfo.GetCultureInfo("tr-TR"));
        }

        public static string Describe(UserProject p, DateTime now)
        {
            if (p.UpdatedAt.HasValue) return RelativeTime(p.UpdatedAt.Value, now) + " düzenlendi";
            return RelativeTime(p.CreatedAt, now) + " oluşturuldu";
        }

        /// <summary>mm:ss (bir saati aşarsa h:mm:ss).</summary>
        public static string FormatDuration(int ms)
        {
            long total = (long)Math.Round(ms / 1000.0);
            long h = total / 3600, m = (total / 60) % 60, s = total % 60;
            return h > 0
                ? h.ToString(CultureInfo.InvariantCulture) + ":" + m.ToString("00", CultureInfo.InvariantCulture) + ":" + s.ToString("00", CultureInfo.InvariantCulture)
                : m.ToString("00", CultureInfo.InvariantCulture) + ":" + s.ToString("00", CultureInfo.InvariantCulture);
        }

        /// <summary>1080x1920 → "9:16"; bilinen oran yoksa "WxH".</summary>
        public static string FormatCanvas(int width, int height)
        {
            if (width <= 0 || height <= 0) return string.Empty;
            int a = width, b = height;
            while (b != 0) { int t = a % b; a = b; b = t; }
            int rw = width / a, rh = height / a;
            if (rw <= 32 && rh <= 32) return rw.ToString(CultureInfo.InvariantCulture) + ":" + rh.ToString(CultureInfo.InvariantCulture);
            return width.ToString(CultureInfo.InvariantCulture) + "×" + height.ToString(CultureInfo.InvariantCulture);
        }

        public static string DescribeDetails(UserProject p)
        {
            string duration = p.DurationMs.HasValue ? FormatDuration(p.DurationMs.Value) : "video yok";
            string canvas = p.CanvasWidth.HasValue && p.CanvasHeight.HasValue ? FormatCanvas(p.CanvasWidth.Value, p.CanvasHeight.Value) : "";
            return canvas.Length == 0 ? duration : duration + " · " + canvas;
        }

        // ---------- fare ve klavye ----------

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            // Düğme basılı bırakıp başka yerde bırakmak tıklama sayılmaz
            if (!ClientRectangle.Contains(e.Location)) return;
            Focus();
            if (e.Button == MouseButtons.Right || (e.Button == MouseButtons.Left && MenuRect.Contains(e.Location)))
            {
                var h = MenuRequested;
                if (h != null) h(this, PointToScreen(e.Button == MouseButtons.Right ? e.Location : new Point(MenuRect.Left, MenuRect.Bottom)));
                return;
            }
            if (e.Button == MouseButtons.Left)
            {
                var h = OpenRequested;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Enter: case Keys.Delete: case Keys.F2: return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        // ---------- çizim ----------

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            RoundRect.Smooth(g);

            var body = new RectangleF(0, 0, Width, Height);
            RoundRect.Fill(g, body, UiTheme.Radius, _hover ? UiTheme.SurfaceHover : UiTheme.Surface);
            if (_selected || Focused) RoundRect.Stroke(g, body, UiTheme.Radius, UiTheme.Accent, _selected ? UiTheme.SelectedCardBorderWidth : UiTheme.InputBorderWidth);
            else RoundRect.Stroke(g, body, UiTheme.Radius, UiTheme.Border, UiTheme.InputBorderWidth);

            // Küçük resim kutusu: koyu zemin; görüntü oranı korunarak ortaya sığdırılır (9:16 dikey kare kutunun ortasında durur)
            Rectangle box = ThumbRect;
            RoundRect.Fill(g, box, UiTheme.RadiusSmall, UiTheme.PreviewBackground);
            if (_thumb != null)
            {
                Rectangle fit = Fit(_thumb.Size, box);
                var state = g.Save();
                using (var clip = RoundRect.Path(box, UiTheme.RadiusSmall)) g.SetClip(clip, System.Drawing.Drawing2D.CombineMode.Intersect);
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.DrawImage(_thumb, fit);
                g.Restore(state);
            }
            else
            {
                string msg = FileMissing ? "dosya bulunamadı" : (Project.DurationMs.HasValue ? "…" : "boş proje");
                TextRenderer.DrawText(g, msg, UiTheme.BodyFont, box, FileMissing ? UiTheme.Danger : UiTheme.MutedText,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
            if (FileMissing && _thumb != null)
            {
                var strip = new Rectangle(box.Left, box.Bottom - UiTheme.CardTextLineHeight, box.Width, UiTheme.CardTextLineHeight);
                using (var br = new SolidBrush(UiTheme.WithOpacity(UiTheme.Background, 0.8)))
                    g.FillRectangle(br, strip);
                TextRenderer.DrawText(g, "dosya bulunamadı", UiTheme.BodyFont, strip, UiTheme.Danger,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }

            // ⋯ menü alanı: sağ üstte yuvarlak zeminli glif (üzerine gelince belirginleşir)
            if (_hover || Focused)
            {
                Rectangle m = MenuRect;
                RoundRect.Fill(g, m, UiTheme.Radius, UiTheme.WithOpacity(UiTheme.Background, 0.7));
                TextRenderer.DrawText(g, MoreGlyph, UiTheme.IconFont(UiTheme.IconGlyphSize), m, UiTheme.Text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }

            int line = UiTheme.CardTextLineHeight;
            int left = UiTheme.Space2;
            int width = Width - 2 * UiTheme.Space2;
            int top = box.Bottom + UiTheme.SmallGap;
            var flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(g, ProjectName, UiTheme.BoldFont, new Rectangle(left, top, width, line), UiTheme.Text, flags);
            TextRenderer.DrawText(g, Subtitle, UiTheme.BodyFont, new Rectangle(left, top + line, width, line), UiTheme.MutedText, flags);
            TextRenderer.DrawText(g, Details, UiTheme.BodyFont, new Rectangle(left, top + 2 * line, width, line), UiTheme.MutedText, flags);
        }

        private static Rectangle Fit(Size image, Rectangle box)
        {
            if (image.Width <= 0 || image.Height <= 0) return box;
            double scale = Math.Min((double)box.Width / image.Width, (double)box.Height / image.Height);
            int w = Math.Max(1, (int)Math.Round(image.Width * scale));
            int h = Math.Max(1, (int)Math.Round(image.Height * scale));
            return new Rectangle(box.Left + (box.Width - w) / 2, box.Top + (box.Height - h) / 2, w, h);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _thumb != null) { _thumb.Dispose(); _thumb = null; }
            base.Dispose(disposing);
        }
    }
}
