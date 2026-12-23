using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MyProject.Helpers;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using MyProject.UI.Library;
using MyProject.UI.Settings;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Home
{
    /// <summary>Ana ekranın sayfaları.</summary>
    public enum HomePage { Projects, Library, Settings, Account }

    /// <summary>
    /// Girişten sonraki tek pencere (G88): solda dar ray, sağda sayfa. Yönetici ve kullanıcı aynı formu görür; yöneticinin rayında Kullanıcılar ve
    /// İşlem kayıtları da vardır. Sayfalar ilk açılışta kurulur. Form iş mantığı bilmez: sayfa değiştirir, eski pencereleri açar, sürüklenen videoyu sayfaya verir.
    /// Kapanınca (X ya da Çıkış yap) LoginForm oturumu kapatır: eski ana menülerle aynı davranış.
    /// </summary>
    public class HomeForm : Form
    {
        private readonly Panel _rail = new Panel { Dock = DockStyle.Left, Width = UiTheme.HomeRailWidth, Padding = new Padding(UiTheme.Space2) };
        private readonly Panel _content = new Panel { Dock = DockStyle.Fill };
        private readonly HomeDropOverlay _drop = new HomeDropOverlay();
        private readonly Dictionary<HomePage, Control> _pages = new Dictionary<HomePage, Control>();
        private readonly Dictionary<HomePage, HomeRailItem> _items = new Dictionary<HomePage, HomeRailItem>();

        /// <summary>Kullanıcılar satırı (yönetici değilse null).</summary>
        public HomeRailItem UsersItem { get; private set; }
        /// <summary>İşlem kayıtları satırı (yönetici değilse null).</summary>
        public HomeRailItem LogsItem { get; private set; }

        // Pencere açan eylemler; testte sahte verilir
        public Action OpenUsers { get; set; }
        public Action OpenLogs { get; set; }
        public Action OpenChangePassword { get; set; }
        public Func<bool> ConfirmLogout { get; set; }
        /// <summary>Açık editör penceresi var mı (dil iletisi ve kütüphane tazeleme için).</summary>
        public Func<bool> HasOpenEditor { get; set; }

        public HomePage CurrentPage { get; private set; }

        /// <summary>
        /// Girişten sonra açılacak ana pencere. Ayar dosyasında "classicMenu": true ise eski düğmeli menüler açılır
        /// (geri dönüş kapısı; bilerek arayüzde yok, docs\TASARIM.md'de anlatılır).
        /// </summary>
        public static Form CreateMain()
        {
            JToken classic = UserSettings.LoadValue("classicMenu");
            if (classic == null || classic.Type != JTokenType.Boolean || !(bool)classic) return new HomeForm();
            return CurrentSession.IsAdmin ? (Form)new AdminMainForm() : new UserMainForm();
        }

        public HomeForm()
        {
            StartPosition = FormStartPosition.CenterScreen;
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            MinimumSize = new Size(UiTheme.HomeRailWidth + UiTheme.SidePanelWidth * 3, UiTheme.SidePanelWidth * 2);
            Size = new Size(Math.Min(area.Width, UiTheme.SidePanelWidth * 4), Math.Min(area.Height, UiTheme.SidePanelWidth * 5 / 2));

            OpenUsers = () => { using (var f = new UserManagementForm()) f.ShowDialog(this); };
            OpenLogs = () => { using (var f = new AuditLogForm()) f.ShowDialog(this); };
            OpenChangePassword = ShowChangePassword;
            ConfirmLogout = () => MessageHelper.Confirm(UiText.T("home.logoutConfirm"), UiText.T("common.confirmTitle"));
            HasOpenEditor = () => Application.OpenForms.OfType<EditorForm>().Any(f => !f.IsDisposed);

            _rail.BackColor = UiTheme.Surface;
            Controls.Add(_content);
            Controls.Add(_rail);
            Controls.Add(_drop);
            _content.TabIndex = 1;
            _rail.TabIndex = 0;
            UiTheme.Apply(this);
            BuildRail();
            ShowPage(HomePage.Projects);

            AllowDrop = true;
            DragEnter += OnFileDrag;
            DragOver += OnFileDrag;
            DragLeave += (s, e) => _drop.Visible = false;
            DragDrop += OnFileDrop;
        }

        // ---------------------------------------------------------------- Test ve dış kullanım

        public HomeProjectsPage ProjectsPage { get { return (HomeProjectsPage)PageFor(HomePage.Projects); } }
        public LibraryView LibraryPage { get { return (LibraryView)((Panel)PageFor(HomePage.Library)).Controls.OfType<LibraryView>().First(); } }
        public HomeSettingsPage SettingsPage { get { return (HomeSettingsPage)PageFor(HomePage.Settings); } }
        public HomeAccountPage AccountPage { get { return (HomeAccountPage)PageFor(HomePage.Account); } }
        public HomeRailItem ItemFor(HomePage page) { return _items[page]; }
        public IList<HomeRailItem> RailItems { get { return _rail.Controls.OfType<HomeRailItem>().OrderBy(i => i.TabIndex).ToList(); } }
        public Control DropOverlay { get { return _drop; } }

        // ---------------------------------------------------------------- Ray

        private void BuildRail()
        {
            Text = UiText.T("project.appTitle");
            _items.Clear();
            var top = new List<Control>
            {
                new Label { Text = UiText.T("project.appTitle"), Font = UiTheme.BoldFont, Height = UiTheme.HomeActionHeight + UiTheme.Space3, TextAlign = ContentAlignment.MiddleLeft,
                            Padding = new Padding(UiTheme.Space2, 0, 0, 0), AutoEllipsis = true },
                PageItem(HomePage.Projects, IconGlyphs.Folder, UiText.T("menu.projects")),
                PageItem(HomePage.Library, IconGlyphs.Library, UiTerms.LibraryWindow)
            };
            UsersItem = null;
            LogsItem = null;
            if (CurrentSession.IsAdmin)
            {
                top.Add(new Label { Text = UiText.T("home.adminSection"), ForeColor = UiTheme.MutedText, Height = UiTheme.HomeRailItemHeight, TextAlign = ContentAlignment.BottomLeft,
                                    Padding = new Padding(UiTheme.Space3, 0, 0, UiTheme.Space1) });
                UsersItem = new HomeRailItem(IconGlyphs.People, UiText.T("home.users"));
                UsersItem.Click += (s, e) => OpenUsers();
                LogsItem = new HomeRailItem(IconGlyphs.History, UiText.T("home.logs"));
                LogsItem.Click += (s, e) => OpenLogs();
                top.Add(UsersItem);
                top.Add(LogsItem);
            }
            var bottom = new List<Control>
            {
                PageItem(HomePage.Settings, IconGlyphs.Settings, UiText.T("home.settings")),
                PageItem(HomePage.Account, IconGlyphs.Contact, UiText.T("home.account"))
            };

            int tab = 0;
            foreach (Control c in top.Concat(bottom)) c.TabIndex = tab++;
            // Dock: sonra eklenen kenara daha yakın durur → üsttekiler tersten, alttakiler düz sırayla eklenir
            foreach (Control c in Enumerable.Reverse(top)) { c.Dock = DockStyle.Top; _rail.Controls.Add(c); }
            foreach (Control c in bottom) { c.Dock = DockStyle.Bottom; _rail.Controls.Add(c); }
        }

        private HomeRailItem PageItem(HomePage page, string glyph, string text)
        {
            var item = new HomeRailItem(glyph, text);
            item.Click += (s, e) => ShowPage(page);
            _items[page] = item;
            return item;
        }

        // ---------------------------------------------------------------- Sayfalar

        public void ShowPage(HomePage page)
        {
            bool existed = _pages.ContainsKey(page);
            if (!existed && IsHandleCreated) Cursor.Current = Cursors.WaitCursor;
            Control view = PageFor(page);
            CurrentPage = page;
            foreach (var kv in _items) kv.Value.Current = kv.Key == page;
            view.Visible = true;
            view.BringToFront();
            foreach (var kv in _pages) if (kv.Key != page) kv.Value.Visible = false;
            if (page != HomePage.Library) return;
            if (existed) LibraryPage.RefreshLists();
            else if (IsHandleCreated) { view.Update(); LibraryPage.WarmUpOtherTabs(); }
        }

        private Control PageFor(HomePage page)
        {
            Control view;
            if (_pages.TryGetValue(page, out view)) return view;
            switch (page)
            {
                case HomePage.Projects: view = new HomeProjectsPage(); break;
                case HomePage.Library: view = CreateLibraryPage(); break;
                case HomePage.Settings:
                    var settings = new HomeSettingsPage();
                    settings.LanguageRequested += language => BeginInvoke((Action)(() => ChangeLanguage(language)));   // karo kendi olayının içindeyken yok edilmesin
                    view = settings;
                    break;
                default:
                    var account = new HomeAccountPage();
                    account.PasswordButton.Click += (s, e) => OpenChangePassword();
                    account.LogoutButton.Click += (s, e) => { if (ConfirmLogout()) Close(); };
                    view = account;
                    break;
            }
            view.Visible = false;
            _pages[page] = view;
            _content.Controls.Add(view);
            return view;
        }

        /// <summary>Kütüphanem: sayfa başlığı + var olan LibraryView (içi değişmez).</summary>
        private Control CreateLibraryPage()
        {
            var library = new LibraryView();
            library.EditorFactory = () =>
            {
                var editor = new EditorForm();   // kendiliğinden yeni proje oluşturur: kapanınca Projelerim'de görünsün
                editor.FormClosed += (s, e) => { if (!IsDisposed) ProjectsPage.ReloadList(); };
                return editor;
            };
            // LibraryView'ın kendi iç boşluğu (Space3) + sekmelerin odak halkası payı düşülür: sekmeler sayfa başlığıyla aynı hizada başlasın
            int side = UiTheme.HomePagePadding - UiTheme.Space3 - UiTheme.Space2;
            var page = new Panel { Dock = DockStyle.Fill, Padding = new Padding(side, UiTheme.Space5, side, UiTheme.Space2) };
            page.Controls.Add(library);
            page.Controls.Add(new Label { Text = UiTerms.LibraryWindow, Font = UiTheme.PageTitleFont, Dock = DockStyle.Top, Height = UiTheme.HomeActionHeight,
                                          TextAlign = ContentAlignment.TopLeft, Padding = new Padding(UiTheme.HomePagePadding - side - UiTheme.LabelInset - 1, 0, 0, 0) });
            return page;
        }

        /// <summary>Dili değiştirir ve ana ekranı hemen o dille yeniden kurar; Ayarlar sayfasında kalınır.</summary>
        public void ChangeLanguage(UiLanguage language)
        {
            if (IsDisposed || language == UiText.Language) return;
            UiText.SetLanguage(language);
            using (new RedrawPause(this))
            {
                ReleasePages();
                foreach (Control c in _rail.Controls.Cast<Control>().ToList()) c.Dispose();
                BuildRail();
                ShowPage(HomePage.Settings);
            }
            // Açık editörün yazıları eski dilde kalır: yalnız o zaman söylenir
            if (HasOpenEditor()) SettingsPage.Notice = UiText.T("home.languageNotice");
            SettingsPage.LanguageTiles.Focus();
        }

        private void ReleasePages()
        {
            Control library;
            if (_pages.TryGetValue(HomePage.Library, out library)) library.Controls.OfType<LibraryView>().First().Shutdown();
            foreach (Control page in _pages.Values.ToList()) page.Dispose();
            _pages.Clear();
        }

        private void ShowChangePassword()
        {
            if (!CurrentSession.UserId.HasValue) return;
            var user = new Entities.User
            {
                UserId = CurrentSession.UserId.Value,
                Email = CurrentSession.Email,
                FirstName = CurrentSession.FirstName,
                LastName = CurrentSession.LastName
            };
            using (var f = new ChangePasswordForm(user, isFirstLogin: false)) f.ShowDialog(this);
        }

        // ---------------------------------------------------------------- Klavye, sürükle-bırak, yaşam

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.N))
            {
                ShowPage(HomePage.Projects);
                ProjectsPage.NewButton.PerformClick();
                return true;
            }
            if (keyData == (Keys.Control | Keys.F) && CurrentPage == HomePage.Projects) { ProjectsPage.FocusSearch(); return true; }
            if (keyData == (Keys.Control | Keys.F) && CurrentPage == HomePage.Library) { LibraryPage.SearchBox.Focus(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private static string[] FilesOf(IDataObject data)
        {
            return data != null && data.GetDataPresent(DataFormats.FileDrop) ? data.GetData(DataFormats.FileDrop) as string[] : null;
        }

        private void OnFileDrag(object sender, DragEventArgs e)
        {
            bool video = HomeProjectsPage.FirstVideo(FilesOf(e.Data)) != null;
            e.Effect = video ? DragDropEffects.Copy : DragDropEffects.None;
            if (_drop.Visible == video) return;
            _drop.Bounds = _content.Bounds;
            _drop.Visible = video;
            _drop.BringToFront();
        }

        private void OnFileDrop(object sender, DragEventArgs e)
        {
            _drop.Visible = false;
            string path = HomeProjectsPage.FirstVideo(FilesOf(e.Data));
            if (path == null) return;
            // Gezgin, bırakma olayı bitene dek donar: proje oluşturma olaydan sonraya bırakılır
            BeginInvoke((Action)(async () =>
            {
                ShowPage(HomePage.Projects);
                Activate();
                await ProjectsPage.NewFromVideoAsync(path);
            }));
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            // Editörde kaydedilen preset/kombo, ana ekrana dönünce Kütüphanem'de görünsün
            if (CurrentPage == HomePage.Library && _pages.ContainsKey(HomePage.Library) && HasOpenEditor()) LibraryPage.RefreshLists();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            Control library;
            if (_pages.TryGetValue(HomePage.Library, out library)) library.Controls.OfType<LibraryView>().First().Shutdown();
            base.OnFormClosed(e);
        }
    }
}
