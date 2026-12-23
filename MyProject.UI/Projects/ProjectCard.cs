using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using MyProject.Entities;
using MyProject.UI.Controls;
using MyProject.UI.Theme;

namespace MyProject.UI.Projects
{
    /// <summary>Kartın yerleşimi. Classic: Projelerim penceresi. Grid / Hero: ana ekranın ızgara kartı ve "Kaldığın yerden devam et" kartı (G88).</summary>
    public enum ProjectCardStyle { Classic, Grid, Hero }

    /// <summary>
    /// Projelerim ekranındaki tek kart: üstte küçük resim (16:9 ya da 9:16 kutuya sığdırılmış), altında ad, "2 saat önce düzenlendi" ve
    /// "00:12 · 9:16". Tıklama = aç; sağ tık ya da sağ üstteki ⋯ = menü. Kart iş mantığı bilmez: olay verir, form karar verir.
    /// </summary>
    public class ProjectCard : UserControl, IThemeAware
    {
        private const string MoreGlyph = "";   // ⋯ (More)

        private Bitmap _thumb;
        private Bitmap _backdrop;   // Grid/Hero: küçük resmin kutuyu dolduran minik kopyası (büyütülünce bulanık zemin olur)
        private Bitmap _thumbCache; // küçük resim kutusunun hazır çizimi (köşeleri yuvarlak, saydam): kaydırırken yeniden ölçeklenmez
        private bool _hover;
        private bool _pressed;
        private bool _selected;

        /// <summary>Kartın gövdesine tıklandı (aç).</summary>
        public event EventHandler OpenRequested;
        /// <summary>Sağ tık ya da ⋯ düğmesi: menü iste (ekran koordinatı).</summary>
        public event EventHandler<Point> MenuRequested;

        public ProjectCard(UserProject project, bool fileMissing, DateTime now, ProjectCardStyle style = ProjectCardStyle.Classic)
        {
            CardStyle = style;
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
            if (style == ProjectCardStyle.Classic) return;
            Cursor = Cursors.Hand;
            Margin = Padding.Empty;
            Summary = Capitalize(RelativeTime(project.UpdatedAt ?? project.CreatedAt, now)) + " · " + Details;
            AccessibleDescription = fileMissing ? UiText.T("projects.fileMissing") : Summary;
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
        public ProjectCardStyle CardStyle { get; private set; }
        /// <summary>Ana ekran kartının tek bilgi satırı: "Dün · 00:12 · 9:16".</summary>
        public string Summary { get; private set; }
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
            DropThumbCache();
            if (_backdrop != null) { _backdrop.Dispose(); _backdrop = null; }
            if (bmp != null && CardStyle != ProjectCardStyle.Classic) _backdrop = MakeBackdrop(bmp);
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
            get
            {
                if (CardStyle == ProjectCardStyle.Hero)
                {
                    // 16:9; dar pencerede yazıya yer kalsın diye kartın %55'ini aşmaz
                    int h = Height - 2 * UiTheme.Space3;
                    return new Rectangle(UiTheme.Space3, UiTheme.Space3, Math.Min(h * 16 / 9, Width * 11 / 20), h);
                }
                if (CardStyle == ProjectCardStyle.Grid) return new Rectangle(UiTheme.Space2, UiTheme.Space2, Width - 2 * UiTheme.Space2, GridThumbHeight(Width));
                return new Rectangle(UiTheme.Space2, UiTheme.Space2, Width - 2 * UiTheme.Space2, UiTheme.ProjectThumbHeight);
            }
        }

        private static int GridThumbHeight(int cardWidth) { return (cardWidth - 2 * UiTheme.Space2) * 9 / 16; }

        /// <summary>Izgara kartının genişliğe göre yüksekliği: 16:9 küçük resim + ad + bilgi satırı.</summary>
        public static int GridHeight(int cardWidth)
        {
            return UiTheme.Space2 + GridThumbHeight(cardWidth) + UiTheme.Space2 + 2 * UiTheme.CardTextLineHeight + UiTheme.Space2;
        }

        /// <summary>Hero kartındaki "Devam et" alanı (çizimdir; kartın tamamı tıklanır).</summary>
        public Rectangle ContinueRect
        {
            get
            {
                int left = ThumbRect.Right + UiTheme.Space5;
                int textW = TextRenderer.MeasureText(UiText.T("home.continue"), UiTheme.BoldFont).Width;
                int w = Math.Min(Width - left - UiTheme.Space4, textW + UiTheme.Space4 + UiTheme.IconGap + 2 * UiTheme.Space4);
                return new Rectangle(left, Height - UiTheme.Space4 - UiTheme.HomeActionHeight, w, UiTheme.HomeActionHeight);
            }
        }

        public void ApplyTheme() { DropThumbCache(); Invalidate(); }

        private void DropThumbCache()
        {
            if (_thumbCache != null) { _thumbCache.Dispose(); _thumbCache = null; }
        }

        // ---------- metinler (saf işlevler: testlenir) ----------

        /// <summary>"az önce", "5 dakika önce", "2 saat önce", "dün", "3 gün önce"; bir haftadan eskiyse tarih.</summary>
        public static string RelativeTime(DateTime when, DateTime now)
        {
            TimeSpan d = now - when;
            if (d.TotalSeconds < 60) return UiText.T("projects.justNow");
            if (d.TotalMinutes < 60) return UiText.F("projects.minutesAgo", ((int)d.TotalMinutes).ToString(CultureInfo.InvariantCulture));
            if (d.TotalHours < 24 && when.Date == now.Date) return UiText.F("projects.hoursAgo", ((int)d.TotalHours).ToString(CultureInfo.InvariantCulture));
            int days = (int)(now.Date - when.Date).TotalDays;
            if (days <= 1) return days == 1 ? UiText.T("projects.yesterday") : UiText.F("projects.hoursAgo", ((int)d.TotalHours).ToString(CultureInfo.InvariantCulture));
            if (days < 7) return UiText.F("projects.daysAgo", days.ToString(CultureInfo.InvariantCulture));
            return when.ToString("d MMMM yyyy", UiText.Culture);
        }

        public static string Describe(UserProject p, DateTime now)
        {
            if (p.UpdatedAt.HasValue) return UiText.F("projects.edited", RelativeTime(p.UpdatedAt.Value, now));
            return UiText.F("projects.created", RelativeTime(p.CreatedAt, now));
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
            string duration = p.DurationMs.HasValue ? FormatDuration(p.DurationMs.Value) : UiText.T("projects.noVideo");
            string canvas = p.CanvasWidth.HasValue && p.CanvasHeight.HasValue ? FormatCanvas(p.CanvasWidth.Value, p.CanvasHeight.Value) : "";
            return canvas.Length == 0 ? duration : duration + " · " + canvas;
        }

        private static string Capitalize(string s)
        {
            return string.IsNullOrEmpty(s) ? s : s.Substring(0, 1).ToUpper(UiText.Culture) + s.Substring(1);
        }

        // ---------- fare ve klavye ----------

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; _pressed = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); } }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_pressed) { _pressed = false; Invalidate(); }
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
            if (CardStyle != ProjectCardStyle.Classic) { PaintHome(g, e.ClipRectangle); return; }

            var body = new RectangleF(0, 0, Width, Height);
            RoundRect.Fill(g, body, UiTheme.Radius, _hover ? UiTheme.SurfaceHover : UiTheme.Surface);
            if (_selected || Focused) RoundRect.Stroke(g, body, UiTheme.Radius, UiTheme.Accent, _selected ? UiTheme.SelectedCardBorderWidth : UiTheme.InputBorderWidth);
            else RoundRect.Stroke(g, body, UiTheme.Radius, UiTheme.Border, UiTheme.InputBorderWidth);

            // Küçük resim kutusu: koyu zemin; görüntü oranı korunarak ortaya sığdırılır (9:16 dikey kare kutunun ortasında durur)
            Rectangle box = ThumbRect;
            if (_thumb != null) DrawThumb(g, box, e.ClipRectangle);
            else
            {
                RoundRect.Fill(g, box, UiTheme.RadiusSmall, UiTheme.PreviewBackground);
                string msg = FileMissing ? UiText.T("projects.fileMissing") : (Project.DurationMs.HasValue ? "…" : UiText.T("projects.emptyProject"));
                TextRenderer.DrawText(g, msg, UiTheme.BodyFont, box, FileMissing ? UiTheme.Danger : UiTheme.MutedText,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
            if (FileMissing && _thumb != null)
            {
                var strip = new Rectangle(box.Left, box.Bottom - UiTheme.CardTextLineHeight, box.Width, UiTheme.CardTextLineHeight);
                using (var br = new SolidBrush(UiTheme.WithOpacity(UiTheme.Background, 0.8)))
                    g.FillRectangle(br, strip);
                TextRenderer.DrawText(g, UiText.T("projects.fileMissing"), UiTheme.BodyFont, strip, UiTheme.Danger,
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

        // ---------- ana ekran çizimi (G88): önce görüntü, sonra ad, en altta soluk tek satır ----------

        private void PaintHome(Graphics g, Rectangle clip)
        {
            bool hero = CardStyle == ProjectCardStyle.Hero;
            var body = new RectangleF(0, 0, Width, Height);
            Color back = _hover ? UiTheme.SurfaceHover : UiTheme.Surface;
            if (_pressed) back = UiTheme.Darken(UiTheme.SurfaceHover, UiTheme.PressedDarken);
            RoundRect.Fill(g, body, UiTheme.RadiusLarge, back);
            if (Focused && ShowFocusCues) RoundRect.Stroke(g, body, UiTheme.RadiusLarge, UiTheme.Accent, UiTheme.FocusRingWidth);
            else RoundRect.Stroke(g, body, UiTheme.RadiusLarge, UiTheme.Border, UiTheme.InputBorderWidth);

            Rectangle box = ThumbRect;
            if (clip.IntersectsWith(box)) PaintHomeThumb(g, box, clip);
            // Kaydırınca yalnız ince bir şerit açılır: şerit yazılara değmiyorsa yazılar çizilmez
            if (!hero && clip.Bottom <= box.Bottom && !_hover && !Focused) return;
            if (hero && clip.Right <= box.Right) return;

            var line = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
            if (!hero)
            {
                int top = box.Bottom + UiTheme.Space2, left = box.Left + UiTheme.Space1, w = box.Width - 2 * UiTheme.Space1;
                TextRenderer.DrawText(g, ProjectName, UiTheme.BoldFont, new Rectangle(left, top, w, UiTheme.CardTextLineHeight), UiTheme.Text, line);
                TextRenderer.DrawText(g, Summary, UiTheme.BodyFont, new Rectangle(left, top + UiTheme.CardTextLineHeight, w, UiTheme.CardTextLineHeight), UiTheme.MutedText, line);
                if (_hover || (Focused && ShowFocusCues)) PaintMenuGlyph(g, true);
                return;
            }

            Rectangle go = ContinueRect;
            int x = go.Left, width = Width - x - UiTheme.Space4;
            int y = UiTheme.Space4;
            TextRenderer.DrawText(g, UiText.T("home.continueTitle"), UiTheme.BodyFont, new Rectangle(x, y, width - UiTheme.ProjectMenuButtonSize - UiTheme.Space2, UiTheme.ProjectMenuButtonSize), UiTheme.MutedText, line);
            y += UiTheme.ProjectMenuButtonSize + UiTheme.Space2;
            // Ad en çok iki satır; sığmazsa sonunda "…"
            var wrap = TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.TextBoxControl;
            Font nameFont = Height > UiTheme.HomeTopCardHeight + UiTheme.Space5 ? UiTheme.PageTitleFont : UiTheme.TitleFont;   // büyüyen kartta ad da büyür
            int nameH = Math.Min(2 * nameFont.Height, TextRenderer.MeasureText(g, ProjectName, nameFont, new Size(width, int.MaxValue), wrap).Height);
            TextRenderer.DrawText(g, ProjectName, nameFont, new Rectangle(x, y, width, nameH), UiTheme.Text, wrap);
            y += nameH + UiTheme.Space1;
            TextRenderer.DrawText(g, Summary, UiTheme.BodyFont, new Rectangle(x, y, width, UiTheme.CardTextLineHeight), UiTheme.MutedText, line);

            // "Devam et": ikincil düğme görünümü (birincil düğme sayfada tek: Yeni proje)
            RoundRect.Fill(g, go, UiTheme.Radius, _hover ? UiTheme.Blend(UiTheme.SurfaceHover, UiTheme.Text, 0.08) : UiTheme.SurfaceRaised);
            RoundRect.Stroke(g, go, UiTheme.Radius, _hover ? UiTheme.MutedText : UiTheme.Border, UiTheme.InputBorderWidth);
            var glyph = new Rectangle(go.Left + UiTheme.Space4, go.Top, UiTheme.Space4, go.Height);
            TextRenderer.DrawText(g, IconGlyphs.Play, UiTheme.IconFont(UiTheme.IconGlyphSize), glyph, UiTheme.Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, UiText.T("home.continue"), UiTheme.BoldFont,
                Rectangle.FromLTRB(glyph.Right + UiTheme.IconGap, go.Top, go.Right - UiTheme.Space1, go.Bottom), UiTheme.Text, line);
            PaintMenuGlyph(g, false);
        }

        private void PaintMenuGlyph(Graphics g, bool overImage)
        {
            Rectangle m = MenuRect;
            if (overImage) RoundRect.Fill(g, m, UiTheme.RadiusSmall, UiTheme.WithOpacity(UiTheme.Background, 0.85));
            TextRenderer.DrawText(g, MoreGlyph, UiTheme.IconFont(UiTheme.IconGlyphSize), m, overImage ? UiTheme.Text : UiTheme.MutedText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        /// <summary>Hazır küçük resmi basar (yalnız kirli kısmını); yoksa bir kez kurar. Kutu boyutu, resim ya da tema değişince yenilenir.</summary>
        private void DrawThumb(Graphics g, Rectangle box, Rectangle clip)
        {
            if (_thumbCache == null || _thumbCache.Size != box.Size)
            {
                DropThumbCache();
                _thumbCache = BuildThumb(box.Size);
            }
            Rectangle part = Rectangle.Intersect(box, clip);
            if (part.Width <= 0 || part.Height <= 0) return;
            var state = g.Save();
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;   // 1:1 kopya: ölçekleme yok
            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;   // AntiAlias resmin düz kenarını da yumuşatır: çevresinde soluk/koyu çizgi kalırdı
            g.DrawImage(_thumbCache, part, new Rectangle(part.X - box.X, part.Y - box.Y, part.Width, part.Height), GraphicsUnit.Pixel);
            g.Restore(state);
        }

        private Bitmap BuildThumb(Size size)
        {
            var box = new Rectangle(Point.Empty, size);
            bool home = CardStyle != ProjectCardStyle.Classic;
            var flat = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(flat))
            {
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;   // SmoothingMode bilerek kapalı (DrawThumb'daki neden)
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.Clear(UiTheme.PreviewBackground);
                Rectangle fit = Fit(_thumb.Size, box);
                // Oran kutuya yakınsa (dar pencerede devam kartı, yuvarlama farkı) kenarda ince şerit kalmasın: kutu dolana dek büyütülür, taşan kırpılır
                if (home && box.Width - fit.Width <= box.Width / 5 && box.Height - fit.Height <= box.Height / 5)
                {
                    double k = Math.Max((double)box.Width / fit.Width, (double)box.Height / fit.Height);
                    int fw = (int)Math.Ceiling(fit.Width * k), fh = (int)Math.Ceiling(fit.Height * k);
                    fit = new Rectangle(box.Left + (box.Width - fw) / 2, box.Top + (box.Height - fh) / 2, fw, fh);
                }
                if (_backdrop != null && (fit.Width < box.Width - 1 || fit.Height < box.Height - 1))
                {
                    // Dikey video kutuyu doldurmaz: boşluk siyah kalmasın, görüntünün kendi renkleri karartılmış ve bulanık görünsün
                    g.DrawImage(_backdrop, Rectangle.Inflate(box, box.Width / 8, box.Height / 8));
                    using (var dim = new SolidBrush(UiTheme.WithOpacity(UiTheme.PreviewBackground, UiTheme.HomeBackdropDim))) g.FillRectangle(dim, box);
                }
                // TileFlipXY: ölçekleme resmin kenarında dışarıyı (koyu zemini) değil kendi pikselini örnekler; kenarda koyu çizgi kalmaz
                using (var edge = new System.Drawing.Imaging.ImageAttributes())
                {
                    edge.SetWrapMode(System.Drawing.Drawing2D.WrapMode.TileFlipXY);
                    g.DrawImage(_thumb, fit, 0, 0, _thumb.Width, _thumb.Height, GraphicsUnit.Pixel, edge);
                }
            }
            RoundCorners(flat, home ? UiTheme.Radius : UiTheme.RadiusSmall);
            return flat;
        }

        /// <summary>
        /// Dört köşeyi yumuşak kenarla saydamlaştırır (kart zemini değişse de doğru görünür). Yalnız köşe pikselleri değişir, düz kenarlar birebir kalır.
        /// </summary>
        private static void RoundCorners(Bitmap bmp, int radius)
        {
            int d = Math.Min(2 * radius, Math.Min(bmp.Width, bmp.Height)), r = d / 2;
            using (var mask = new Bitmap(d, d))
            {
                using (Graphics g = Graphics.FromImage(mask)) { RoundRect.Smooth(g); RoundRect.Fill(g, new RectangleF(0, 0, d, d), radius, Color.White); }
                for (int y = 0; y < d; y++)
                    for (int x = 0; x < d; x++)
                    {
                        int alpha = mask.GetPixel(x, y).A;
                        if (alpha == 255) continue;
                        int tx = x < r ? x : bmp.Width - d + x, ty = y < r ? y : bmp.Height - d + y;
                        bmp.SetPixel(tx, ty, Color.FromArgb(alpha, bmp.GetPixel(tx, ty)));
                    }
            }
        }

        private void PaintHomeThumb(Graphics g, Rectangle box, Rectangle clip)
        {
            if (_thumb != null) DrawThumb(g, box, clip);
            else RoundRect.Fill(g, box, UiTheme.Radius, UiTheme.InputBackground);
            if (_thumb == null)
            {
                RoundRect.Stroke(g, box, UiTheme.Radius, UiTheme.Border, UiTheme.InputBorderWidth);
                bool loading = !FileMissing && !string.IsNullOrEmpty(Project.ThumbnailPath);
                if (loading) return;   // küçük resim birazdan gelir: yazı yanıp sönmesin
                int iconH = UiTheme.IconFont(UiTheme.HomeIconSize).Height, gap = UiTheme.Space2;
                int top = box.Top + (box.Height - iconH - gap - UiTheme.CardTextLineHeight) / 2;
                Color c = FileMissing ? UiTheme.Danger : UiTheme.MutedText;
                var mid = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
                TextRenderer.DrawText(g, FileMissing ? IconGlyphs.Warning : IconGlyphs.Film, UiTheme.IconFont(UiTheme.HomeIconSize), new Rectangle(box.Left, top, box.Width, iconH), c, mid);
                TextRenderer.DrawText(g, Capitalize(FileMissing ? UiText.T("projects.fileMissing") : UiText.T("projects.emptyProject")), UiTheme.BodyFont,
                    new Rectangle(box.Left, top + iconH + gap, box.Width, UiTheme.CardTextLineHeight), c, mid);
            }
            else if (FileMissing)
            {
                var strip = new Rectangle(box.Left, box.Bottom - UiTheme.Space5, box.Width, UiTheme.Space5);
                using (var br = new SolidBrush(UiTheme.WithOpacity(UiTheme.Background, 0.85))) g.FillRectangle(br, strip);
                TextRenderer.DrawText(g, Capitalize(UiText.T("projects.fileMissing")), UiTheme.BodyFont, strip, UiTheme.Danger, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }

        /// <summary>Küçük resmi 16:9'a kırpıp 9×5 piksele indirir: büyütülünce yalnız renk lekeleri kalır (ucuz bulanıklık).</summary>
        private static Bitmap MakeBackdrop(Bitmap src)
        {
            var small = new Bitmap(9, 5);
            using (Graphics g = Graphics.FromImage(small))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                double scale = Math.Max((double)small.Width / src.Width, (double)small.Height / src.Height);
                float w = (float)(src.Width * scale), h = (float)(src.Height * scale);
                g.DrawImage(src, (small.Width - w) / 2f, (small.Height - h) / 2f, w, h);
            }
            return small;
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
            if (disposing) DropThumbCache();
            if (disposing && _backdrop != null) { _backdrop.Dispose(); _backdrop = null; }
            base.Dispose(disposing);
        }
    }
}
