using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.Entities;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using MyProject.UI.Projects;
using MyProject.UI.Theme;

namespace MyProject.UI.Home
{
    /// <summary>
    /// Ana ekranın Projelerim sayfası (G88): üstte "Kaldığın yerden devam et" kartı + "Yeni proje" kartı, altında son projeler ızgarası ve arama.
    /// Hiç proje yoksa ortada davet. İş kuralları ve proje eylemleri ProjectsView'dadır; bu sınıf yalnız yerleşimi ve videodan yeni projeyi bilir.
    /// </summary>
    public class HomeProjectsPage : ProjectsView
    {
        private sealed class ScrollArea : SmoothScrollPanel
        {
            /// <summary>Kartları yerleştirir; kaydırma çubukları hesaplanmadan ÖNCE çalışır (yoksa pencere daralınca eski genişlikteki kartlar yatay çubuk çıkarır).</summary>
            public Action Arrange { get; set; }

            protected override void OnLayout(LayoutEventArgs levent)
            {
                if (Arrange != null) Arrange();
                base.OnLayout(levent);
            }

            // Odak değişince WinForms odaklanan kontrolü görünür kılmak için kaydırır; zaten görünen kartta sayfa oynamasın
            protected override Point ScrollToControl(Control activeControl)
            {
                Rectangle r = RectangleToClient(activeControl.Parent.RectangleToScreen(activeControl.Bounds));
                return r.Top >= 0 && r.Bottom <= ClientSize.Height ? DisplayRectangle.Location : base.ScrollToControl(activeControl);
            }
        }

        private static readonly string[] VideoExtensions = { ".mp4", ".mov", ".mkv", ".avi", ".webm" };

        // Karo sırası (otomatik · dikey · yatay · kare) → ProjectCreator.CanvasLabels dizini
        private static readonly int[] TileToCanvas = { 0, 2, 1, 3 };

        private readonly ScrollArea _scroll = new ScrollArea { Dock = DockStyle.Fill };
        private readonly Label _title = new Label { AutoSize = true, Font = UiTheme.PageTitleFont };
        private readonly HomeCard _newCard = new HomeCard();
        private readonly Label _newTitle = new Label { AutoSize = true, Font = UiTheme.TitleFont };
        private readonly Label _dropHint = new Label { AutoSize = false, TextAlign = ContentAlignment.MiddleCenter, AutoEllipsis = true };
        private readonly OptionTiles _ratio = new OptionTiles(PaintRatio);
        private readonly RoundButton _videoButton = new RoundButton { Kind = ButtonKind.Secondary, LeadingGlyph = IconGlyphs.Film };
        private readonly Label _sectionTitle = new Label { AutoSize = true, Font = UiTheme.TitleFont };
        private readonly Panel _empty = new Panel();
        private readonly HomeBadge _emptyIcon = new HomeBadge { IsGlyph = true, Text = IconGlyphs.Film };
        private readonly Label _emptyTitle = new Label { AutoSize = false, TextAlign = ContentAlignment.MiddleCenter, Font = UiTheme.PageTitleFont };
        private readonly Label _emptyText = new Label { AutoSize = false, TextAlign = ContentAlignment.TopCenter };
        private readonly ToolTip _tip = new ToolTip();
        private readonly Timer _batch = new Timer { Interval = 15 };
        private readonly List<ProjectCard> _grid = new List<ProjectCard>();
        private readonly Queue<UserProject> _pending = new Queue<UserProject>();
        private ProjectCard _hero;
        private int _gridTotal;
        private bool _arranging;
        private bool _creating;

        /// <summary>"Video seç" dosya penceresi: seçilen yol ya da null. Testte değiştirilir.</summary>
        public Func<string> PickVideo { get; set; }

        public HomeProjectsPage()
        {
            PickVideo = ShowVideoPicker;
            _videoButton.Click += async (s, e) =>
            {
                string path = PickVideo();
                if (path != null) await NewFromVideoAsync(path);
            };
            _batch.Tick += (s, e) => CreateNextBatch();
            _searchBox.KeyDown += (s, e) =>
            {
                if (e.KeyCode != Keys.Escape || _searchBox.Text.Length == 0) return;
                e.Handled = e.SuppressKeyPress = true;   // Esc aramayı temizler
                ReloadList(string.Empty);
            };
        }

        // ---------------------------------------------------------------- Test ve dış kullanım

        public ProjectCard Hero { get { return _hero; } }
        public OptionTiles RatioTiles { get { return _ratio; } }
        public RoundButton VideoButton { get { return _videoButton; } }
        public Panel EmptyPanel { get { return _empty; } }
        public ScrollableControl ScrollPanel { get { return _scroll; } }
        /// <summary>Bütün kartlar kuruldu mu (ekran dışındakiler sonradan, gruplar halinde kurulur).</summary>
        public bool AllCardsCreated { get { return _pending.Count == 0; } }
        public IList<ProjectCard> GridCards { get { return _grid.ToList(); } }

        public override int RowCount { get { return _gridTotal + (_hero != null ? 1 : 0); } }

        public override IList<ProjectCard> Cards
        {
            get
            {
                var list = new List<ProjectCard>();
                if (_hero != null) list.Add(_hero);
                list.AddRange(_grid);
                return list;
            }
        }

        protected override int NewCanvasIndex { get { return TileToCanvas[_ratio.SelectedIndex]; } }
        protected override Size ThumbnailLimit { get { return new Size(UiTheme.PreviewThumbWidth, UiTheme.PreviewThumbHeight); } }

        // ---------------------------------------------------------------- Kurulum (taban kurucusu çağırır)

        protected override void BuildLayout()
        {
            _title.Text = UiText.T("menu.projects");
            _newTitle.Text = UiText.T("home.startFresh");
            _dropHint.Text = UiText.T("home.dropHint");
            _dropHint.ForeColor = UiTheme.MutedText;
            _emptyTitle.Text = UiText.T("home.emptyTitle");
            _emptyText.Text = UiText.T("home.emptyText");
            _emptyText.ForeColor = UiTheme.MutedText;

            _ratio.AccessibleName = UiText.T("home.ratio");
            _ratio.Add(UiText.T("home.ratioAuto"), UiText.T("home.ratioAutoTip"));
            _ratio.Add("9:16", UiText.T("home.ratioTallTip"));
            _ratio.Add("16:9", UiText.T("home.ratioWideTip"));
            _ratio.Add("1:1", UiText.T("home.ratioSquareTip"));

            _newButton.LeadingGlyph = IconGlyphs.Add;
            _newButton.AccessibleName = UiText.T("projects.newProject");
            _newButton.Font = UiTheme.BoldFont;
            _tip.SetToolTip(_newButton, UiText.T("home.newTip"));
            _videoButton.Text = UiText.T("home.pickVideo");
            _videoButton.AccessibleName = _videoButton.Text;
            _tip.SetToolTip(_videoButton, UiText.T("home.pickVideoTip"));
            _searchBox.AccessibleName = UiText.T("projects.searchName");
            _searchBox.Width = UiTheme.SidePanelWidth - UiTheme.Space5 * 2;
            _emptyLabel.AutoSize = false;
            _emptyLabel.TextAlign = ContentAlignment.MiddleCenter;
            _emptyLabel.ForeColor = UiTheme.MutedText;
            _emptyLabel.Visible = false;

            _newCard.Controls.AddRange(new Control[] { _newTitle, _ratio, _newButton, _videoButton, _dropHint });
            _empty.Controls.AddRange(new Control[] { _emptyIcon, _emptyTitle, _emptyText });
            _empty.Visible = false;

            // Tab sırası: devam kartı → oran → Yeni proje → Video seç → arama → kartlar
            _newCard.TabIndex = 1; _ratio.TabIndex = 0; _newButton.TabIndex = 1; _videoButton.TabIndex = 2;
            _empty.TabIndex = 1; _searchBox.TabIndex = 3;

            _scroll.Controls.AddRange(new Control[] { _title, _newCard, _sectionTitle, _searchBox, _emptyLabel, _empty });
            _scroll.Arrange = Arrange;

            _statusLabel.Dock = DockStyle.Bottom;
            _statusLabel.Height = UiTheme.ControlHeight;
            _statusLabel.Padding = new Padding(UiTheme.HomePagePadding, 0, UiTheme.HomePagePadding, 0);
            _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
            _statusLabel.AutoEllipsis = true;
            _statusLabel.ForeColor = UiTheme.MutedText;
            _statusLabel.Visible = false;
            Controls.Add(_scroll);
            Controls.Add(_statusLabel);
        }

        protected override void SetStatus(string text)
        {
            base.SetStatus(text);
            _statusLabel.Visible = !string.IsNullOrEmpty(text);   // söyleyecek sözü yoksa yer kaplamaz
        }

        /// <summary>PageUp/PageDown sayfa sayfa, Home/End başa/sona kaydırır (metin kutusundayken Home/End imlecindir).</summary>
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (_scroll.VerticalScroll.Visible)
            {
                int at = -_scroll.AutoScrollPosition.Y, view = Math.Max(UiTheme.HomeActionHeight, _scroll.ClientSize.Height - 2 * UiTheme.HomeActionHeight);
                bool typing = _searchBox.InnerTextBox.Focused;
                if (keyData == Keys.PageDown) { _scroll.ScrollTo(at + view); return true; }
                if (keyData == Keys.PageUp) { _scroll.ScrollTo(at - view); return true; }
                if (keyData == Keys.Home && !typing) { _scroll.ScrollTo(0); return true; }
                if (keyData == Keys.End && !typing) { _scroll.ScrollTo(_scroll.DisplayRectangle.Height); return true; }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        /// <summary>Aramaya odaklanır (Ctrl+F). Arama görünmüyorsa bir şey yapmaz.</summary>
        public void FocusSearch() { if (_searchBox.Visible) { _searchBox.Focus(); _searchBox.SelectAll(); } }

        // ---------------------------------------------------------------- Kartlar

        protected override void ShowItems(List<UserProject> items, List<UserProject> all, string filter)
        {
            _batch.Stop();
            _pending.Clear();
            Point keep = _scroll.AutoScrollPosition;
            using (new RedrawPause(_scroll))
            {
                _scroll.SuspendLayout();
                foreach (ProjectCard c in Cards) { _scroll.Controls.Remove(c); c.Dispose(); }
                _grid.Clear();
                _hero = null;

                DateTime now = DateTime.Now;
                bool any = all.Count > 0;
                UserProject latest = PickLatest(all, p => File.Exists(p.FilePath));
                if (latest != null)
                {
                    _hero = CreateCard(latest, ProjectCardStyle.Hero, now);
                    _hero.TabIndex = 0;
                    _scroll.Controls.Add(_hero);
                }
                // Arama yokken üstteki proje ızgarada yinelenmez; arama varken eşleşenlerin hepsi ızgarada
                List<UserProject> rest = filter.Length == 0 ? items.Where(p => p != latest).ToList() : items;
                _gridTotal = rest.Count;
                foreach (UserProject p in rest) _pending.Enqueue(p);

                Control host = any ? (Control)_newCard : _empty;
                if (_newButton.Parent != host) { host.Controls.Add(_newButton); host.Controls.Add(_videoButton); }
                _title.Visible = any;
                _newCard.Visible = any;
                _empty.Visible = !any;
                bool section = all.Count > 1 || filter.Length > 0;
                _sectionTitle.Visible = section;
                _searchBox.Visible = section;
                _sectionTitle.Text = filter.Length == 0 ? UiText.T("home.recent") : UiText.F("home.results", rest.Count);
                _emptyLabel.Text = UiText.F("projects.noMatch", filter);
                _emptyLabel.Visible = filter.Length > 0 && rest.Count == 0;

                int columns, cardWidth;
                GridMetrics(out columns, out cardWidth);
                int rows = Math.Max(1, _scroll.ClientSize.Height / (ProjectCard.GridHeight(cardWidth) + UiTheme.Space4) + 1);
                CreateCards(Math.Max(UiTheme.HomeCardBatch, rows * columns), now);
                _scroll.ResumeLayout(false);
                Arrange();
                _scroll.AutoScrollPosition = new Point(0, -keep.Y);
            }
            if (_pending.Count > 0) _batch.Start();
        }

        /// <summary>
        /// "Kaldığın yer": dosyası yerinde duran en yeni VİDEOLU proje (denemelik açılan boş proje, asıl çalışılan projenin önüne geçmesin).
        /// Hiç videolu yoksa dosyası duran en yeni proje; o da yoksa en yenisi. all en yeniden eskiye sıralıdır.
        /// </summary>
        internal static UserProject PickLatest(IList<UserProject> all, Func<UserProject, bool> exists)
        {
            return all.FirstOrDefault(p => p.DurationMs.HasValue && exists(p)) ?? all.FirstOrDefault(exists) ?? all.FirstOrDefault();
        }

        private void CreateNextBatch()
        {
            if (IsDisposed) return;
            CreateCards(UiTheme.HomeCardBatch, DateTime.Now);
            Arrange();
            if (_pending.Count == 0) _batch.Stop();
        }

        private void CreateCards(int count, DateTime now)
        {
            var cards = new List<Control>();
            while (count-- > 0 && _pending.Count > 0)
            {
                ProjectCard card = CreateCard(_pending.Dequeue(), ProjectCardStyle.Grid, now);
                card.TabIndex = 10 + _grid.Count;
                card.Location = new Point(0, -UiTheme.SidePanelWidth * 2);   // yeri Arrange'da; o ana dek köşede görünmesin
                _grid.Add(card);
                cards.Add(card);
            }
            _scroll.Controls.AddRange(cards.ToArray());
        }

        // ---------------------------------------------------------------- Yerleşim

        private int PageWidth { get { return Math.Max(UiTheme.HomeCardMinWidth, _scroll.Width - 2 * UiTheme.HomePagePadding); } }

        private void GridMetrics(out int columns, out int cardWidth)
        {
            int gap = UiTheme.Space4;
            columns = Math.Max(1, (PageWidth + gap) / (UiTheme.HomeCardMinWidth + gap));
            cardWidth = (PageWidth - (columns - 1) * gap) / columns;
        }

        private void Arrange()
        {
            if (_arranging || _scroll.Width <= 0) return;
            _arranging = true;
            try
            {
                int pad = UiTheme.HomePagePadding, w = PageWidth, dy = _scroll.AutoScrollPosition.Y;
                if (_empty.Visible) { ArrangeEmpty(); _scroll.AutoScrollMinSize = Size.Empty; return; }

                int y = UiTheme.Space5;
                _title.Location = new Point(pad - UiTheme.LabelInset, y + dy);
                y += UiTheme.HomeActionHeight + UiTheme.Space3;

                // Geniş ve yüksek pencerede üst kartlar da büyür: 1920'de devam kartının sağı boş bir şerit olarak kalmasın
                int newW = Math.Max(UiTheme.HomeNewCardWidth, Math.Min(UiTheme.HomeNewCardMaxWidth, (int)(w * UiTheme.HomeNewCardShare)));
                int topH = Math.Max(UiTheme.HomeTopCardHeight, Math.Min(UiTheme.HomeTopCardMaxHeight, _scroll.Height * 3 / 10));
                int heroW = w - newW - UiTheme.Space4;
                if (_hero != null) _hero.SetBounds(pad, y + dy, heroW, topH);
                _newCard.SetBounds(pad + heroW + UiTheme.Space4, y + dy, newW, topH);
                ArrangeNewCard();
                y += topH + UiTheme.Space5;

                if (_sectionTitle.Visible || _searchBox.Visible)
                {
                    _sectionTitle.Location = new Point(pad - UiTheme.LabelInset, y + dy + (UiTheme.ControlHeight - _sectionTitle.Height) / 2);
                    _searchBox.SetBounds(pad + w - _searchBox.Width, y + dy, _searchBox.Width, UiTheme.ControlHeight);
                    y += UiTheme.ControlHeight + UiTheme.Space3;
                }
                _emptyLabel.SetBounds(pad, y + dy, w, UiTheme.ControlHeight * 3);

                int columns, cardW;
                GridMetrics(out columns, out cardW);
                int cardH = ProjectCard.GridHeight(cardW), gap = UiTheme.Space4;
                for (int i = 0; i < _grid.Count; i++)
                {
                    // Bölmeden artan pikseller sütunlara dağılır: ızgaranın sağ kenarı üst kartlarla aynı hizada bitsin
                    int c = i % columns, left = (w + gap) * c / columns, right = (w + gap) * (c + 1) / columns - gap;
                    _grid[i].SetBounds(pad + left, y + dy + (i / columns) * (cardH + gap), right - left, cardH);
                }
                int rows = (_gridTotal + columns - 1) / columns;
                int bottom = y + rows * (cardH + gap) + (rows > 0 ? UiTheme.Space2 : 0);
                if (_emptyLabel.Visible) bottom = y + UiTheme.ControlHeight * 3;
                _scroll.AutoScrollMinSize = new Size(0, bottom);
                _scroll.VerticalScroll.SmallChange = UiTheme.HomeActionHeight;
            }
            finally { _arranging = false; }
        }

        private void ArrangeNewCard()
        {
            int pad = UiTheme.Space4, w = _newCard.Width - 2 * pad, ring = UiTheme.FocusRingWidth + UiTheme.FocusRingGap;
            _newTitle.Location = new Point(pad - UiTheme.LabelInset, UiTheme.Space3);
            int y = UiTheme.Space3 + UiTheme.TitleFont.Height + UiTheme.Space1;
            _ratio.SetBounds(pad - ring, y, w + 2 * ring, UiTheme.HomeTileHeight + 2 * ring - UiTheme.Space1 + (_newCard.Height - UiTheme.HomeTopCardHeight));
            y = _ratio.Bottom + UiTheme.Space1;
            // Düğmeler yazılarına göre bölünür: "Video seç" yazısı kadar, kalan yer birincilin
            int second = Math.Max(w * 2 / 5, NeededWidth(_videoButton));
            _newButton.SetBounds(pad - UiTheme.FocusRingWidth, y, w - second - UiTheme.Space2 + UiTheme.FocusRingWidth, UiTheme.HomeActionHeight);
            _videoButton.SetBounds(pad + w - second, y, second + UiTheme.FocusRingWidth, UiTheme.HomeActionHeight);
            _dropHint.SetBounds(pad, _newButton.Bottom + UiTheme.Space1, w, _newCard.Height - _newButton.Bottom - UiTheme.Space1 - UiTheme.Space2);
        }

        private void ArrangeEmpty()
        {
            Size area = _scroll.ClientSize;
            int w = Math.Min(UiTheme.HomeFormWidth, area.Width - 2 * UiTheme.HomePagePadding);
            int titleH = UiTheme.PageTitleFont.Height, textH = 2 * UiTheme.CardTextLineHeight;
            int h = UiTheme.HomeAvatarSize + UiTheme.Space5 + titleH + UiTheme.Space2 + textH + UiTheme.Space5 + UiTheme.HomeActionHeight;
            _empty.SetBounds((area.Width - w) / 2, Math.Max(UiTheme.Space5, (area.Height - h) * 2 / 5), w, h);   // göz merkezi ortanın biraz üstü
            _emptyIcon.Location = new Point((w - _emptyIcon.Width) / 2, 0);
            int y = _emptyIcon.Bottom + UiTheme.Space5;
            _emptyTitle.SetBounds(0, y, w, titleH);
            _emptyText.SetBounds(0, _emptyTitle.Bottom + UiTheme.Space2, w, textH);
            int first = Math.Max(UiTheme.LabelWidth + UiTheme.Space4, NeededWidth(_newButton)), second = Math.Max(UiTheme.LabelWidth, NeededWidth(_videoButton));
            int x = (w - first - second - UiTheme.Space2) / 2;
            y = _emptyText.Bottom + UiTheme.Space5;
            _newButton.SetBounds(x, y, first, UiTheme.HomeActionHeight);
            _videoButton.SetBounds(x + first + UiTheme.Space2, y, second, UiTheme.HomeActionHeight);
        }

        private static int NeededWidth(RoundButton b)
        {
            return TextRenderer.MeasureText(b.Text, b.Font).Width + UiTheme.Space4 + UiTheme.IconGap + 2 * UiTheme.Space4;
        }

        /// <summary>Oran karosunun çizimi: çerçevenin kendisi o oranda; otomatikte kesikli kenar.</summary>
        private static void PaintRatio(Graphics g, int index, Rectangle area, Color color)
        {
            // Hepsi aynı kareye sığdırılır (uzun kenar eşit), karo büyüse de simge HomeRatioIconSize'ı aşmaz: dördü aynı ağırlıkta görünür
            int side = Math.Min(UiTheme.HomeRatioIconSize, Math.Min(area.Width, area.Height - UiTheme.Space1));
            double ratio = index == 1 ? 9.0 / 16 : index == 2 ? 16.0 / 9 : index == 3 ? 1.0 : 4.0 / 3;
            if (index == 3) side = side * 17 / 20;   // karenin alanı büyük: biraz küçültülür
            int w = ratio >= 1 ? side : (int)Math.Round(side * ratio), h = ratio >= 1 ? (int)Math.Round(side / ratio) : side;
            var r = new RectangleF(area.Left + (area.Width - w) / 2f, area.Top + (area.Height - h) / 2f, w, h);
            using (var path = RoundRect.Path(r, UiTheme.Space1))
            using (var pen = new Pen(color, UiTheme.InputFocusBorderWidth))
            {
                if (index == 0) pen.DashStyle = System.Drawing.Drawing2D.DashStyle.Dash;
                g.DrawPath(pen, path);
            }
        }

        // ---------------------------------------------------------------- Videodan yeni proje

        private string ShowVideoPicker()
        {
            using (var dlg = new OpenFileDialog { Title = UiText.T("home.pickVideoTitle"), Filter = UiText.T("editor.videoFilter") })
                return dlg.ShowDialog(FindForm()) == DialogResult.OK ? dlg.FileName : null;
        }

        /// <summary>Sürüklenen dosyalardan ilk video; yoksa null.</summary>
        public static string FirstVideo(IEnumerable<string> files)
        {
            return files == null ? null : files.FirstOrDefault(f => VideoExtensions.Contains((Path.GetExtension(f) ?? string.Empty).ToLowerInvariant()));
        }

        /// <summary>O videoyla yeni proje: ad videonun adından, oran seçili karodan; sorulmaz. Editör açılır ve videoyu yükler.</summary>
        public async Task<EditorForm> NewFromVideoAsync(string path)
        {
            if (_creating) return null;
            if (!File.Exists(path) || FirstVideo(new[] { path }) == null)
            {
                SetStatus(UiText.F("home.notVideo", Path.GetFileName(path), string.Join(", ", VideoExtensions)));
                return null;
            }
            _creating = true;
            try
            {
                string name = Path.GetFileNameWithoutExtension(path).Trim();
                int max = ProjectService.MaxNameLength - UiTheme.Space2;   // " (12)" ekine yer kalsın
                if (name.Length > max) name = name.Substring(0, max);
                if (name.Length == 0) name = ProjectCreator.AutoName(DateTime.Now);
                DataResult<UserProject> made = ProjectCreator.CreateNew(_service, _service.SuggestFreeName(name), ProjectCreator.DefaultDirectory(), NewCanvasIndex);
                if (!made.Success) { SetStatus(made.Message); return null; }
                SetStatus(null);
                ReloadList();
                EditorForm editor = await OpenProjectAsync(made.Data);
                if (editor != null && !editor.IsDisposed) await editor.OpenVideoAsync(path);   // hata fırlatmaz: editörün durum çubuğuna yazar
                return editor;
            }
            finally { _creating = false; }
        }

        protected override void OnThemeChanged(object sender, EventArgs e)
        {
            if (!IsDisposed) Invalidate(true);   // soluk etiketlerin rolünü ThemeApplier korur
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _batch.Dispose(); _tip.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
