using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.Engine;
using MyProject.Entities;
using MyProject.Helpers;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using MyProject.UI.Editor.Project;
using MyProject.UI.Settings;
using MyProject.UI.Theme;

namespace MyProject.UI.Projects
{
    /// <summary>
    /// Projelerim: kullanıcının projeleri küçük resimli kartlar olarak. Tıkla = editör kaldığın yerden açılır; "Yeni proje" ad sormadan
    /// projeyi hemen oluşturur. Tüm kurallar (sahiplik, ad, audit) ProjectService'te; form yalnız çağırır ve sonucu gösterir.
    /// </summary>
    public class ProjectsForm : Form
    {
        private const int SearchDelayMs = 300;

        private readonly ProjectService _service = new ProjectService();
        private readonly RoundInputBox _searchBox = new RoundInputBox { PlaceholderText = "Proje ara…" };
        private readonly RoundButton _newButton = new RoundButton { Text = "Yeni proje", Kind = ButtonKind.Primary };
        private readonly FlowLayoutPanel _flow = new FlowLayoutPanel();
        private readonly Label _emptyLabel = new Label();
        private readonly Label _statusLabel = new Label();
        private readonly ContextMenuStrip _menu = new ContextMenuStrip();
        private readonly Timer _searchTimer = new Timer { Interval = SearchDelayMs };
        private List<UserProject> _items = new List<UserProject>();
        private int _generation;   // her yenilemede artar: eski yüklemelerin küçük resimleri atılır
        private int _selectedId;
        private bool _settingSearch;
        private bool _importChecked;

        /// <summary>Silme sorusu (varsayılan: temalı pencere). Testte değiştirilir.</summary>
        public Func<UserProject, bool, DeleteChoice> AskDelete { get; set; }

        /// <summary>Ad sorusu (başlık, etiket, ilk metin → yeni metin ya da iptal=null). Testte değiştirilir.</summary>
        public Func<string, string, string, string> AskName { get; set; }

        /// <summary>"Yeni proje" penceresi (ad, klasör, tuval); iptal → null. Testte değiştirilir.</summary>
        public Func<NewProjectChoice> AskNewProject { get; set; }

        /// <summary>Editör penceresini kurar. Testte değiştirilir (varsayılan: uygulamanın editörü, kendiliğinden yeni proje AÇMAZ).</summary>
        public Func<EditorForm> EditorFactory { get; set; }

        /// <summary>"Klasörde göster". Testte değiştirilir (gerçek Gezgin açılmasın).</summary>
        public Action<string> RevealInExplorer { get; set; }

        /// <summary>Açılan son editör (yoksa null). Test/tanı için.</summary>
        public EditorForm LastEditor { get; private set; }

        public ProjectsForm()
        {
            Text = "Projelerim";
            UiTheme.Apply(this);
            StartPosition = FormStartPosition.CenterScreen;
            int columns = 4;
            ClientSize = new Size(columns * (UiTheme.ProjectCardWidth + 2 * UiTheme.SmallGap) + 2 * UiTheme.Space3 + UiTheme.ScrollBarAllowance,
                UiTheme.SidePanelWidth * 2);
            MinimumSize = new Size(UiTheme.ProjectCardWidth + 2 * UiTheme.SmallGap + 2 * UiTheme.Space3 + UiTheme.ScrollBarAllowance + 2 * UiTheme.Space4, UiTheme.SidePanelWidth * 2 / 3 * 2);

            AskDelete = (p, exists) => ProjectPrompts.AskDelete(this, p, exists);
            AskName = (title, label, initial) => ProjectPrompts.AskText(this, title, label, initial, ProjectService.MaxNameLength);
            EditorFactory = () => EditorForm.CreateForProject();
            AskNewProject = () => NewProjectDialog.Ask(this, _service);
            RevealInExplorer = path => Reveal(path);

            BuildLayout();
            ThemeToolStripRenderer.Style(_menu);
            _searchTimer.Tick += (s, e) => { _searchTimer.Stop(); ReloadList(); };
            _searchBox.TextChanged += (s, e) =>
            {
                if (_settingSearch) return;
                _searchTimer.Stop();
                _searchTimer.Start();
            };
            _newButton.Click += async (s, e) => await NewProjectAsync();
            Load += (s, e) => { ImportRecentOnce(); ReloadList(); };
            UiTheme.ThemeChanged += OnThemeChanged;
        }

        // ---------- test ve dış kullanım ----------

        public RoundInputBox SearchBox { get { return _searchBox; } }
        public RoundButton NewButton { get { return _newButton; } }
        public ContextMenuStrip Menu { get { return _menu; } }
        public int RowCount { get { return _flow.Controls.Count; } }
        public string StatusText { get { return _statusLabel.Text; } }
        /// <summary>Boş durum yazısı (görünmüyorsa null).</summary>
        public string EmptyText { get { return _emptyLabel.Visible ? _emptyLabel.Text : null; } }

        public IList<ProjectCard> Cards
        {
            get
            {
                var list = new List<ProjectCard>();
                foreach (Control c in _flow.Controls) { var card = c as ProjectCard; if (card != null) list.Add(card); }
                return list;
            }
        }

        // ---------- liste ----------

        /// <summary>Listeyi yeniden okur. search verilirse arama kutusu da o metne ayarlanır.</summary>
        public void ReloadList(string search = null)
        {
            if (search != null)
            {
                _settingSearch = true;
                _searchBox.Text = search;
                _settingSearch = false;
            }
            string filter = (_searchBox.Text ?? string.Empty).Trim();
            List<UserProject> all;
            try { all = _service.ListMine(); }
            catch (Exception ex) { SetStatus("Projeler okunamadı: " + ex.Message); return; }
            _items = filter.Length == 0 ? all : all.Where(p => p.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0).ToList();

            int keep = _selectedId;
            int generation = ++_generation;
            DateTime now = DateTime.Now;
            _flow.SuspendLayout();
            var old = new List<Control>();
            foreach (Control c in _flow.Controls) old.Add(c);
            _flow.Controls.Clear();
            foreach (Control c in old) c.Dispose();

            _selectedId = 0;
            foreach (UserProject p in _items)
            {
                bool missing = !File.Exists(p.FilePath);
                var card = new ProjectCard(p, missing, now);
                card.OpenRequested += async (s, e) => await OpenProjectAsync(((ProjectCard)s).Project);
                card.MenuRequested += (s, pt) => ShowMenu((ProjectCard)s, pt);
                card.KeyDown += OnCardKeyDown;
                _flow.Controls.Add(card);
                LoadThumbnailAsync(card, p, generation);
            }
            _flow.ResumeLayout(true);

            _emptyLabel.Text = filter.Length == 0 ? "Henüz projen yok — Yeni proje ile başla" : "'" + filter + "' ile eşleşen proje yok.";
            _emptyLabel.Visible = _items.Count == 0;
            if (keep != 0) SelectById(keep);
        }

        /// <summary>Küçük resmi arka planda okur (50 proje açılışı bekletmesin); UI iş parçacığında karta verir.</summary>
        private void LoadThumbnailAsync(ProjectCard card, UserProject p, int generation)
        {
            string path = p.ThumbnailPath;
            if (string.IsNullOrEmpty(path)) return;
            Task.Run(() =>
            {
                try
                {
                    if (!File.Exists(path)) return null;
                    byte[] bytes = File.ReadAllBytes(path);
                    using (var ms = new MemoryStream(bytes))
                    using (var img = Image.FromStream(ms))
                        return new Bitmap(img);   // akıştan bağımsız kopya
                }
                catch (Exception) { return null; }
            }).ContinueWith(t =>
            {
                Bitmap bmp = t.IsFaulted ? null : t.Result;
                if (bmp == null) return;
                Action apply = () =>
                {
                    if (IsDisposed || generation != _generation || card.IsDisposed) { bmp.Dispose(); return; }
                    card.SetThumbnail(bmp);
                };
                try
                {
                    if (IsHandleCreated && !IsDisposed) BeginInvoke(apply); else bmp.Dispose();
                }
                catch (InvalidOperationException) { bmp.Dispose(); }
            });
        }

        /// <summary>Küçük resimler yüklendi mi (test beklesin diye): kartların hepsinde, küçük resmi olan projeler için.</summary>
        public bool ThumbnailsLoaded
        {
            get
            {
                foreach (ProjectCard c in Cards)
                    if (!string.IsNullOrEmpty(c.Project.ThumbnailPath) && File.Exists(c.Project.ThumbnailPath) && !c.HasThumbnail) return false;
                return true;
            }
        }

        /// <summary>İlk açılışta bu bilgisayardaki "son projeler"den, bu kullanıcıda olmayan ve diskte duranlar Projelerim'e alınır (tek seferlik, sessiz).</summary>
        private void ImportRecentOnce()
        {
            if (_importChecked || !CurrentSession.UserId.HasValue) return;
            _importChecked = true;
            int userId = CurrentSession.UserId.Value;
            try
            {
                if (UserSettings.HasImportedRecent(userId)) return;
                int added = 0;
                foreach (string path in UserSettings.LoadRecentProjects())
                {
                    if (!File.Exists(path) || !path.EndsWith(ProjectService.ProjectExtension, StringComparison.OrdinalIgnoreCase)) continue;
                    if (_service.GetByPath(path).Data != null) continue;
                    string name = _service.SuggestFreeName(Path.GetFileNameWithoutExtension(path));
                    DataResult<UserProject> created = _service.Create(name, path);
                    if (!created.Success) continue;
                    FillInfoFromFile(created.Data);
                    added++;
                }
                UserSettings.MarkImportedRecent(userId);
                if (added > 0) SetStatus("Son projelerinden " + added + " tanesi Projelerim'e eklendi.");
            }
            catch (Exception ex)
            {
                SetStatus("Son projeler içe alınamadı: " + ex.Message);
            }
        }

        /// <summary>Dosyadan süre ve tuvali okuyup kayda yazar (içe alınan/kopyalanan proje kartı boş görünmesin).</summary>
        private void FillInfoFromFile(UserProject p)
        {
            try
            {
                ProjectLoadResult r = ProjectFile.Load(p.FilePath);
                if (!r.Success) return;
                int? duration = r.Document.Media == null ? (int?)null : (int)Math.Min(int.MaxValue, r.Document.Media.DurationMs);
                _service.UpdateInfo(p.ProjectId, duration, r.Document.Canvas.Width, r.Document.Canvas.Height, null);
            }
            catch (Exception) { }
        }

        // ---------- eylemler ----------

        /// <summary>Yeni proje: küçük pencere (ad, klasör, tuval) → dosya + kayıt oluşur, editör açılır ("Video aç…" boş durumuyla).</summary>
        public async Task<EditorForm> NewProjectAsync()
        {
            NewProjectChoice choice = AskNewProject();
            if (choice == null) return null;   // Vazgeç / Esc
            DataResult<UserProject> created = ProjectCreator.CreateNew(_service, choice.Name, choice.Directory, choice.CanvasIndex);
            if (!created.Success) { SetStatus(created.Message); return null; }
            ReloadList();
            return await OpenProjectAsync(created.Data);
        }

        /// <summary>Projeyi editörde kaldığı yerden açar. Dosya yoksa açılmaz, durum satırı söyler.</summary>
        public async Task<EditorForm> OpenProjectAsync(UserProject project)
        {
            if (project == null) return null;
            if (!File.Exists(project.FilePath))
            {
                SetStatus("'" + project.Name + "' açılamadı: proje dosyası bulunamadı (" + project.FilePath + "). Kaldır ya da Yerini göster'i deneyin.");
                return null;
            }
            EditorForm editor = EditorFactory();
            LastEditor = editor;
            editor.FormClosed += (s, e) => { if (!IsDisposed) ReloadList(); };
            editor.Show();
            bool ok = await editor.Project.OpenPathAsync(project.FilePath, true);
            if (!ok)
            {
                SetStatus("'" + project.Name + "' açılamadı; ayrıntı editörün durum çubuğunda.");
            }
            return editor;
        }

        public Result RenameSelected()
        {
            UserProject p = SelectedProject();
            return p == null ? Result.Fail("Önce bir proje seçin.") : Rename(p);
        }

        public Result Rename(UserProject p)
        {
            string name = AskName("Yeniden adlandır", "Proje adı", p.Name);
            if (name == null) return Result.Fail("Yeniden adlandırma iptal edildi.");
            return ApplyRename(p, name);
        }

        /// <summary>Ad sorulduktan sonraki kısım (test doğrudan çağırır).</summary>
        public Result ApplyRename(UserProject p, string name)
        {
            Result r = _service.Rename(p.ProjectId, name);
            SetStatus(r.Message);
            if (r.Success) { _selectedId = p.ProjectId; ReloadList(); }
            return r;
        }

        /// <summary>"Kopyasını oluştur": dosya (ve küçük resim) kopyalanır, yeni kayıt "Ad (2)" adıyla eklenir.</summary>
        public DataResult<UserProject> Duplicate(UserProject p)
        {
            if (!File.Exists(p.FilePath))
            {
                var fail = DataResult<UserProject>.Fail("Kopyalanamadı: proje dosyası bulunamadı.");
                SetStatus(fail.Message);
                return fail;
            }
            string name = _service.SuggestFreeName(p.Name + " (kopya)");
            string path = ProjectCreator.FreePath(_service, Path.GetDirectoryName(p.FilePath), name);
            try
            {
                File.Copy(p.FilePath, path, false);
                string thumb = ProjectService.ThumbnailPathFor(path);
                if (!string.IsNullOrEmpty(p.ThumbnailPath) && File.Exists(p.ThumbnailPath)) File.Copy(p.ThumbnailPath, thumb, true);
                DataResult<UserProject> created = _service.Create(name, path);
                if (!created.Success)
                {
                    try { File.Delete(path); File.Delete(thumb); } catch (Exception) { }
                    SetStatus(created.Message);
                    return created;
                }
                _service.UpdateInfo(created.Data.ProjectId, p.DurationMs, p.CanvasWidth, p.CanvasHeight, File.Exists(thumb) ? thumb : null);
                SetStatus("Kopyası oluşturuldu: " + name);
                ReloadList();
                return created;
            }
            catch (Exception ex)
            {
                var fail = DataResult<UserProject>.Fail("Kopyalanamadı: " + ex.Message);
                SetStatus(fail.Message);
                return fail;
            }
        }

        public Result DeleteSelected()
        {
            UserProject p = SelectedProject();
            return p == null ? Result.Fail("Önce bir proje seçin.") : Delete(p);
        }

        /// <summary>Onaylı silme: "dosyayı da Geri Dönüşüm Kutusu'na gönder" seçeneğiyle.</summary>
        public Result Delete(UserProject p)
        {
            DeleteChoice choice = AskDelete(p, File.Exists(p.FilePath));
            if (choice == DeleteChoice.Cancel) return Result.Fail("Silme iptal edildi.");
            Result r = _service.Delete(p.ProjectId, choice == DeleteChoice.WithFile);
            SetStatus(r.Message);
            if (_selectedId == p.ProjectId) _selectedId = 0;
            ReloadList();
            return r;
        }

        public void Reveal(UserProject p)
        {
            RevealInExplorer(p.FilePath);
        }

        private static void Reveal(string path)
        {
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (File.Exists(path)) Process.Start("explorer.exe", "/select,\"" + path + "\"");
                else if (Directory.Exists(dir)) Process.Start("explorer.exe", "\"" + dir + "\"");
            }
            catch (Exception) { }
        }

        // ---------- menü ----------

        /// <summary>Kartın menüsünü kurar (test içeriğe bakar) ve gösterir.</summary>
        public void ShowMenu(ProjectCard card, Point screen)
        {
            SelectCard(card);
            BuildMenu(card);
            _menu.Show(screen);
        }

        public void BuildMenu(ProjectCard card)
        {
            UserProject p = card.Project;
            _menu.Items.Clear();
            var open = new ToolStripMenuItem("Aç") { Enabled = !card.FileMissing };
            open.Click += async (s, e) => await OpenProjectAsync(p);
            _menu.Items.Add(open);
            _menu.Items.Add(Item("Yeniden adlandır", () => Rename(p)));
            _menu.Items.Add(new ToolStripMenuItem("Kopyasını oluştur") { Enabled = !card.FileMissing });
            ((ToolStripMenuItem)_menu.Items[_menu.Items.Count - 1]).Click += (s, e) => Duplicate(p);
            _menu.Items.Add(Item(card.FileMissing ? "Yerini göster" : "Klasörde göster", () => Reveal(p)));
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(Item(card.FileMissing ? "Listeden kaldır" : "Sil…", () => Delete(p)));
        }

        private static ToolStripMenuItem Item(string text, Action action)
        {
            var item = new ToolStripMenuItem(text);
            item.Click += (s, e) => action();
            return item;
        }

        // ---------- yerleşim ----------

        private void BuildLayout()
        {
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(UiTheme.Space3) };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.ControlHeight + UiTheme.Space3));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.ControlHeight));

            // Üst şerit: Yeni proje (ekrandaki TEK birincil düğme) + arama
            var top = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
            _newButton.Width = UiTheme.ButtonWidth + UiTheme.Space4;
            _newButton.Height = UiTheme.ControlHeight;
            _newButton.Margin = new Padding(0, 0, UiTheme.Space3, 0);
            _newButton.AccessibleName = "Yeni proje";
            _searchBox.Width = UiTheme.LabelWidth * 2;
            _searchBox.AccessibleName = "Proje ara";
            top.Controls.Add(_newButton);
            top.Controls.Add(_searchBox);
            root.Controls.Add(top, 0, 0);

            _flow.Dock = DockStyle.Fill;
            _flow.AutoScroll = true;
            _flow.WrapContents = true;
            _flow.FlowDirection = FlowDirection.LeftToRight;

            _emptyLabel.Dock = DockStyle.Top;
            _emptyLabel.Height = UiTheme.ControlHeight * 2;
            _emptyLabel.TextAlign = ContentAlignment.MiddleLeft;
            _emptyLabel.ForeColor = UiTheme.MutedText;
            _emptyLabel.Visible = false;

            var host = new Panel { Dock = DockStyle.Fill };
            host.Controls.Add(_flow);
            host.Controls.Add(_emptyLabel);
            root.Controls.Add(host, 0, 1);

            _statusLabel.Dock = DockStyle.Fill;
            _statusLabel.ForeColor = UiTheme.MutedText;
            _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
            _statusLabel.AutoEllipsis = true;
            root.Controls.Add(_statusLabel, 0, 2);

            Controls.Add(root);
        }

        private void OnThemeChanged(object sender, EventArgs e)
        {
            if (IsDisposed) return;
            _emptyLabel.ForeColor = UiTheme.MutedText;
            _statusLabel.ForeColor = UiTheme.MutedText;
            foreach (ProjectCard c in Cards) c.Invalidate();
        }

        // ---------- seçim ve klavye ----------

        private void SelectCard(ProjectCard card)
        {
            foreach (ProjectCard c in Cards) c.Selected = ReferenceEquals(c, card);
            _selectedId = card != null ? card.ProjectId : 0;
        }

        private void SelectById(int id)
        {
            foreach (ProjectCard c in Cards) if (c.ProjectId == id) { SelectCard(c); return; }
        }

        private UserProject SelectedProject()
        {
            foreach (UserProject p in _items) if (p.ProjectId == _selectedId) return p;
            return null;
        }

        private async void OnCardKeyDown(object sender, KeyEventArgs e)
        {
            var card = (ProjectCard)sender;
            SelectCard(card);
            switch (e.KeyCode)
            {
                case Keys.Enter: e.Handled = true; await OpenProjectAsync(card.Project); break;
                case Keys.F2: e.Handled = true; Rename(card.Project); break;
                case Keys.Delete: e.Handled = true; Delete(card.Project); break;
            }
        }

        private void SetStatus(string text)
        {
            _statusLabel.Text = text ?? string.Empty;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                UiTheme.ThemeChanged -= OnThemeChanged;
                _searchTimer.Dispose();
                _menu.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
