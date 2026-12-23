using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.DAL;
using MyProject.Engine;
using MyProject.Entities;
using MyProject.Helpers;
using MyProject.UI;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using MyProject.UI.Editor.Project;
using MyProject.UI.Home;
using MyProject.UI.Library;
using MyProject.UI.Projects;
using MyProject.UI.Settings;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace HomeUiSandbox
{
    /// <summary>
    /// G88: yeni ana ekran (HomeForm). Gerçek veritabanı (test kullanıcısı; projeleri baştan ve sondan silinir), gerçek editör.
    /// Tıklar pencereye fare mesajı olarak gider (WM_LBUTTONDOWN/UP), PerformClick değil. Pencereler ekran dışında durur; fiziksel imleç oynamaz.
    /// Argüman (elle): bölüm adı ("shots [klasör]", "video", "speed"…) yalnız o bölümü koşar.
    /// </summary>
    internal static partial class Program
    {
        private const string Email = "homeui.sandbox@example.com";
        private static readonly Point Off = new Point(-32000, -32000);
        private static readonly Point OffEditor = new Point(-28000, -32000);

        private static string _dir;
        private static int _uid;
        private static int _total, _failed;
        private static ProjectService _service;

        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

        private static void Check(string name, bool ok, string detail = null)
        {
            _total++;
            if (!ok) _failed++;
            Console.WriteLine((ok ? "GEÇTİ  " : "KALDI  ") + name + (!ok && detail != null ? "\n         -> " + detail : ""));
        }

        private static void Section(string text) { Console.WriteLine(); Console.WriteLine("--- " + text); }

        [STAThread]
        private static int Main(string[] args)
        {
            PowerThrottling.DisableForCurrentProcess();
            Console.OutputEncoding = new UTF8Encoding(false);
            Console.InputEncoding = new UTF8Encoding(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => { Console.WriteLine("KALDI  işlenmemiş istisna: " + e.ExceptionObject); Environment.Exit(1); };
            Application.EnableVisualStyles();

            // Gerçek kullanıcı dosyalarına dokunma
            _dir = Path.Combine(Path.GetTempPath(), "HomeUiSandbox");
            Directory.CreateDirectory(_dir);
            UserSettings.PathOverride = Path.Combine(_dir, "settings.json");
            ShortcutMap.SettingsPathOverride = Path.Combine(_dir, "shortcuts.json");
            ProjectController.AutosaveDirectoryOverride = Path.Combine(_dir, "autosave");
            MediaImporter.CacheDirectory = Path.Combine(_dir, "cache");
            EditorForm.PreviewBackend = MyProject.Engine.Render.RenderBackend.Cpu;

            try { DbConnectionFactory.ExecuteScalar("SELECT 1;"); }
            catch (Exception ex) { Console.WriteLine("KALDI  SQL Server'a bağlanılamadı (localhost): " + ex.Message); return 1; }

            try
            {
                _uid = EnsureUser();
                _service = new ProjectService();
                new EffectLibraryService().SyncBuiltIns();
                StartWatchdog();
                var parts = new List<KeyValuePair<string, Action>>();
                Action<string, Action> add = (n, a) => parts.Add(new KeyValuePair<string, Action>(n, a));
                add("shots", () => Shots(args.Length > 1 ? args[1] : Path.Combine(_dir, "png")));
                add("shell", TestShell);
                add("open", TestOpenAndReturn);
                add("new", TestNewProject);
                add("video", TestVideo);
                add("search", TestSearchAndStates);
                add("library", TestLibrary);
                add("combos", TestCombos);   // G89 (Program.G89.cs)
                add("comboscroll", TestComboScroll);
                add("settings", TestSettings);
                add("account", TestAccountAndAdmin);
                add("keyboard", TestKeyboard);
                add("classic", TestClassicMenu);
                add("english", TestEnglish);   // G93
                add("clip", TestClipping);
                add("speed", TestSpeed);
                add("scroll", TestScroll);
                RunInMessageLoop(() =>
                {
                    foreach (var p in parts.Where(x => args.Length == 0 || args[0] == x.Key))
                    {
                        var sw = Stopwatch.StartNew();
                        p.Value();
                        Console.WriteLine("   (" + p.Key + ": " + (sw.ElapsedMilliseconds / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " sn)");
                    }
                });
            }
            catch (Exception ex) { _failed++; Console.WriteLine("KALDI  Beklenmeyen istisna: " + ex); }
            finally
            {
                try { Reset(); CurrentSession.Clear(); ProjectCreator.DirectoryOverride = null; }
                catch (Exception ex) { _failed++; Console.WriteLine("KALDI  Temizlik: " + ex.Message); }
            }

            Console.WriteLine();
            if (_failed == 0) { Console.WriteLine("TÜM KONTROLLER GEÇTİ (" + _total + ")"); return 0; }
            Console.WriteLine(_failed + " kontrol KALDI (" + _total + " içinden)");
            return 1;
        }

        /// <summary>
        /// Testler gerçek uygulamadaki gibi Application.Run içinde koşar. Dış döngü yokken Application.DoEvents, WinForms'un eşzamanlama
        /// bağlamını kaldırır: sonraki await'ler havuz iş parçacığında sürer, orada kontrol kurulur ve ana iş parçacığı kilitlenir (yaşandı).
        /// </summary>
        private static void RunInMessageLoop(Action body)
        {
            Exception error = null;
            using (var loop = new ApplicationContext())
            using (var start = new System.Windows.Forms.Timer { Interval = 1 })
            {
                start.Tick += (s, e) =>
                {
                    start.Stop();
                    try { body(); } catch (Exception ex) { error = ex; }
                    loop.ExitThread();
                };
                start.Start();
                Application.Run(loop);
            }
            if (error != null) throw new InvalidOperationException("test bölümü yarıda kaldı", error);
        }

        /// <summary>40 sn hiç kontrol bitmezse ana iş parçacığının nerede takıldığını yazar ve KALDI ile çıkar (check.ps1 sonsuza dek beklemesin).</summary>
        private static void StartWatchdog()
        {
            Thread main = Thread.CurrentThread;
            new Thread(() =>
            {
                int last = -1, still = 0;
                while (true)
                {
                    Thread.Sleep(1000);
                    still = _total == last ? still + 1 : 0;
                    last = _total;
                    if (still < 40) continue;
#pragma warning disable 618
                    main.Suspend();
                    string stack;
                    try { stack = new StackTrace(main, false).ToString(); } finally { main.Resume(); }
#pragma warning restore 618
                    Console.WriteLine("KALDI  40 sn ilerleme yok; ana iş parçacığı:\n" + stack);
                    Environment.Exit(1);
                }
            }) { IsBackground = true }.Start();
        }

        // ================================================================ Hazırlık

        private static int EnsureUser()
        {
            var email = new Func<SqlParameter[]>(() => new[] { new SqlParameter("@E", Email) });
            object id = DbConnectionFactory.ExecuteScalar("SELECT UserId FROM Users WHERE Email = @E;", email());
            if (id != null) return Convert.ToInt32(id);
            // IsActive = 0: bu hesapla giriş yapılamaz
            DbConnectionFactory.ExecuteNonQuery(@"
                INSERT INTO Users (Email, FirstName, LastName, BirthDate, PasswordHash, PasswordSalt, PasswordIterations, RoleId, IsActive, MustChangePassword, CreatedAt)
                SELECT @E, N'Deniz', N'Yıldız', NULL, @H, @H, 100000, RoleId, 0, 1, SYSDATETIME() FROM Roles WHERE RoleName = 'User';",
                new[] { new SqlParameter("@E", Email), new SqlParameter("@H", Convert.ToBase64String(Guid.NewGuid().ToByteArray())) });
            return Convert.ToInt32(DbConnectionFactory.ExecuteScalar("SELECT UserId FROM Users WHERE Email = @E;", email()));
        }

        /// <summary>Test kullanıcısının projelerini siler, ayarı ve proje klasörünü boşaltır; oturumu istenen yetkiyle açar.</summary>
        private static void Reset(string role = "User")
        {
            DbConnectionFactory.ExecuteNonQuery("DELETE FROM Projects WHERE UserId = @U;", new[] { new SqlParameter("@U", _uid) });
            if (File.Exists(UserSettings.PathOverride)) File.Delete(UserSettings.PathOverride);
            string projects = Path.Combine(_dir, "projeler");
            if (Directory.Exists(projects)) Directory.Delete(projects, true);
            Directory.CreateDirectory(projects);
            ProjectCreator.DirectoryOverride = projects;
            CurrentSession.Start(_uid, Email, "Deniz", "Yıldız", role);
            UiText.SetLanguage(UiLanguage.Turkish);
            UiTheme.SetTheme(ThemeKind.Dark);
        }

        private static UserProject AddProject(string name, int hoursAgo, int? durationMs, int w, int h, int look)
        {
            DataResult<UserProject> r = ProjectCreator.CreateNew(_service, name, ProjectCreator.DefaultDirectory(), w > h ? 1 : w < h ? 2 : 3);
            if (!r.Success) throw new InvalidOperationException(r.Message);
            string thumb = null;
            if (look >= 0)
            {
                thumb = ProjectService.ThumbnailPathFor(r.Data.FilePath);
                using (Bitmap b = Picture(w, h, look)) b.Save(thumb, ImageFormat.Png);
            }
            _service.UpdateInfo(r.Data.ProjectId, durationMs, w, h, thumb);
            DbConnectionFactory.ExecuteNonQuery("UPDATE Projects SET UpdatedAt = @T, CreatedAt = @T, LastOpenedAt = @T WHERE ProjectId = @P;",
                new[] { new SqlParameter("@T", DateTime.Now.AddHours(-hoursAgo)), new SqlParameter("@P", r.Data.ProjectId) });
            return _service.Get(r.Data.ProjectId).Data;
        }

        /// <summary>Sahte küçük resim (240 px yüksek): gökyüzü geçişi, güneş ve tepeler; look renk takımını seçer.</summary>
        private static Bitmap Picture(int w, int h, int look)
        {
            Color[][] sets =
            {
                new[] { Color.FromArgb(255, 170, 90), Color.FromArgb(120, 60, 130), Color.FromArgb(45, 25, 60) },
                new[] { Color.FromArgb(150, 210, 240), Color.FromArgb(40, 110, 170), Color.FromArgb(20, 60, 50) },
                new[] { Color.FromArgb(250, 210, 200), Color.FromArgb(200, 80, 110), Color.FromArgb(80, 20, 50) },
                new[] { Color.FromArgb(200, 230, 170), Color.FromArgb(60, 140, 100), Color.FromArgb(20, 55, 45) },
                new[] { Color.FromArgb(70, 90, 190), Color.FromArgb(20, 20, 60), Color.FromArgb(8, 8, 25) }
            };
            Color[] c = sets[look % sets.Length];
            int H = 240, W = Math.Max(1, 240 * w / h);
            var b = new Bitmap(W, H);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.Clear(c[1]);   // yumuşatmalı dolgu kenar piksellerini yarı saydam bırakır; gerçek küçük resimler opaktır
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var sky = new LinearGradientBrush(new Rectangle(0, 0, W, H), c[1], c[0], 90f)) g.FillRectangle(sky, 0, 0, W, H);
                using (var sun = new SolidBrush(Color.FromArgb(230, 255, 245, 220))) g.FillEllipse(sun, W * 0.62f, H * 0.38f, H * 0.2f, H * 0.2f);
                for (int i = 0; i < 3; i++)
                {
                    var pts = new List<PointF> { new PointF(0, H) };
                    for (int x = 0; x <= W; x += 6) pts.Add(new PointF(x, (float)(H * (0.62 + i * 0.12) - H * 0.09 * Math.Sin(x / (40.0 + i * 17) + look * 1.7 + i))));
                    pts.Add(new PointF(W, H));
                    using (var hill = new SolidBrush(Color.FromArgb(150 + i * 45, c[2]))) g.FillPolygon(hill, pts.ToArray());
                }
            }
            return b;
        }

        private static void SampleProjects()
        {
            AddProject("Ara tatil özeti", 24 * 9, 95000, 1920, 1080, 4);
            AddProject("Taslak", 24 * 6, null, 1080, 1920, -1);
            UserProject gone = AddProject("Eski kurgu", 24 * 5, 42000, 1920, 1080, -1);
            File.Delete(gone.FilePath);
            AddProject("Kedi montajı", 24 * 4, 15000, 1080, 1080, 2);
            AddProject("Basketbol finali: son çeyrek ve kupa töreni", 24 * 3, 184000, 1920, 1080, 3);
            AddProject("Kahve reels", 24 * 2, 12000, 1080, 1920, 0);
            AddProject("Boğaz'da sabah", 26, 31000, 1920, 1080, 1);
            AddProject("Kapadokya gezisi", 3, 74000, 1920, 1080, 0);
        }

        private static HomeForm Open(int w = 1280, int h = 720)
        {
            var f = new HomeForm { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = Off };
            f.Size = new Size(w, h);
            f.ProjectsPage.EditorFactory = NewEditor;
            f.HasOpenEditor = () => Application.OpenForms.OfType<EditorForm>().Any();
            f.Show();
            Pump(() => f.ProjectsPage.AllCardsCreated && f.ProjectsPage.ThumbnailsLoaded, 5000);
            return f;
        }

        private static EditorForm NewEditor()
        {
            EditorForm e = EditorForm.CreateForProject();
            e.ShowInTaskbar = false;
            e.StartPosition = FormStartPosition.Manual;
            e.Location = OffEditor;
            return e;
        }

        private static bool Pump(Func<bool> done, int timeoutMs)
        {
            var sw = Stopwatch.StartNew();
            do
            {
                Application.DoEvents();
                if (done()) return true;
                Thread.Sleep(5);
            } while (sw.ElapsedMilliseconds < timeoutMs);
            return done();
        }

        // ---------------- fare ve klavye (gerçek pencere mesajı)

        private static void Click(Control c, Point? at = null, bool right = false)
        {
            Point p = at ?? new Point(c.Width / 2, c.Height / 2);
            var l = (IntPtr)((p.Y << 16) | (p.X & 0xFFFF));
            SendMessage(c.Handle, 0x200, IntPtr.Zero, l);
            SendMessage(c.Handle, right ? 0x204 : 0x201, (IntPtr)(right ? 2 : 1), l);
            SendMessage(c.Handle, right ? 0x205 : 0x202, IntPtr.Zero, l);
            Application.DoEvents();
        }

        private static void ClickTile(OptionTiles t, int i)
        {
            Rectangle r = t.TileRect(i);
            Click(t, new Point(r.Left + r.Width / 2, r.Top + r.Height / 2));
        }

        private static bool CmdKey(Form f, Keys keys)
        {
            object[] a = { new Message(), keys };
            bool r = (bool)typeof(HomeForm).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(f, a);
            Application.DoEvents();
            return r;
        }

        private static void Drag(HomeForm f, string evt, string[] files, out DragDropEffects effect)
        {
            var data = new DataObject(DataFormats.FileDrop, files);
            var e = new DragEventArgs(data, 0, 0, 0, DragDropEffects.All, DragDropEffects.None);
            typeof(Control).GetMethod("On" + evt, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(f, new object[] { e });
            effect = e.Effect;
            Application.DoEvents();
        }

        private static IEnumerable<Control> All(Control root)
        {
            foreach (Control c in root.Controls) { yield return c; foreach (Control k in All(c)) yield return k; }
        }

        private static List<string> Primaries(Control root)
        {
            return All(root).OfType<RoundButton>().Where(b => b.Visible && b.Kind == ButtonKind.Primary).Select(b => b.Text).ToList();
        }

        // ================================================================ Ekran görüntüleri

        private static void Save(Form f, string path)
        {
            Application.DoEvents();
            using (var bmp = new Bitmap(f.Width, f.Height))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    IntPtr hdc = g.GetHdc();
                    try { PrintWindow(f.Handle, hdc, 2); }
                    finally { g.ReleaseHdc(hdc); }
                }
                // Çerçevenin görünmez gölge payını kes
                using (Bitmap cut = bmp.Clone(new Rectangle(8, 0, f.Width - 16, f.Height - 8), PixelFormat.Format32bppArgb)) cut.Save(path, ImageFormat.Png);
            }
        }

        private static void Shots(string dir)
        {
            Section("Ekran görüntüleri → " + dir);
            Directory.CreateDirectory(dir);
            foreach (UiLanguage lang in new[] { UiLanguage.Turkish, UiLanguage.English })
                foreach (ThemeKind theme in new[] { ThemeKind.Dark, ThemeKind.Light })
                {
                    string tag = (lang == UiLanguage.Turkish ? "tr" : "en") + "_" + (theme == ThemeKind.Dark ? "koyu" : "acik");
                    Reset(lang == UiLanguage.English ? "Admin" : "User");
                    UiText.SetLanguage(lang);
                    UiTheme.SetTheme(theme);
                    using (HomeForm f = Open()) { Save(f, Path.Combine(dir, "bos_" + tag + "_1280.png")); f.Close(); }
                    SampleProjects();
                    foreach (Size size in new[] { new Size(1280, 720), new Size(1920, 1080) })
                        using (HomeForm f = Open(size.Width, size.Height))
                        {
                            Save(f, Path.Combine(dir, "projeler_" + tag + "_" + size.Width + ".png"));
                            if (size.Width == 1280 || theme == ThemeKind.Dark)
                            {
                                Click(f.ItemFor(HomePage.Library));
                                Pump(() => false, 900);
                                Save(f, Path.Combine(dir, "kutuphane_" + tag + "_" + size.Width + ".png"));
                            }
                            if (size.Width == 1280)
                            {
                                Click(f.ItemFor(HomePage.Settings));
                                Save(f, Path.Combine(dir, "ayarlar_" + tag + "_1280.png"));
                                Click(f.ItemFor(HomePage.Account));
                                Save(f, Path.Combine(dir, "hesap_" + tag + "_1280.png"));
                                Click(f.ItemFor(HomePage.Projects));
                                f.ProjectsPage.ReloadList("ka");
                                Pump(() => f.ProjectsPage.ThumbnailsLoaded, 3000);
                                if (tag == "tr_koyu") Save(f, Path.Combine(dir, "arama_" + tag + "_1280.png"));
                                if (tag.StartsWith("tr", StringComparison.Ordinal))
                                {
                                    // Haller: devam kartında klavye odağı, ilk ızgara kartında fare, en küçük pencere
                                    f.ProjectsPage.ReloadList("");
                                    Pump(() => f.ProjectsPage.ThumbnailsLoaded, 3000);
                                    SendMessage(f.Handle, 0x0127, (IntPtr)((1 << 16) | 2), IntPtr.Zero);   // WM_CHANGEUISTATE: odak halkaları görünsün
                                    f.ProjectsPage.Hero.Focus();
                                    ProjectCard hot = f.ProjectsPage.GridCards[0];
                                    typeof(Control).GetMethod("OnMouseEnter", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(hot, new object[] { EventArgs.Empty });
                                    f.Size = f.MinimumSize;
                                    Save(f, Path.Combine(dir, "haller_" + tag + "_enkucuk.png"));
                                    f.Size = size;
                                }
                                if (tag == "tr_koyu")
                                {
                                    DragDropEffects fx;
                                    Drag(f, "DragEnter", new[] { "a.mp4" }, out fx);
                                    Save(f, Path.Combine(dir, "surukle_" + tag + "_1280.png"));
                                }
                            }
                            f.Close();
                        }
                    // Önce: eski menü
                    using (Form old = lang == UiLanguage.English ? (Form)new AdminMainForm() : new UserMainForm())
                    {
                        old.ShowInTaskbar = false; old.StartPosition = FormStartPosition.Manual; old.Location = Off;
                        old.Show();
                        Save(old, Path.Combine(dir, "once_" + tag + ".png"));
                        old.Close();
                    }
                }
            Check("PNG'ler yazıldı (" + Directory.GetFiles(dir, "*.png").Length + ")", Directory.GetFiles(dir, "*.png").Length >= 30);
        }

        // ================================================================ 1) Kabuk

        private static void TestShell()
        {
            Section("1) Kabuk: ray, açılış sayfası, 1280×720'ye sığma");
            Reset();
            SampleProjects();
            using (HomeForm f = Open())
            {
                string rail = string.Join(" | ", f.RailItems.Select(i => i.Text));
                Check("kullanıcı rayı: " + rail, rail == "Projelerim | Kütüphanem | Ayarlar | Hesabım" && f.UsersItem == null && f.LogsItem == null);
                Check("açılışta Projelerim seçili ve görünür", f.CurrentPage == HomePage.Projects && f.ProjectsPage.Visible && f.ItemFor(HomePage.Projects).Current && f.RailItems.Count(i => i.Current) == 1);
                List<string> primary = Primaries(f);
                Check("ekranda tek birincil düğme: " + string.Join(", ", primary), primary.SequenceEqual(new[] { "Yeni proje" }));
                Rectangle view = f.ProjectsPage.RectangleToScreen(f.ProjectsPage.ClientRectangle);
                Func<Control, bool> inside = c => view.Contains(c.RectangleToScreen(c.ClientRectangle));
                int seen = f.ProjectsPage.GridCards.Count(inside);
                Check("1280×720'de kaydırmadan: Yeni proje, devam kartı ve " + seen + " ızgara kartı (≥ 3) tam görünüyor",
                    inside(f.ProjectsPage.NewButton) && inside(f.ProjectsPage.Hero) && seen >= 3);
                Check("ray 1280×720'ye sığıyor", f.RailItems.All(i => i.Bottom <= f.ClientSize.Height && i.Top >= 0));
                Check("devam kartı en son proje; ızgarada yinelenmiyor", f.ProjectsPage.Hero.ProjectName == "Kapadokya gezisi" && f.ProjectsPage.GridCards.All(c => c.ProjectName != "Kapadokya gezisi"));
                Check("kart bilgisi tek satır: '" + f.ProjectsPage.GridCards[0].Summary + "'", f.ProjectsPage.GridCards[0].Summary.EndsWith("00:31 · 16:9") && !f.ProjectsPage.GridCards[0].Summary.Contains("\n"));
                Check("DataGridView yok (proje, ayar, hesap sayfaları)", !All(f.ProjectsPage).Concat(All(f.SettingsPage)).Concat(All(f.AccountPage)).Any(c => c is DataGridView));
                Check("simge glifleri yazı tipinde var", IconGlyphs.All.All(g => IconGlyphs.IsAvailable(g[1])));
                Check("pencere daralınca/genişleyince yatay kaydırma çubuğu çıkmıyor", new[] { f.MinimumSize, new Size(1900, 900), f.MinimumSize, new Size(1280, 720) }
                    .All(size => { f.Size = size; Application.DoEvents(); return !f.ProjectsPage.ScrollPanel.HorizontalScroll.Visible; }));
                Check("bilerek-boz: 400 px yükseklikte ızgara kartı sığmıyor sayılır",
                    !f.ProjectsPage.GridCards.Any(c => new Rectangle(view.Location, new Size(view.Width, 400)).Contains(c.RectangleToScreen(c.ClientRectangle))));
                f.Close();
            }
        }

        // ================================================================ 2) Aç, dön

        private static void TestOpenAndReturn()
        {
            Section("2) Devam kartına 1 tık → editör; ana ekran kullanılabilir kalır; kapanınca liste yenilenir");
            Reset();
            SampleProjects();
            using (HomeForm f = Open())
            {
                HomeProjectsPage page = f.ProjectsPage;
                UserProject latest = page.Hero.Project;
                Click(page.Hero);
                bool ok = Pump(() => page.LastEditor != null && page.LastEditor.Project.FilePath != null, 10000);
                EditorForm ed = page.LastEditor;
                Check("1 tık → son proje editörde", ok && string.Equals(ed.Project.FilePath, latest.FilePath, StringComparison.OrdinalIgnoreCase));
                Check("ana ekran açık ve kullanılabilir", f.Visible && f.Enabled);
                Click(page.Hero);
                Check("aynı projeye ikinci tık ikinci editör açmıyor", ReferenceEquals(page.LastEditor, ed) && Application.OpenForms.OfType<EditorForm>().Count() == 1);
                _service.Rename(latest.ProjectId, "Kapadokya son hali");
                ed.Close();
                Check("editör kapanınca liste yenilendi", Pump(() => page.Hero.ProjectName == "Kapadokya son hali", 5000), page.Hero.ProjectName);

                // Gizli sayfadayken de yenilenir
                ProjectCard second = page.GridCards[0];
                Click(second);
                Pump(() => page.LastEditor != ed && page.LastEditor.Project.FilePath != null, 10000);
                Click(f.ItemFor(HomePage.Settings));
                page.LastEditor.Close();
                Check("ızgara kartına tık açtı; sayfa gizliyken kapanan editör de listeyi yeniledi (son açılan üste geçti)",
                    Pump(() => page.Hero.ProjectId == second.ProjectId, 5000), page.Hero.ProjectName);
                f.Close();
            }
        }

        // ================================================================ 3) Yeni proje

        private static void TestNewProject()
        {
            Section("3) Oran + Yeni proje → pencere → Oluştur");
            Reset();
            SampleProjects();
            using (HomeForm f = Open())
            {
                HomeProjectsPage page = f.ProjectsPage;
                Check("oranlar: Otomatik (seçili) · 9:16 · 16:9 · 1:1", page.RatioTiles.Count == 4 && page.RatioTiles.SelectedIndex == 0
                    && string.Join("·", Enumerable.Range(0, 4).Select(page.RatioTiles.TextOf)) == "Otomatik·9:16·16:9·1:1");
                ClickTile(page.RatioTiles, 1);
                Check("9:16 karosuna tık seçti", page.RatioTiles.SelectedIndex == 1);
                int canvas = -1, dialogs = 0;
                WithDialog<NewProjectDialog>(d => { dialogs++; canvas = d.CanvasIndex; Click(d.CreateButton); }, () => Click(page.NewButton));
                bool ok = Pump(() => page.LastEditor != null && page.LastEditor.Project.FilePath != null, 10000);
                Check("2 tık (Yeni proje, Oluştur) → editör açık; pencerede 9:16 hazır seçiliydi", ok && dialogs == 1 && canvas == 2);
                CanvasIs(page.LastEditor, 1080, 1920);
                page.LastEditor.Close();
                Pump(() => false, 100);

                int before = page.RowCount;
                WithDialog<NewProjectDialog>(d => Click(d.CancelButtonControl), () => Click(page.NewButton));
                Check("Vazgeç → proje oluşmadı", page.RowCount == before && !Application.OpenForms.OfType<EditorForm>().Any());
                f.Close();
            }
        }

        private static void CanvasIs(EditorForm ed, int w, int h)
        {
            var c = ed.Session.Document.Canvas;
            Check("tuval " + w + "×" + h, c.Width == w && c.Height == h, c.Width + "×" + c.Height);
        }

        /// <summary>Modal pencere açan eylemi çalıştırır; pencere gelince act'i onun üstünde koşar.</summary>
        private static void WithDialog<T>(Action<T> act, Action open) where T : Form
        {
            var t = new System.Windows.Forms.Timer { Interval = 30 };
            var guard = Stopwatch.StartNew();
            bool acted = false;
            t.Tick += (s, e) =>
            {
                T d = Application.OpenForms.OfType<T>().FirstOrDefault(x => x.Visible);
                if (guard.ElapsedMilliseconds > 8000)
                {
                    t.Stop();
                    Check(typeof(T).Name + " 8 sn'de " + (d == null ? "açıldı" : "kapandı"), false);
                    if (d != null) d.Close();   // test modal pencerede asılı kalmasın
                    return;
                }
                if (d == null || acted) return;
                acted = true;
                d.Location = OffEditor;   // üstünde başka pencere varsa WinForms tıkı saymaz (WindowFromPoint): ekran dışına al
                act(d);
            };
            t.Start();
            open();
            t.Dispose();
        }

        // ================================================================ 4) Videodan proje

        private static void TestVideo()
        {
            Section("4) Video seç ve sürükle-bırak");
            Reset();
            string video = Path.Combine(_dir, "Sahilde koşu.mp4");
            Ffmpeg("-f lavfi -i \"testsrc2=size=640x360:rate=30:duration=1\" -c:v libx264 -pix_fmt yuv420p \"" + video + "\"");
            using (HomeForm f = Open())
            {
                HomeProjectsPage page = f.ProjectsPage;
                Check("hiç proje yok: davet görünür, tek birincil 'Yeni proje', yanında 'Video seç'",
                    page.EmptyPanel.Visible && Primaries(f).SequenceEqual(new[] { "Yeni proje" }) && page.VideoButton.Visible && page.Hero == null && !page.SearchBox.Visible);
                page.PickVideo = () => video;
                Click(page.VideoButton);
                bool ok = Pump(() => page.LastEditor != null && page.LastEditor.Session.Document.Media != null, 30000);
                Check("Video seç → video yüklü editör; ad videodan: " + (ok ? page.LastEditor.ProjectButton.Text.Replace("  ▾", "") : "?"), ok && page.LastEditor.ProjectButton.Text.Replace("  ▾", "") == "Sahilde koşu");
                if (ok) CanvasIs(page.LastEditor, 640, 360);
                EditorForm first = page.LastEditor;
                first.Close();
                Check("davet gitti, devam kartı geldi", Pump(() => page.Hero != null && !page.EmptyPanel.Visible, 5000));

                DragDropEffects fx;
                Drag(f, "DragEnter", new[] { "C:\\x\\notlar.txt" }, out fx);
                Check("video olmayan dosya kabul edilmiyor", fx == DragDropEffects.None && !f.DropOverlay.Visible);
                Drag(f, "DragEnter", new[] { "C:\\x\\notlar.txt", video }, out fx);
                Check("video sürüklenince 'Bırak' yüzeyi çıkıyor", fx == DragDropEffects.Copy && f.DropOverlay.Visible);
                typeof(Control).GetMethod("OnDragLeave", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(f, new object[] { EventArgs.Empty });
                Check("sürükleme pencereden çıkınca yüzey kalkıyor", !f.DropOverlay.Visible);

                Click(f.ItemFor(HomePage.Settings));
                Drag(f, "DragEnter", new[] { video }, out fx);
                Drag(f, "DragDrop", new[] { video }, out fx);
                ok = Pump(() => page.LastEditor != first && page.LastEditor.Session.Document.Media != null, 30000);
                Check("Ayarlar sayfasındayken bırakma da yeni proje açıyor, ad çakışınca '(2)': " + (ok ? page.LastEditor.ProjectButton.Text.Replace("  ▾", "") : "?"),
                    ok && page.LastEditor.ProjectButton.Text.Replace("  ▾", "") == "Sahilde koşu (2)" && f.CurrentPage == HomePage.Projects && !f.DropOverlay.Visible);
                page.LastEditor.Close();
                Pump(() => false, 100);

                int before = page.RowCount;
                page.NewFromVideoAsync(Path.Combine(_dir, "yok.mp4")).Wait(1000);
                Check("bilerek-boz: olmayan video proje oluşturmuyor, durum satırı söylüyor: " + page.StatusText, page.RowCount == before && page.StatusText.Contains("yok.mp4"));
                f.Close();
            }
        }

        private static void Ffmpeg(string args)
        {
            var psi = new ProcessStartInfo(FfmpegLocator.FfmpegPath, "-hide_banner -loglevel error -y " + args)
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
            using (Process p = Process.Start(psi))
            {
                string err = p.StandardError.ReadToEnd();
                p.WaitForExit();
                if (p.ExitCode != 0) throw new InvalidOperationException("ffmpeg: " + err);
            }
        }

        // ================================================================ 5) Arama, haller, menü

        private static void TestSearchAndStates()
        {
            Section("5) Arama, 'dosya bulunamadı', boş proje, kart menüsü");
            Reset();
            SampleProjects();
            using (HomeForm f = Open())
            {
                HomeProjectsPage page = f.ProjectsPage;
                page.SearchBox.Text = "kah";   // gerçek yazma yolu: bekleme süresinden sonra süzülür
                Check("arama 'kah' → 1 sonuç; devam kartı yerinde", Pump(() => page.GridCards.Count == 1, 3000) && page.GridCards[0].ProjectName == "Kahve reels" && page.Hero != null);
                page.ReloadList("kapa");
                Check("en son proje de aramada bulunuyor", page.GridCards.Count == 1 && page.GridCards[0].ProjectName == "Kapadokya gezisi");
                page.ReloadList("zzz");
                Check("eşleşme yok: '" + page.EmptyText + "'", page.GridCards.Count == 0 && page.EmptyText != null && page.EmptyText.Contains("zzz"));
                page.ReloadList("");
                Check("arama temizlenince hepsi geri geldi", page.RowCount == 8 && page.EmptyText == null);
                page.ReloadList("kah");
                SendMessage(page.SearchBox.InnerTextBox.Handle, 0x100, (IntPtr)(int)Keys.Escape, IntPtr.Zero);
                Check("arama kutusunda Esc aramayı temizliyor", page.SearchBox.Text == "" && page.RowCount == 8);

                ProjectCard gone = page.GridCards.First(c => c.ProjectName == "Eski kurgu");
                Check("silinmiş dosya: kart 'dosya bulunamadı' halinde", gone.FileMissing);
                Click(gone);
                Check("tık editör açmıyor, durum satırı söylüyor", page.LastEditor == null && page.StatusText.Contains("bulunamadı"));
                ProjectCard blank = page.GridCards.First(c => c.ProjectName == "Taslak");
                Check("boş proje kartı: " + blank.Summary, !blank.FileMissing && blank.Summary.Contains("video yok"));

                page.BuildMenu(gone);
                string menu = string.Join("|", page.CardMenu.Items.OfType<ToolStripMenuItem>().Select(i => i.Text + (i.Enabled ? "" : "(kapalı)")));
                Check("kayıp dosya menüsü: " + menu, menu == "Aç(kapalı)|Yeniden adlandır|Kopyasını oluştur(kapalı)|Yerini göster|Listeden kaldır");
                Click(page.Hero, new Point(page.Hero.MenuRect.Left + 8, page.Hero.MenuRect.Top + 8));
                Check("devam kartının ⋯ düğmesi menü açıyor, projeyi açmıyor", page.CardMenu.Visible && page.LastEditor == null);
                page.CardMenu.Close();
                page.AskDelete = (p, exists) => DeleteChoice.ListOnly;
                page.Delete(gone.Project);
                Check("listeden kaldırınca kart gitti", page.RowCount == 7 && page.Cards.All(c => c.ProjectName != "Eski kurgu"));

                // Devam kartı videolu projeyi seçer: en yeni proje boşsa bile
                AddProject("Boş deneme", 0, null, 1080, 1920, -1);
                page.ReloadList();
                Check("en yeni proje boş (video yok) → devam kartı en yeni videolu projede, boş proje ızgarada ilk",
                    page.Hero.ProjectName == "Kapadokya gezisi" && page.GridCards[0].ProjectName == "Boş deneme", page.Hero.ProjectName);
                var blankOnly = new List<UserProject> { new UserProject { Name = "kayıp" }, new UserProject { Name = "boş" } };
                Check("hiç videolu yoksa: dosyası duran en yeni; hepsi kayıpsa en yeni", HomeProjectsPage.PickLatest(blankOnly, p => p.Name == "boş").Name == "boş"
                    && HomeProjectsPage.PickLatest(blankOnly, p => false).Name == "kayıp" && HomeProjectsPage.PickLatest(new List<UserProject>(), p => true) == null);
                Check("bilerek-boz: videolu ama dosyası kayıp proje seçilmez", HomeProjectsPage.PickLatest(new List<UserProject> { new UserProject { Name = "kayıp", DurationMs = 5 }, new UserProject { Name = "boş" } }, p => p.Name == "boş").Name == "boş");

                // En yeni projenin dosyası kayıpsa devam kartı açılabilen projeye geçer
                File.Delete(page.Hero.Project.FilePath);
                page.ReloadList();
                Check("bilerek-boz: en yeni proje kayıp → devam kartı açılabilen en yeni projede", page.Hero.ProjectName == "Boğaz'da sabah" && !page.Hero.FileMissing, page.Hero.ProjectName);
                f.Close();
            }
        }

        // ================================================================ 6) Kütüphanem

        private static void TestLibrary()
        {
            Section("6) Kütüphanem sayfası: var olan görünümler, ayrı pencere yok");
            Reset();
            using (HomeForm f = Open())
            {
                int windows = Application.OpenForms.Count;
                Click(f.ItemFor(HomePage.Library));
                LibraryView lib = f.LibraryPage;
                Check("sekmeler: " + string.Join(" · ", lib.TabTitles), lib.TabTitles.SequenceEqual(new[] { "Efektler", "Ayarlar", "Kombolar", "Geçişler" }) && f.CurrentPage == HomePage.Library);
                Check("yeni pencere açılmadı, Projelerim gizlendi", Application.OpenForms.Count == windows && !f.ProjectsPage.Visible && lib.Visible);
                for (int i = 0; i < 4; i++)
                {
                    Rectangle r = lib.Tabs.PillRect(i);
                    Click(lib.Tabs, new Point(r.Left + r.Width / 2, r.Top + r.Height / 2));
                    Control view = new Control[] { lib.EffectsView, lib.PresetsView, lib.CombosView, lib.TransitionsView }[i];
                    Check("sekme " + lib.TabTitles[i] + " → " + view.GetType().Name + " görünür", view.Visible && lib.CurrentKey == new[] { "efektler", "ayarlar", "kombolar", "gecisler" }[i]);
                }

                // Başka yerde kaydedilen ayar, sayfaya dönünce listede
                lib.SelectTab(LibraryView.KeyPresets);
                Click(f.ItemFor(HomePage.Projects));
                int shake = new EffectLibraryService().GetEffects().First(e => e.IsBuiltIn && e.Code == "shake").EffectDefinitionId;
                int rows = lib.PresetsView.RowCount;
                var saved = new EffectPresetService().SavePreset(new EffectPreset { Name = "G88 ayarı", EffectDefinitionId = shake, ParamValuesJson = "{\"schemaVersion\":1}" });
                Check("(hazırlık) ayar kaydedildi", saved.Success, saved.Message);
                try
                {
                    Check("bilerek-boz: dönmeden önce liste eski (" + rows + ")", lib.PresetsView.RowCount == rows);
                    Click(f.ItemFor(HomePage.Library));
                    Check("sayfaya dönünce yeni ayar listede (" + lib.PresetsView.RowCount + ")", lib.PresetsView.RowCount == rows + 1);
                }
                finally { DbConnectionFactory.ExecuteNonQuery("DELETE FROM EffectPresets WHERE UserId = @U;", new[] { new SqlParameter("@U", _uid) }); }
                f.Close();
            }
        }

        // ================================================================ 7) Ayarlar

        private static void TestSettings()
        {
            Section("7) Ayarlar: tema ve dil");
            Reset();
            SampleProjects();
            using (HomeForm f = Open())
            {
                Click(f.ItemFor(HomePage.Settings));
                ClickTile(f.SettingsPage.ThemeTiles, 1);
                Check("Açık karosu → açık tema, kaydedildi, pencere boyandı", UiTheme.Current == ThemeKind.Light && UserSettings.LoadTheme() == ThemeKind.Light && f.BackColor.ToArgb() == UiTheme.Background.ToArgb());
                ClickTile(f.SettingsPage.ThemeTiles, 0);
                Check("Koyu karosu → koyu tema", UiTheme.Current == ThemeKind.Dark);

                UiTheme.SetTheme(ThemeKind.Light);
                Check("tema başka yerden (editör) değişince karo da değişiyor", f.SettingsPage.ThemeTiles.SelectedIndex == 1);
                UiTheme.SetTheme(ThemeKind.Dark);

                f.HasOpenEditor = () => false;
                ClickTile(f.SettingsPage.LanguageTiles, 1);
                Pump(() => UiText.Language == UiLanguage.English, 2000);
                string rail = string.Join(" | ", f.RailItems.Select(i => i.Text));
                Check("English karosu → ana ekran hemen İngilizce: " + rail, UserSettings.LoadLanguage() == UiLanguage.English && rail.StartsWith("My Projects |") && rail.EndsWith("Settings | My Account"));
                Check("Ayarlar sayfasında kalındı, English seçili", f.CurrentPage == HomePage.Settings && f.SettingsPage.Visible && f.SettingsPage.LanguageTiles.SelectedIndex == 1);
                Check("açık editör yok → ileti yok", f.SettingsPage.Notice == "");
                List<string> turkish = VisibleTexts(f, HomePage.Settings, HomePage.Account).Where(t => t.IndexOfAny("çğışÇĞİŞ".ToCharArray()) >= 0 && !t.Contains("Yıldız") && !t.Contains("YILDIZ")).ToList();
                Check("İngilizce arayüzde Türkçe yazı kalmadı", turkish.Count == 0, string.Join(" | ", turkish));
                Click(f.ItemFor(HomePage.Projects));
                Check("projeler yeniden yüklendi (" + f.ProjectsPage.RowCount + "), düğme: " + f.ProjectsPage.NewButton.Text, Pump(() => f.ProjectsPage.RowCount == 8, 3000) && f.ProjectsPage.NewButton.Text == "New project");

                Click(f.ItemFor(HomePage.Settings));
                f.HasOpenEditor = () => true;
                ClickTile(f.SettingsPage.LanguageTiles, 0);
                Pump(() => UiText.Language == UiLanguage.Turkish, 2000);
                Check("açık editör varken ileti çıkıyor: " + f.SettingsPage.Notice, f.SettingsPage.Notice.Contains("yeniden açınca"));
                f.HasOpenEditor = () => false;
                f.Close();
            }
        }

        private static List<string> VisibleTexts(HomeForm f, params HomePage[] pages)
        {
            var list = new List<string>();
            foreach (HomePage p in pages) { f.ShowPage(p); list.AddRange(All(f).Where(c => c.Visible && !string.IsNullOrEmpty(c.Text)).Select(c => c.Text)); }
            return list;
        }

        // ================================================================ 8) Hesabım ve yönetici

        private static void TestAccountAndAdmin()
        {
            Section("8) Hesabım, çıkış, yönetici satırları");
            Reset("Admin");
            HomeForm f = Open();
            string rail = string.Join(" | ", f.RailItems.Select(i => i.Text));
            Check("yönetici rayı: " + rail, rail == "Projelerim | Kütüphanem | Kullanıcılar | İşlem kayıtları | Ayarlar | Hesabım");
            int users = 0, logs = 0;
            WithDialog<UserManagementForm>(d => { users++; d.Close(); }, () => Click(f.UsersItem));
            WithDialog<AuditLogForm>(d => { logs++; d.Close(); }, () => Click(f.LogsItem));
            Check("Kullanıcılar ve İşlem kayıtları var olan pencereleri açıyor; sayfa değişmiyor", users == 1 && logs == 1 && f.CurrentPage == HomePage.Projects);

            Click(f.ItemFor(HomePage.Account));
            HomeAccountPage a = f.AccountPage;
            Check("ad, e-posta, yetki: " + a.NameText + " / " + a.EmailText + " / " + a.RoleText, a.NameText == "Deniz Yıldız" && a.EmailText == Email && a.RoleText == "Yetki: Yönetici");
            int password = 0;
            WithDialog<ChangePasswordForm>(d => { password++; d.Close(); }, () => Click(a.PasswordButton));
            Check("Parola değiştir → var olan ChangePasswordForm", password == 1);
            bool closed = false;
            f.FormClosed += (s, e) => closed = true;
            f.ConfirmLogout = () => false;
            Click(a.LogoutButton);
            Check("Çıkış sorusuna Hayır → pencere açık kalıyor", !closed);
            f.ConfirmLogout = () => true;
            Click(a.LogoutButton);
            Check("Evet → ana ekran kapanıyor (LoginForm oturumu kapatır)", closed);
            f.Dispose();
        }

        // ================================================================ 9) Klavye

        private static void TestKeyboard()
        {
            Section("9) Klavye: Tab sırası, Enter, Ctrl+N");
            Reset();
            SampleProjects();
            using (HomeForm f = Open())
            {
                HomeProjectsPage page = f.ProjectsPage;
                // Gerçek Tab tuşu yolu: odaktaki kontrole WM_KEYDOWN ön işlemesi (ProcessDialogKey zinciri, kapsayıcıdan kapsayıcıya)
                f.Activate();
                f.RailItems[0].Focus();
                var order = new List<Control>();
                for (int i = 0; i < 40; i++)
                {
                    Control at = Deepest(f);
                    if (at == null || order.Contains(at)) break;
                    order.Add(at);
                    var tab = Message.Create(at.Handle, 0x100, (IntPtr)(int)Keys.Tab, IntPtr.Zero);
                    at.PreProcessMessage(ref tab);
                    Application.DoEvents();
                }
                var expected = new List<Control>(f.RailItems) { page.Hero, page.RatioTiles, page.NewButton, page.VideoButton, page.SearchBox.InnerTextBox };
                expected.AddRange(page.GridCards);
                List<Control> got = order;
                Check("Tab: ray → devam kartı → oran → Yeni proje → Video seç → arama → kartlar", got.SequenceEqual(expected),
                    string.Join(" > ", got.Select(x => x.AccessibleName ?? x.Name)));

                page.Hero.Focus();
                SendMessage(page.Hero.Handle, 0x100, (IntPtr)(int)Keys.Enter, IntPtr.Zero);
                Check("Enter odaktaki kartı açıyor", Pump(() => page.LastEditor != null && page.LastEditor.Project.FilePath != null, 10000));
                page.LastEditor.Close();
                Pump(() => false, 100);

                Click(f.ItemFor(HomePage.Account));
                int asked = 0;
                page.AskNewProject = () => { asked++; return null; };
                Check("Ctrl+N her sayfadan Yeni proje'yi çağırıyor", CmdKey(f, Keys.Control | Keys.N) && asked == 1 && f.CurrentPage == HomePage.Projects);
                Check("bilerek-boz: düz N bir şey yapmıyor", !CmdKey(f, Keys.N) && asked == 1);

                // Odak halkası: odaklı kart çizimi odaksızdan farklı ve Accent içeriyor
                ProjectCard card = page.GridCards[0];
                page.NewButton.Focus();
                int without = AccentPixels(card);
                SendMessage(f.Handle, 0x0127, (IntPtr)((1 << 16) | 2), IntPtr.Zero);   // WM_CHANGEUISTATE: UIS_CLEAR + UISF_HIDEFOCUS (Tab'a basılmış gibi)
                card.Focus();
                int with = AccentPixels(card);
                Check("kartta odak halkası görünür (Accent piksel " + without + " → " + with + ")", with > without + 500);
                f.Close();
            }
        }

        private static Control Deepest(ContainerControl root)
        {
            Control c = root.ActiveControl;
            for (var inner = c as ContainerControl; inner != null && inner.ActiveControl != null; inner = c as ContainerControl) c = inner.ActiveControl;
            return c;
        }

        private static int AccentPixels(Control c)
        {
            using (var b = new Bitmap(c.Width, c.Height))
            {
                c.DrawToBitmap(b, new Rectangle(Point.Empty, c.Size));
                int n = 0, a = UiTheme.Accent.ToArgb();
                for (int y = 0; y < b.Height; y++) for (int x = 0; x < b.Width; x++) if (b.GetPixel(x, y).ToArgb() == a) n++;
                return n;
            }
        }

        // ================================================================ 10) Eski menüye dönüş

        private static void TestClassicMenu()
        {
            Section("10) classicMenu ayarı ve LoginForm bağlantısı");
            foreach (string role in new[] { "User", "Admin" })
            {
                Reset(role);
                using (Form f = HomeForm.CreateMain()) Check(role + ": varsayılan HomeForm", f is HomeForm, f.GetType().Name);
                UserSettings.SaveValue("classicMenu", true);
                using (Form f = HomeForm.CreateMain()) Check(role + ": classicMenu=true → " + f.GetType().Name, role == "Admin" ? f is AdminMainForm : f is UserMainForm);
                UserSettings.SaveValue("classicMenu", "evet");
                using (Form f = HomeForm.CreateMain()) Check(role + ": bilerek-boz: bozuk değer → HomeForm", f is HomeForm);
            }
        }

        // ================================================================ 11) Kesik yazı

        private static void TestClipping()
        {
            Section("11) Kesik yazı: iki dil, en küçük pencere ve 1280×720");
            foreach (UiLanguage lang in new[] { UiLanguage.Turkish, UiLanguage.English })
                foreach (bool empty in new[] { true, false })
                {
                    Reset("Admin");
                    UiText.SetLanguage(lang);
                    if (!empty) SampleProjects();
                    foreach (Size size in new[] { Size.Empty, new Size(1280, 720) })
                        using (HomeForm f = Open(Math.Max(1, size.Width), Math.Max(1, size.Height)))
                        {
                            var bad = new List<string>();
                            foreach (HomePage p in new[] { HomePage.Projects, HomePage.Settings, HomePage.Account })
                            {
                                f.ShowPage(p);
                                Application.DoEvents();
                                bad.AddRange(Clipped(f));
                            }
                            Check(lang + (empty ? " (boş)" : "") + " " + f.Width + "×" + f.Height + ": kesik yazı yok", bad.Count == 0, string.Join(" | ", bad.Distinct()));
                            f.Close();
                        }
                }
            using (var narrow = new Form { ClientSize = new Size(200, 60) })
            {
                narrow.Controls.Add(new RoundButton { Text = "Çok uzun bir düğme yazısı", Width = 70, LeadingGlyph = IconGlyphs.Add });
                narrow.Opacity = 0;
                narrow.ShowInTaskbar = false;
                narrow.Show();
                Check("bilerek-boz: dar düğme kesik sayılıyor", Clipped(narrow).Count == 1);
            }
        }

        private static List<string> Clipped(Control root)
        {
            var bad = new List<string>();
            foreach (Control c in All(root).Where(x => x.Visible))
            {
                var rail = c as HomeRailItem;
                var button = c as RoundButton;
                var label = c as Label;
                var tiles = c as OptionTiles;
                if (rail != null) { if (rail.NeededWidth > rail.Width) bad.Add("ray '" + rail.Text + "' " + rail.NeededWidth + ">" + rail.Width); }
                else if (button != null)
                {
                    int need = TextRenderer.MeasureText(button.Text, button.Font).Width + 2 * UiTheme.Space2 + (button.LeadingGlyph.Length > 0 ? UiTheme.Space4 + UiTheme.IconGap : 0);
                    if (need > button.Width) bad.Add("düğme '" + button.Text + "' " + need + ">" + button.Width);
                }
                else if (tiles != null)
                {
                    for (int i = 0; i < tiles.Count; i++)
                    {
                        int need = TextRenderer.MeasureText(tiles.TextOf(i), UiTheme.BoldFont, Size.Empty, TextFormatFlags.NoPadding).Width + 2;
                        if (need > tiles.TileRect(i).Width) bad.Add("karo '" + tiles.TextOf(i) + "' " + need + ">" + tiles.TileRect(i).Width);
                    }
                }
                else if (label != null && label.Text.Length > 0 && !(label.Parent is RoundInputBox))
                {
                    int inner = label.Width - label.Padding.Horizontal;
                    bool one = label.Height < 2 * label.Font.Height;
                    Size need = one ? TextRenderer.MeasureText(label.Text, label.Font) : TextRenderer.MeasureText(label.Text, label.Font, new Size(inner, int.MaxValue), TextFormatFlags.WordBreak);
                    if (!label.AutoSize) if (one ? need.Width > inner + 2 : need.Height > label.Height + 2) bad.Add("etiket '" + label.Text + "' " + need + ">" + label.Size);
                    if (label.Parent != null && label.Right > label.Parent.ClientSize.Width + 1) bad.Add("etiket '" + label.Text + "' taşıyor");
                }
            }
            return bad;
        }

        // ================================================================ 12) Hız

        private static void TestSpeed()
        {
            bool strict = Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1";
            Section("12) 200 projeyle açılış (hedef ≤ 500 ms; " + (strict ? "kapı" : "bilgi, kapı yalnız VFX_PERF_STRICT=1") + ")");
            Reset();
            for (int i = 0; i < 200; i++) AddProject("Proje " + (i + 1).ToString(CultureInfo.InvariantCulture), i, 10000 + i * 1000, i % 3 == 0 ? 1080 : 1920, i % 3 == 0 ? 1920 : 1080, i);
            // Tek başına koşunca ("-- speed") süreçteki ilk ana ekran budur: sınıfların ilk derlenmesi (JIT) dahil, girişten sonraki gerçek açılış
            var sw = Stopwatch.StartNew();
            using (HomeForm cold = new HomeForm { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = Off, Size = new Size(1280, 720) })
            {
                cold.Show();
                using (var b = new Bitmap(cold.Width, cold.Height)) cold.DrawToBitmap(b, new Rectangle(Point.Empty, cold.Size));
                long ms = sw.ElapsedMilliseconds;
                Check("süreçteki ilk ölçülen açılış " + ms + " ms", !strict || ms <= 500);
                cold.Close();
            }

            sw.Restart();
            var f = new HomeForm { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = Off, Size = new Size(1280, 720) };
            f.Show();
            using (var b = new Bitmap(f.Width, f.Height)) f.DrawToBitmap(b, new Rectangle(Point.Empty, f.Size));   // ilk çizim dahil
            long visible = sw.ElapsedMilliseconds;
            int first = f.ProjectsPage.Cards.Count;
            bool thumbsLate = !f.ProjectsPage.ThumbnailsLoaded;

            // Arayüz donuyor mu: kartlar ve küçük resimler gelirken başka iş parçacığından gönderilen iletinin en uzun bekleme süresi
            long worst = 0;
            int beats = 0;
            bool stop = false;
            var beat = new Thread(() =>
            {
                while (!Volatile.Read(ref stop))
                {
                    var wait = Stopwatch.StartNew();
                    try { f.BeginInvoke((Action)(() => { worst = Math.Max(worst, wait.ElapsedMilliseconds); beats++; })); }
                    catch (InvalidOperationException) { return; }
                    Thread.Sleep(10);
                }
            }) { IsBackground = true };
            beat.Start();
            Pump(() => f.ProjectsPage.AllCardsCreated && f.ProjectsPage.ThumbnailsLoaded, 20000);
            Volatile.Write(ref stop, true);
            beat.Join();
            Application.DoEvents();
            Check("görünme " + visible + " ms (ilk " + first + " kart), hepsi " + sw.ElapsedMilliseconds + " ms, arayüzün en uzun duraklaması " + worst + " ms (" + beats + " ölçüm)",
                f.ProjectsPage.RowCount == 200 && f.ProjectsPage.Cards.Count == 200 && beats > 5 && (!strict || (visible <= 500 && worst <= 150)));
            Check("küçük resimler pencereden sonra geldi; ilk anda kartların hepsi kurulmadı", thumbsLate && first < 200);
            sw.Restart();
            f.ProjectsPage.ReloadList("Proje 1");
            Check("aramada yeniden dizme " + sw.ElapsedMilliseconds + " ms", !strict || sw.ElapsedMilliseconds <= 250);
            f.Close();
            f.Dispose();
        }
    }
}
