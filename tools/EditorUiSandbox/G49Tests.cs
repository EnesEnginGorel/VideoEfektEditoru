using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.DAL;
using MyProject.Engine;
using MyProject.Entities;
using MyProject.Helpers;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using MyProject.UI.Editor.Project;
using MyProject.UI.Projects;
using MyProject.UI.Settings;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    /// <summary>
    /// G49: Projelerim + CapCut tarzı kaydetme. Gerçek veritabanı (test kullanıcısı, silinir), gerçek editör ve Projelerim penceresi;
    /// tıklamalar pencereye gerçek fare mesajı olarak gider (WM_LBUTTONDOWN/UP; G35/G38 yöntemi).
    /// </summary>
    internal static partial class Program
    {
        private const string G49Email = "editorui.sandbox.g49@example.com";
        private const int WM_RBUTTONDOWN_ = 0x0204, WM_RBUTTONUP_ = 0x0205;

        private static int G49EnsureUser()
        {
            object id = DbConnectionFactory.ExecuteScalar("SELECT UserId FROM Users WHERE Email = @Email;", new[] { new SqlParameter("@Email", G49Email) });
            if (id != null) return Convert.ToInt32(id);
            object roleId = DbConnectionFactory.ExecuteScalar("SELECT RoleId FROM Roles WHERE RoleName = @R;", new[] { new SqlParameter("@R", "User") });
            DbConnectionFactory.ExecuteNonQuery(@"
                INSERT INTO Users (Email, FirstName, LastName, BirthDate, PasswordHash, PasswordSalt, PasswordIterations, RoleId, IsActive, MustChangePassword, CreatedAt)
                VALUES (@Email, 'G49', 'Sandbox', NULL, @Hash, @Salt, 100000, @RoleId, 0, 1, SYSDATETIME());",
                new[] {
                    new SqlParameter("@Email", G49Email),
                    new SqlParameter("@Hash", Convert.ToBase64String(Guid.NewGuid().ToByteArray())),
                    new SqlParameter("@Salt", Convert.ToBase64String(Guid.NewGuid().ToByteArray())),
                    new SqlParameter("@RoleId", Convert.ToInt32(roleId))
                });
            return Convert.ToInt32(DbConnectionFactory.ExecuteScalar("SELECT UserId FROM Users WHERE Email = @Email;", new[] { new SqlParameter("@Email", G49Email) }));
        }

        private static void G49Cleanup(int userId)
        {
            DbConnectionFactory.ExecuteNonQuery("DELETE FROM Projects WHERE UserId = @U;", new[] { new SqlParameter("@U", userId) });
        }

        private static EditorForm G49Editor()
        {
            return NewOffscreenForm(new FakeLibrary());
        }

        private static ProjectsForm G49ProjectsWindow()
        {
            var pf = new ProjectsForm
            {
                ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-32000, -32000)
            };
            pf.EditorFactory = () => G49Editor();
            var svc = new ProjectService();
            pf.AskNewProject = () => new NewProjectChoice { Name = svc.SuggestFreeName(ProjectCreator.AutoName(DateTime.Now)), Directory = ProjectCreator.DefaultDirectory(), CanvasIndex = 0 };
            pf.Show();
            Application.DoEvents();
            return pf;
        }

        private static void RunG49Tests(Media m)
        {
            Console.WriteLine();
            Console.WriteLine("=== G49) Projelerim + Kaydet (kaldığın yerden devam) ===");
            try
            {
                DbConnectionFactory.ExecuteScalar("SELECT 1;");
            }
            catch (Exception ex)
            {
                Console.WriteLine("  KALDI  veritabanına bağlanılamadı: " + ex.Message);
                _failed++;
                return;
            }

            string dir = Path.Combine(_dir, "g49");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            ProjectCreator.DirectoryOverride = Path.Combine(dir, "Projeler");
            int uid = G49EnsureUser();
            G49Cleanup(uid);
            CurrentSession.Start(uid, G49Email, "G49", "Sandbox", "User");
            var service = new ProjectService();
            try
            {
                G49Import(dir, service, uid);
                G49Dialog(dir, service, uid);
                G49NewAndSave(m, dir, service);
                G49Window(dir, service, uid);
                G49Screens(m, dir, service, uid);
                G49Many(dir, service, uid);
            }
            finally
            {
                G49Cleanup(uid);
                CurrentSession.Clear();
                ProjectCreator.DirectoryOverride = null;
            }
        }


        // ---------------------------------------------------------------- 0) "Yeni proje" penceresi

        private static NewProjectDialog G49Dlg(ProjectService service, Func<string, string, Result> validator = null)
        {
            var dlg = new NewProjectDialog(service.SuggestFreeName(ProjectCreator.AutoName(DateTime.Now)), ProjectCreator.DefaultDirectory(), validator ?? service.ValidateNewProject)
            {
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-32000, -32000)
            };
            dlg.Show();
            Application.DoEvents();
            return dlg;
        }

        /// <summary>Enter / Esc: Form.ProcessDialogKey (mesaj döngüsünün gerçekte çağırdığı yol).</summary>
        private static void G49DialogKey(Form f, Keys k)
        {
            typeof(Form).GetMethod("ProcessDialogKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(f, new object[] { k });
            Application.DoEvents();
        }

        private static bool G49RejectsEmptyName(Func<string, string, Result> validator, string dir)
        {
            return !validator("   ", dir).Success;
        }

        private static void G49Dialog(string dir, ProjectService service, int uid)
        {
            Section("G49-0) 'Yeni proje' penceresi: varsayılanlar, Enter, Esc, tuval, hata");
            ProjectCreator.DirectoryOverride = Path.Combine(dir, "YeniPencere");
            var dlg = G49Dlg(service);
            Check("varsayılan ad 'Proje <gün> <ay> <ss.dd>' dolu: " + dlg.ProjectName,
                System.Text.RegularExpressions.Regex.IsMatch(dlg.ProjectName, @"^Proje \d{1,2} \p{L}+ \d\d\.\d\d$"));
            Check("varsayılan klasör yazılı: " + dlg.Directory, dlg.Directory == ProjectCreator.DirectoryOverride);
            string defaultUser = ProjectService.DefaultDirectory();
            Check("uygulama varsayılan klasörü Belgeler\\VideoEfektEditoru\\Projeler\\<kullanıcı>: " + defaultUser,
                defaultUser.Contains(Path.Combine("VideoEfektEditoru", "Projeler")) && defaultUser.EndsWith("G49 Sandbox"));
            Check("tuval sekmeleri: " + string.Join(" | ", ProjectCreator.CanvasLabels) + "; varsayılan 'Videoya göre'",
                dlg.CanvasTabs.Items.Count == 4 && dlg.CanvasIndex == 0 && ProjectCreator.CanvasLabels[0] == "Videoya göre");
            List<string> primaries = PrimaryButtons(dlg);
            Check("pencerede tek birincil düğme: " + string.Join(", ", primaries), primaries.Count == 1 && primaries[0] == "Oluştur");
            Check("Değiştir… seçilen klasörü yazar",
                G49Pick(dlg, Path.Combine(dir, "Secilen")) && dlg.Directory == Path.Combine(dir, "Secilen"));

            // Aynı ad → (2) önerisi
            string auto = ProjectCreator.AutoName(DateTime.Now);
            DataResult<UserProject> first = ProjectCreator.CreateNew(service, auto + " ", dir + "\\YeniPencere", 0);
            Check("aynı otomatik ad varsa '(2)' önerilir: " + service.SuggestFreeName(auto), first.Success && service.SuggestFreeName(auto) == auto + " (2)");

            // Enter ile oluştur
            dlg.CanvasIndex = 2;
            dlg.ProjectName = "Enter projesi";
            G49Pick(dlg, ProjectCreator.DirectoryOverride);
            G49DialogKey(dlg, Keys.Enter);
            Check("Enter → Oluştur: pencere OK ile kapandı, seçim 9:16 'Enter projesi'", dlg.DialogResult == DialogResult.OK && dlg.Choice.CanvasIndex == 2 && dlg.Choice.Name == "Enter projesi");
            DataResult<UserProject> made = ProjectCreator.CreateNew(service, dlg.Choice.Name, dlg.Choice.Directory, dlg.Choice.CanvasIndex);
            ProjectDocument doc = made.Success ? ProjectFile.Load(made.Data.FilePath).Document : null;
            Check("9:16 seçilince belgenin tuvali 1080x1920 (" + (doc == null ? "?" : doc.Canvas.Width + "x" + doc.Canvas.Height) + ")", doc != null && doc.Canvas.Width == 1080 && doc.Canvas.Height == 1920);
            DataResult<UserProject> wide = ProjectCreator.CreateNew(service, "Yatay", ProjectCreator.DirectoryOverride, 1);
            DataResult<UserProject> sq = ProjectCreator.CreateNew(service, "Kare", ProjectCreator.DirectoryOverride, 3);
            ProjectDocument dw = ProjectFile.Load(wide.Data.FilePath).Document, dq = ProjectFile.Load(sq.Data.FilePath).Document;
            Check("16:9 → 1920x1080, 1:1 → 1080x1080", dw.Canvas.Width == 1920 && dw.Canvas.Height == 1080 && dq.Canvas.Width == 1080 && dq.Canvas.Height == 1080);
            DataResult<UserProject> byVideo = ProjectCreator.CreateNew(service, "Videoya göre", ProjectCreator.DirectoryOverride, 0);
            ProjectDocument dv = ProjectFile.Load(byVideo.Data.FilePath).Document;
            ProjectDocument fresh = ProjectDocument.CreateEmpty(new FrameRate(30, 1));
            Check("'Videoya göre' belgeye dokunmaz (tuval boş belgeyle aynı: " + dv.Canvas.Width + "x" + dv.Canvas.Height + ")", dv.Canvas.Width == fresh.Canvas.Width && dv.Canvas.Height == fresh.Canvas.Height);
            dlg.Dispose();

            // Esc ile vazgeç
            var dlg2 = G49Dlg(service);
            int before = service.ListMine().Count;
            G49DialogKey(dlg2, Keys.Escape);
            Check("Esc → Vazgeç: pencere Cancel ile kapandı, proje oluşmadı", dlg2.DialogResult == DialogResult.Cancel && service.ListMine().Count == before);
            dlg2.Dispose();

            // Hatalar: pencere kapanmaz, satır içi Türkçe hata
            var dlg3 = G49Dlg(service);
            dlg3.ProjectName = "   ";
            bool okEmpty = dlg3.TryCreate();
            Check("boş ad: pencere kapanmadı, satır içi hata: '" + dlg3.ErrorText + "'", !okEmpty && dlg3.DialogResult == DialogResult.None && dlg3.ErrorText.Contains("boş"));
            dlg3.ProjectName = "Enter projesi";
            Check("aynı ad: hata + 'Bunu mu demek istediniz' önerisi", !dlg3.TryCreate() && dlg3.ErrorText.Contains("Bunu mu demek istediniz") && dlg3.ErrorText.Contains("Enter projesi (2)"));
            dlg3.ProjectName = "Yazılamayan";
            string blocker = Path.Combine(dir, "dosya.txt");
            File.WriteAllText(blocker, "x");
            G49Pick(dlg3, Path.Combine(blocker, "altklasor"));   // üst yolu bir DOSYA: klasör oluşturulamaz
            int count = service.ListMine().Count;
            bool okDir = dlg3.TryCreate();
            Check("yazılamayan klasör: pencere kapanmadı, hata 'yazılamıyor' (" + dlg3.ErrorText + "), proje oluşmadı",
                !okDir && dlg3.DialogResult == DialogResult.None && dlg3.ErrorText.Contains("yazılamıyor") && service.ListMine().Count == count);
            Check("bilerek-boz: ProjectCreator geçersiz klasörde dosya/kayıt oluşturmaz", !ProjectCreator.CreateNew(service, "Yazılamayan", Path.Combine(blocker, "altklasor"), 0).Success && service.ListMine().Count == count);

            // bilerek-boz: geçersiz adı kabul eden sahte doğrulayıcı sınamadan DÜŞMELİ
            Func<string, string, Result> fake = (n, d) => Result.Ok();
            Check("bilerek-boz: boş adı kabul eden SAHTE doğrulayıcı sınamadan DÜŞTÜ", !G49RejectsEmptyName(fake, ProjectCreator.DirectoryOverride));
            Check("gerçek doğrulayıcı boş adı reddeder (sınama geçer)", G49RejectsEmptyName(service.ValidateNewProject, ProjectCreator.DirectoryOverride));
            var dlg4 = G49Dlg(service, fake);
            dlg4.ProjectName = "";
            Check("bilerek-boz: sahte doğrulayıcılı pencere boş adla KAPANIR (hatanın yakalanması gerektiği yer)", dlg4.TryCreate() && dlg4.DialogResult == DialogResult.OK);
            dlg4.Dispose();

            // Ekran görüntüleri
            string darkPng = Path.Combine(_dir, "screen_g49_yeni_proje_dark.png");
            string how = SandboxShared.ScreenCapture.Capture(dlg3, darkPng, () => Application.DoEvents());
            Console.WriteLine("   PNG: " + darkPng + "  (" + how + ")");
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Light);
            Application.DoEvents();
            string lightPng = Path.Combine(_dir, "screen_g49_yeni_proje_light.png");
            how = SandboxShared.ScreenCapture.Capture(dlg3, lightPng, () => Application.DoEvents());
            Console.WriteLine("   PNG: " + lightPng + "  (" + how + ")");
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
            dlg3.Dispose();

            UserSettings.SaveLastProjectDirectory(Path.Combine(dir, "Hatirla"));
            Check("son seçilen klasör hatırlanır (ayar dosyasında)", UserSettings.LoadLastProjectDirectory() == Path.Combine(dir, "Hatirla"));
            ProjectCreator.DirectoryOverride = Path.Combine(dir, "Projeler");
            G49Cleanup(uid);
        }

        private static bool G49Pick(NewProjectDialog dlg, string path)
        {
            dlg.PickFolder = start => path;
            dlg.ChangeButton.PerformClick();
            return true;
        }

        // ---------------------------------------------------------------- 1) Son projelerden tek seferlik içe alma

        private static void G49Import(string dir, ProjectService service, int uid)
        {
            Section("G49-1) Son projeler (bilgisayar) → Projelerim'e tek seferlik, sessiz içe alma");
            string oldDir = Path.Combine(dir, "eski");
            Directory.CreateDirectory(oldDir);
            string p1 = Path.Combine(oldDir, "eski bir.vfxproj"), p2 = Path.Combine(oldDir, "eski iki.vfxproj"), gone = Path.Combine(oldDir, "yok.vfxproj");
            ProjectFile.Save(p1, ProjectDocument.CreateEmpty(new FrameRate(30, 1)));
            ProjectFile.Save(p2, ProjectDocument.CreateEmpty(new FrameRate(30, 1)));
            if (File.Exists(UserSettings.FilePath)) File.Delete(UserSettings.FilePath);
            UserSettings.AddRecentProject(gone);
            UserSettings.AddRecentProject(p1);
            UserSettings.AddRecentProject(p2);

            var pf = G49ProjectsWindow();
            Check("içe alma: diskte duran 2 proje kartı geldi, olmayan (yok.vfxproj) gelmedi (" + pf.RowCount + " kart)", pf.RowCount == 2);
            Check("içe alma: durum satırı 'Son projelerinden 2 tanesi Projelerim'e eklendi' (" + pf.StatusText + ")", pf.StatusText.Contains("2 tanesi Projelerim'e eklendi"));
            Check("içe alma: kartlar dosya adından adlandırıldı", pf.Cards.Any(c => c.ProjectName == "eski bir") && pf.Cards.Any(c => c.ProjectName == "eski iki"));
            pf.Close();
            Application.DoEvents();

            var pf2 = G49ProjectsWindow();
            Check("içe alma tek seferlik: ikinci açılışta tekrar eklenmedi, durum satırı boş (" + pf2.RowCount + " kart)", pf2.RowCount == 2 && pf2.StatusText == "");
            pf2.Close();
            Application.DoEvents();
            G49Cleanup(uid);
            File.Delete(UserSettings.FilePath);   // sonraki bölümler boş ayarla başlasın
        }

        // ---------------------------------------------------------------- 2) Yeni proje → Kaydet → sessiz kayıt → kapat → aç

        private static void G49NewAndSave(Media m, string dir, ProjectService service)
        {
            Section("G49-2) Projelerim boş durum, Yeni proje (gerçek fare), editör");
            var pf = G49ProjectsWindow();
            Check("boş durum: kart yok, 'Henüz projen yok — Yeni proje ile başla'", pf.RowCount == 0 && pf.EmptyText != null && pf.EmptyText.Contains("Yeni proje ile başla"));
            List<string> primaries = PrimaryButtons(pf);
            Check("Projelerim'de tek birincil düğme: " + string.Join(", ", primaries), primaries.Count == 1 && primaries[0] == "Yeni proje");

            var sw = Stopwatch.StartNew();
            MessageClick(pf.NewButton);
            bool opened = Pump(() => pf.LastEditor != null && pf.LastEditor.Project.FilePath != null, 8000);
            long openMs = sw.ElapsedMilliseconds;
            EditorForm ed = pf.LastEditor;
            Check("Yeni proje tıkı → editör açık, proje dosyası bağlı (" + openMs + " ms; hedef ≤ 1000)", opened && openMs <= 1000);
            string path = ed.Project.FilePath;
            Check("ad sorulmadı; dosya Projeler klasöründe oluştu: " + Path.GetFileName(path), File.Exists(path) && Path.GetDirectoryName(path) == ProjectCreator.DirectoryOverride);
            List<UserProject> mine = service.ListMine();
            Check("DB kaydı oluştu, otomatik ad 'Proje <gün> <ay> <ss.dd>': " + (mine.Count == 1 ? mine[0].Name : "?"),
                mine.Count == 1 && mine[0].Name.StartsWith("Proje ") && mine[0].FilePath == path && System.Text.RegularExpressions.Regex.IsMatch(mine[0].Name, @"^Proje \d{1,2} \p{L}+ \d\d\.\d\d$"));
            Check("editör 'Video aç…' boş durumunda, kirli değil, başlık proje adı: " + ed.Text,
                ed.EmptyPreviewText != null && !ed.Project.IsDirty && ed.Text.StartsWith(mine[0].Name + " —"));
            Check("bilerek-boz: ad sormayan akışta iletişim kutusu çıkmadı (Aç/Kaydet soruları 0)", ((FakeProjectDialogs)ed.Project.Dialogs).AskSaveCount == 0 && ((FakeProjectDialogs)ed.Project.Dialogs).ErrorCount == 0);

            Section("G49-3) Araç şeridi: görünür Kaydet, ad, 'Video olarak dışa aktar…'");
            Check("Kaydet düğmesi görünür, glif E74E yazı tipinde var", ed.SaveButton.Visible && ed.SaveButton.Glyph == "" && IconGlyphs.IsAvailable(IconGlyphs.Save));
            Check("Kaydet ipucu: '" + ed.SaveButton.ToolTipText + "'", ed.SaveButton.ToolTipText.Contains("Ctrl+S") && ed.SaveButton.ToolTipText.Contains("video oluşturmaz"));
            Check("dışa aktar metni 'Video olarak dışa aktar…'", ed.ExportButton.Text == "Video olarak dışa aktar…");
            List<string> toolbarPrimary = PrimaryButtons(ed.Toolbar);
            Check("araç şeridinde tek birincil: " + string.Join(", ", toolbarPrimary), toolbarPrimary.Count == 1 && toolbarPrimary[0] == "Video olarak dışa aktar…");
            Console.WriteLine("   BİLGİ  editörün tamamındaki birincil düğmeler: " + string.Join(" | ", PrimaryButtons(ed)));
            Check("proje adı düğmesi araç şeridinde: '" + ed.NameButton.Text + "'", ed.NameButton.Visible && ed.NameButton.Text == mine[0].Name);
            Check("araç şeridi: ad düğmesi ile dışa aktar çakışmıyor, hepsi şerit içinde (varsayılan genişlik)", G49ToolbarFits(ed));

            Section("G49-4) Sessiz otomatik kayıt (3 sn) + küçük resim");
            Done(ed.OpenVideoAsync(m.Path));
            ed.Player.Seek(45);
            Pump(() => ed.Preview.ShownFrame == 45, 4000);
            ed.Transport.UpdateFromPlayer();
            long playheadMs = ed.Transport.PlayheadMs;
            int saves0 = ed.Project.SaveCount;
            sw.Restart();
            Execute(ed, "addEffect", new JObject { ["effect"] = "shake", ["startMs"] = 300, ["seed"] = 11 });
            Check("değişiklik sonrası kirli (yıldızlı başlık)", ed.Project.IsDirty && ed.Text.Contains("*"));
            bool inFile = Pump(() => FileHasEffects(path, 1), 8000);
            long fileMs = sw.ElapsedMilliseconds;
            Check("3 sn sonra efekt dosyada (" + fileMs + " ms; hedef 2000–4000)", inFile && fileMs >= 2000 && fileMs <= 4000);
            Check("sessiz kayıttan sonra kirli değil, başlıkta yıldız yok, Kaydet'e basılmadı", !ed.Project.IsDirty && !ed.Text.Contains("*") && ed.Project.SaveCount > saves0);
            Check("yan dosya birikmedi (.bak/.tmp yok) ve kurtarma kopyası yazılmadı",
                !File.Exists(path + ".bak") && !File.Exists(path + ".tmp")
                && (!Directory.Exists(ProjectController.AutosaveDirectory) || !Directory.GetFiles(ProjectController.AutosaveDirectory, "*.vfxproj").Any(f => Path.GetFileName(f).StartsWith(Path.GetFileNameWithoutExtension(path).Substring(0, 6)))));
            Pump(() => ed.Project.LastThumbnailTask != null && ed.Project.LastThumbnailTask.IsCompleted, 15000);
            string thumb = ProjectService.ThumbnailPathFor(path);
            bool thumbOk = Pump(() => File.Exists(thumb) && service.ListMine()[0].ThumbnailPath == thumb, 5000);
            int thumbH = 0;
            if (File.Exists(thumb)) using (var img = Image.FromStream(new MemoryStream(File.ReadAllBytes(thumb)))) thumbH = img.Height;
            Check("küçük resim dosyası oluştu (<proje>.thumb.png, yükseklik " + thumbH + " ≤ 240) ve DB'ye yazıldı", thumbOk && thumbH > 0 && thumbH <= 240);
            UserProject rec = service.ListMine()[0];
            Check("DB'de süre ve tuval güncel (" + rec.DurationMs + " ms, " + rec.CanvasWidth + "x" + rec.CanvasHeight + ")", rec.DurationMs.HasValue && Math.Abs(rec.DurationMs.Value - m.DurationMs) <= 100 && rec.CanvasWidth > 0 && rec.UpdatedAt.HasValue);

            Section("G49-5) Kaydet düğmesi: gerçek fare zinciri, 1 tık = 1 kayıt");
            Execute(ed, "addMarker", new JObject { ["atMs"] = 700, ["label"] = "elle" });
            int s1 = ed.Project.SaveCount;
            // Gerçek tık imlecin fiziksel yerine bağlı olabilir: önce imleci düğmenin ortasına taşı ve konumu doğrula.
            Point oldCursor49 = Cursor.Position;
            Point saveCenter = ed.SaveButton.PointToScreen(new Point(ed.SaveButton.Width / 2, ed.SaveButton.Height / 2));
            bool cursorOk = TryPlaceCursor(saveCenter);
            Check("bilerek-boz: ekran dışı bir konuma imleç taşıma 'başarısız' sayılır (doğrulama yakalıyor)", !TryPlaceCursor(new Point(-32000, -32000)));
            if (!TryPlaceCursor(saveCenter)) cursorOk = false;
            int clicks = CountClicks(ed.SaveButton);
            if (cursorOk)
            {
                Check("Kaydet düğmesine gerçek tık = Click TAM 1 (" + clicks + ")", clicks == 1);
                Check("1 tık = 1 kayıt (SaveCount " + s1 + " → " + ed.Project.SaveCount + "), hemen temiz", ed.Project.SaveCount == s1 + 1 && !ed.Project.IsDirty && FileHasMarkers(path, 1));
            }
            else
            {
                // Editör ekran dışında (-32000) ya da ekran kilitli: fiziksel imleç yerleştirilemez → "gerçek fare" iddiası YAZILMAZ.
                Console.WriteLine("  BİLGİ  G49-5 fiziksel imleç tıkı atlandı: imleç düğmenin ortasına taşınamadı (editör ekran dışında ya da ekran kilitli); yalnız pencere mesajı tıkı denendi.");
                Check("(mesaj tıkı, fiziksel imleçsiz) Kaydet: Click TAM 1 (" + clicks + ") ve 1 kayıt (SaveCount " + s1 + " → " + ed.Project.SaveCount + "), temiz",
                    clicks == 1 && ed.Project.SaveCount == s1 + 1 && !ed.Project.IsDirty && FileHasMarkers(path, 1));
            }
            SetCursorPos(oldCursor49.X, oldCursor49.Y);
            Pump(() => false, 3600);
            Check("kayıttan sonra 3 sn sessiz kayıt ikinci kez yazmadı (SaveCount " + ed.Project.SaveCount + ")", ed.Project.SaveCount == s1 + 1);
            Check("bilerek-boz: temiz belgede Kaydet'e basmak dosyayı bozmaz (aynı içerik)", ProjectFile.Load(path).Document.ToJson() == ed.Session.Document.ToJson());

            Section("G49-6) Proje adı: tıkla = yeniden adlandır");
            ed.AskName = (t, l, i) => "Yeni Ad G49";
            MessageClick(ed.NameButton);
            Application.DoEvents();
            Check("ad düğmesi + başlık + DB yeni ad: " + ed.NameButton.Text, ed.NameButton.Text == "Yeni Ad G49" && ed.Text.StartsWith("Yeni Ad G49") && service.ListMine()[0].Name == "Yeni Ad G49");
            ed.AskName = (t, l, i) => "";
            MessageClick(ed.NameButton);
            Application.DoEvents();
            Check("bilerek-boz: boş ad reddedildi, ad aynı, hata durum çubuğunda (" + ed.StatusText + ")", ed.NameButton.Text == "Yeni Ad G49" && service.ListMine()[0].Name == "Yeni Ad G49" && ed.StatusText.Contains("boş"));
            ed.AskName = (t, l, i) => null;
            MessageClick(ed.NameButton);
            Check("iptal edilince ad aynı", ed.NameButton.Text == "Yeni Ad G49");
            string longName = new string('u', 101);
            ed.AskName = (t, l, i) => longName;
            MessageClick(ed.NameButton);
            Check("bilerek-boz: 101 karakter ad reddedildi", service.ListMine()[0].Name == "Yeni Ad G49" && ed.StatusText.Contains("100"));

            Section("G49-7) Kapanışta soru yok; veri kaybı yok");
            Execute(ed, "addMarker", new JObject { ["atMs"] = 1500, ["label"] = "son" });   // 3 sn dolmadan kapanacak
            string expectedJson = ed.Session.Document.ToJson();
            string expectedDescribe = ed.Session.DescribeProject();
            ed.Transport.UpdateFromPlayer();
            long closePlayhead = ed.Transport.PlayheadMs;
            FakeProjectDialogs dlg = (FakeProjectDialogs)ed.Project.Dialogs;
            int ask0 = dlg.AskSaveCount;
            Check("kapatmadan önce kirli", ed.Project.IsDirty);
            UserClose(ed);
            Pump(() => ed.IsDisposed, 5000);
            Check("X ile kapandı, 'Kaydedilsin mi?' SORULMADI (" + (dlg.AskSaveCount - ask0) + " soru), hata yok", ed.IsDisposed && dlg.AskSaveCount == ask0 && dlg.ErrorCount == 0);
            Check("kapanışta değişiklik dosyaya yazıldı (veri kaybı yok)", ProjectFile.Load(path).Document.ToJson() == expectedJson);
            Check("kurtarma kopyası kalmadı", !Directory.Exists(ProjectController.AutosaveDirectory) || !Directory.GetFiles(ProjectController.AutosaveDirectory, "*.vfxproj").Any(f => Path.GetFileName(f).StartsWith("Yeni Ad G49")));
            Check("Projelerim listesi editör kapanınca yenilendi: 'az önce düzenlendi', süre ve tuval kartta",
                Pump(() => pf.Cards.Count == 1 && pf.Cards[0].Subtitle == "az önce düzenlendi", 3000) && pf.Cards[0].Details.StartsWith("00:04") && pf.Cards[0].Details.Contains(":"));
            Check("kartta küçük resim yüklendi (arka planda)", Pump(() => pf.ThumbnailsLoaded && pf.Cards[0].HasThumbnail, 5000));

            Section("G49-8) Kaldığın yerden devam: karta gerçek tık → aynı proje");
            MessageClick(pf.Cards[0]);
            bool reopened = Pump(() => pf.LastEditor != null && !ReferenceEquals(pf.LastEditor, ed) && pf.LastEditor.Session.Document.Media != null, 15000);
            EditorForm ed2 = pf.LastEditor;
            Check("karta tık → yeni editör açıldı, video yüklü", reopened);
            Pump(() => ed2.Transport.PlayheadMs == closePlayhead, 4000);
            ed2.Transport.UpdateFromPlayer();
            Check("belge birebir aynı (efekt + işaretler), kirli değil", ed2.Session.Document.ToJson() == expectedJson && ed2.Session.DescribeProject() == expectedDescribe && !ed2.Project.IsDirty);
            Check("proje adı aynı: " + ed2.NameButton.Text, ed2.NameButton.Text == "Yeni Ad G49" && ed2.Text.StartsWith("Yeni Ad G49"));
            Check("oynatma kafası aynı (" + closePlayhead + " ms → " + ed2.Transport.PlayheadMs + " ms; ilk açılışta kaydedilen konum)", ed2.Transport.PlayheadMs == closePlayhead && closePlayhead > 0);
            Check("geri al geçmişi boş (yeni oturum), efekt yerinde: " + ed2.Session.Document.EffectsTrack.Items.Count, ed2.Session.Document.EffectsTrack.Items.Count == 1 && !ed2.Session.CanUndo);
            ed2.Close();
            Application.DoEvents();
            pf.Close();
            Application.DoEvents();

            Section("G49-9) Ana menüdeki 'Video Editörü' (parametresiz kurucu): ad sormadan yeni proje");
            int before = service.ListMine().Count;
            var auto = new TestAutoEditor { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-32000, -32000) };
            auto.Show();
            bool autoOk = Pump(() => auto.Project.FilePath != null, 8000);
            Check("new EditorForm() oturum açıkken kendiliğinden yeni proje oluşturdu (dosya + kayıt)", autoOk && File.Exists(auto.Project.FilePath) && service.ListMine().Count == before + 1);
            auto.Close();
            Application.DoEvents();
        }

        /// <summary>Uygulamanın parametresiz kurucusunu (ana menü) kullanan editör; engelleyici pencere açmaz.</summary>
        private sealed class TestAutoEditor : EditorForm
        {
            public TestAutoEditor() : base()
            {
                Project.Dialogs = new FakeProjectDialogs();
            }

            protected override void ShowBlockingError(string message) { _failed++; Console.WriteLine("  KALDI  engelleyici hata: " + message); }
        }

        /// <summary>Araç şeridindeki Kaydet, ad ve dışa aktar düğmeleri şeridin içinde ve birbirine binmiyor (farklı kapsayıcılarda: ekran koordinatı).</summary>
        private static bool G49ToolbarFits(EditorForm ed)
        {
            Rectangle bar = ed.Toolbar.RectangleToScreen(ed.Toolbar.ClientRectangle);
            Rectangle save = ed.SaveButton.RectangleToScreen(ed.SaveButton.ClientRectangle);
            Rectangle name = ed.NameButton.RectangleToScreen(ed.NameButton.ClientRectangle);
            Rectangle export = ed.ExportButton.RectangleToScreen(ed.ExportButton.ClientRectangle);
            Rectangle theme = ed.ThemeButton.RectangleToScreen(ed.ThemeButton.ClientRectangle);
            return bar.Contains(save) && bar.Contains(name) && bar.Contains(export) && bar.Contains(theme)
                && !name.IntersectsWith(export) && !save.IntersectsWith(export) && !name.IntersectsWith(theme);
        }

        private static bool FileHasEffects(string path, int count)
        {
            try
            {
                ProjectLoadResult r = ProjectFile.Load(path);
                return r.Success && r.Document.EffectsTrack.Items.Count >= count;
            }
            catch (Exception) { return false; }
        }

        /// <summary>İmleci ekran noktasına taşır ve gerçekten orada olduğunu doğrular (kilitli ekranda false).</summary>
        private static bool TryPlaceCursor(Point p)
        {
            SetCursorPos(p.X, p.Y);
            Application.DoEvents();
            return Cursor.Position == p;
        }

        private static bool FileHasMarkers(string path, int count)
        {
            try
            {
                ProjectLoadResult r = ProjectFile.Load(path);
                return r.Success && r.Document.Markers.Count >= count;
            }
            catch (Exception) { return false; }
        }

        // ---------------------------------------------------------------- 3) Projelerim penceresi

        private static void G49Window(string dir, ProjectService service, int uid)
        {
            Section("G49-10) Projelerim: kartlar, arama, sağ tık menüsü, yeniden adlandır, kopya, sil");
            G49Cleanup(uid);
            var now = DateTime.Now;
            UserProject a = ProjectCreator.CreateNew(service, now.AddMinutes(-3)).Data;
            UserProject b = ProjectCreator.CreateNew(service, now.AddMinutes(-2)).Data;
            UserProject c = ProjectCreator.CreateNew(service, now.AddMinutes(-1)).Data;
            service.Rename(a.ProjectId, "Alfa klip");
            service.Rename(b.ProjectId, "Beta klip");
            service.Rename(c.ProjectId, "Çılgın İstanbul");
            var pf = G49ProjectsWindow();
            Check("3 proje = 3 kart", pf.RowCount == 3);
            Check("en son açılan/oluşturulan üstte", pf.Cards[0].ProjectName == "Çılgın İstanbul");
            pf.ReloadList("klip");
            Check("arama süzgeci 'klip' → 2 kart", pf.RowCount == 2);
            pf.ReloadList("İSTANBUL");
            Check("arama büyük/küçük harf duyarsız ('İSTANBUL' → Çılgın İstanbul)", pf.RowCount == 1 && pf.Cards[0].ProjectName == "Çılgın İstanbul");
            pf.ReloadList("zzz-yok");
            Check("bilerek-boz: eşleşmeyen arama 0 kart, 'eşleşen proje yok' (" + pf.EmptyText + ")", pf.RowCount == 0 && pf.EmptyText != null && pf.EmptyText.Contains("eşleşen proje yok"));
            pf.ReloadList("");
            Check("arama temizlenince 3 kart", pf.RowCount == 3);

            // Sağ tık (gerçek fare mesajı) → menü
            ProjectCard card = pf.Cards.First(x => x.ProjectName == "Alfa klip");
            SendMessage(card.Handle, WM_RBUTTONDOWN_, IntPtr.Zero, Lp(card.Width / 2, card.Height / 2));
            SendMessage(card.Handle, WM_RBUTTONUP_, IntPtr.Zero, Lp(card.Width / 2, card.Height / 2));
            Application.DoEvents();
            string[] items = pf.Menu.Items.OfType<ToolStripMenuItem>().Select(i => i.Text).ToArray();
            Check("sağ tık menüsü: " + string.Join(" · ", items),
                items.SequenceEqual(new[] { "Aç", "Yeniden adlandır", "Kopyasını oluştur", "Klasörde göster", "Sil…" }));
            pf.Menu.Close();

            string revealed = null;
            pf.RevealInExplorer = p => revealed = p;
            pf.Menu.Items.OfType<ToolStripMenuItem>().First(i => i.Text == "Klasörde göster").PerformClick();
            Check("'Klasörde göster' proje dosyasının yolunu verir", revealed == a.FilePath);

            pf.AskName = (t, l, i) => "Alfa yeni";
            pf.Menu.Items.OfType<ToolStripMenuItem>().First(i => i.Text == "Yeniden adlandır").PerformClick();
            Check("menüden yeniden adlandır: kart 'Alfa yeni' oldu", pf.Cards.Any(x => x.ProjectName == "Alfa yeni") && !pf.Cards.Any(x => x.ProjectName == "Alfa klip"));
            Result dupName = pf.ApplyRename(pf.Cards.First(x => x.ProjectName == "Alfa yeni").Project, "beta klip");
            Check("bilerek-boz: başka projenin adı reddedildi, 'Bunu mu demek istediniz' önerisi (" + dupName.Message + ")",
                !dupName.Success && dupName.Message.Contains("Bunu mu demek istediniz") && pf.Cards.Any(x => x.ProjectName == "Alfa yeni"));

            UserProject alfa = pf.Cards.First(x => x.ProjectName == "Alfa yeni").Project;
            File.WriteAllText(ProjectService.ThumbnailPathFor(alfa.FilePath), "png");
            DataResult<UserProject> copy = pf.Duplicate(alfa);
            Check("kopyasını oluştur: yeni kart 'Alfa yeni (kopya)', dosyası ayrı ve var", copy.Success && copy.Data.Name == "Alfa yeni (kopya)" && File.Exists(copy.Data.FilePath) && copy.Data.FilePath != alfa.FilePath && pf.RowCount == 4);

            pf.AskDelete = (p, exists) => DeleteChoice.Cancel;
            Result cancelled = pf.Delete(copy.Data);
            Check("bilerek-boz: silme iptal → proje ve dosyası yerinde", !cancelled.Success && File.Exists(copy.Data.FilePath) && pf.RowCount == 4);
            pf.AskDelete = (p, exists) => DeleteChoice.ListOnly;
            pf.Delete(copy.Data);
            Check("silme (yalnız listeden): kart gitti, dosya yerinde", pf.RowCount == 3 && File.Exists(copy.Data.FilePath));
            pf.AskDelete = (p, exists) => DeleteChoice.WithFile;
            pf.Delete(alfa);
            Check("silme (dosyayı da): kart gitti, .vfxproj ve küçük resim artık yerinde değil", pf.RowCount == 2 && !File.Exists(alfa.FilePath) && !File.Exists(ProjectService.ThumbnailPathFor(alfa.FilePath)));

            // Dosyası olmayan kayıt
            UserProject beta = pf.Cards.First(x => x.ProjectName == "Beta klip").Project;
            File.Delete(beta.FilePath);
            pf.ReloadList();
            ProjectCard missing = pf.Cards.First(x => x.ProjectName == "Beta klip");
            Check("dosyası diskte olmayan kart 'dosya bulunamadı' işaretli", missing.FileMissing);
            pf.BuildMenu(missing);
            ToolStripMenuItem openItem = pf.Menu.Items.OfType<ToolStripMenuItem>().First(i => i.Text == "Aç");
            string[] missingItems = pf.Menu.Items.OfType<ToolStripMenuItem>().Select(i => i.Text).ToArray();
            Check("dosyasız kartta Aç/Kopyala kapalı; 'Yerini göster' ve 'Listeden kaldır' var", !openItem.Enabled && missingItems.Contains("Yerini göster") && missingItems.Contains("Listeden kaldır"));
            EditorForm none = null;
            var openTask = pf.OpenProjectAsync(beta);
            Done(openTask);
            none = openTask.Result;
            Check("bilerek-boz: dosyasız projeyi açma denemesi editör açmaz, durum 'bulunamadı' (" + pf.StatusText + ")", none == null && pf.StatusText.Contains("bulunamadı"));
            pf.AskDelete = (p, exists) => DeleteChoice.ListOnly;
            pf.Delete(beta);
            Check("'Listeden kaldır' ile kayıt silindi", pf.Cards.All(x => x.ProjectName != "Beta klip"));

            // Tüm projeleri sil → boş durum
            foreach (UserProject p in service.ListMine()) service.Delete(p.ProjectId, false);
            pf.ReloadList();
            Check("hepsi silinince boş durum yeniden görünür", pf.RowCount == 0 && pf.EmptyText != null && pf.EmptyText.Contains("Yeni proje ile başla"));
            pf.Close();
            Application.DoEvents();
        }

        // ---------------------------------------------------------------- 5) 50 proje: açılış hızı

        private static void G49Many(string dir, ProjectService service, int uid)
        {
            Section("G49-12) 50 proje: Projelerim ≤ 1 sn açılır");
            G49Cleanup(uid);
            string many = Path.Combine(dir, "cok");
            Directory.CreateDirectory(many);
            for (int i = 0; i < 50; i++)
            {
                string path = Path.Combine(many, "p" + i + ".vfxproj");
                ProjectFile.Save(path, ProjectDocument.CreateEmpty(new FrameRate(30, 1)));
                DataResult<UserProject> r = service.Create("Proje " + i, path);
                string thumb = ProjectService.ThumbnailPathFor(path);
                using (var bmp = new Bitmap(427, 240)) { using (var g = Graphics.FromImage(bmp)) g.Clear(Color.FromArgb(20 + i * 4, 80, 160)); bmp.Save(thumb, ImageFormat.Png); }
                service.UpdateInfo(r.Data.ProjectId, 1000 * (i + 1), 1920, 1080, thumb);
            }
            var sw = Stopwatch.StartNew();
            var pf = G49ProjectsWindow();
            long shown = sw.ElapsedMilliseconds;
            bool thumbs = Pump(() => pf.ThumbnailsLoaded, 10000);
            Check("50 proje → 50 kart, pencere " + shown + " ms'de açıldı (hedef ≤ 1000), küçük resimler sonradan (" + sw.ElapsedMilliseconds + " ms)", pf.RowCount == 50 && shown <= 1000 && thumbs);
            pf.Close();
            Application.DoEvents();
            G49Cleanup(uid);
        }

        // ---------------------------------------------------------------- 4) Ekran görüntüleri (iki tema)

        private static void G49Screens(Media m, string dir, ProjectService service, int uid)
        {
            Section("G49-11) Ekran görüntüleri: Projelerim ve editör araç şeridi, koyu + açık");
            G49Cleanup(uid);
            // Çeşitli oranlarda ve süreli küçük resimleri olan 6 proje (yatay, dikey, kare, dosyasız, boş)
            var specs = new[]
            {
                new { Name = "Yaz tatili klibi", W = 1920, H = 1080, Ms = 12000, Thumb = true },
                new { Name = "Dikey kısa video", W = 1080, H = 1920, Ms = 45000, Thumb = true },
                new { Name = "Kare gönderi", W = 1080, H = 1080, Ms = 8000, Thumb = true },
                new { Name = "Çok uzun bir proje adı taşmayı denesin", W = 1920, H = 1080, Ms = 3725000, Thumb = true },
                new { Name = "Henüz boş proje", W = 1080, H = 1920, Ms = -1, Thumb = false },
                new { Name = "Dosyası silinmiş", W = 1920, H = 1080, Ms = 5000, Thumb = true }
            };
            var rnd = new Random(49);
            int idx = 0;
            foreach (var s in specs)
            {
                DataResult<UserProject> r = ProjectCreator.CreateNew(service, DateTime.Now.AddMinutes(-60 * idx - 5));
                service.Rename(r.Data.ProjectId, s.Name);
                string thumb = null;
                if (s.Thumb)
                {
                    thumb = ProjectService.ThumbnailPathFor(r.Data.FilePath);
                    int tw = s.W >= s.H ? 427 : 135, th = s.W >= s.H ? (s.W == s.H ? 427 : 240) : 240;
                    if (s.W == s.H) { tw = 240; th = 240; }
                    using (var bmp = new Bitmap(tw, th))
                    using (var g = Graphics.FromImage(bmp))
                    {
                        using (var br = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, 0, tw, th), Color.FromArgb(40 + idx * 25, 90, 200 - idx * 20), Color.FromArgb(230, 120 + idx * 15, 60), 45f))
                            g.FillRectangle(br, 0, 0, tw, th);
                        using (var pen = new Pen(Color.FromArgb(120, 255, 255, 255), 3))
                            for (int k = 0; k < 4; k++) g.DrawEllipse(pen, rnd.Next(0, tw / 2), rnd.Next(0, th / 2), tw / 3, th / 3);
                        bmp.Save(thumb, ImageFormat.Png);
                    }
                }
                service.UpdateInfo(r.Data.ProjectId, s.Ms < 0 ? (int?)null : s.Ms, s.W, s.H, thumb);
                if (s.Name == "Dosyası silinmiş") File.Delete(r.Data.FilePath);
                idx++;
            }

            var pf = G49ProjectsWindow();
            pf.ClientSize = new Size(pf.ClientSize.Width, 620);
            Check("6 kart; ilk kartlarda küçük resimler yüklendi", pf.RowCount == 6 && Pump(() => pf.ThumbnailsLoaded, 5000));
            ProjectCard longCard = pf.Cards.First(x => x.ProjectName.StartsWith("Çok uzun"));
            Check("süre biçimi: 3725 sn → '1:02:05', dikey tuval '9:16', kare '1:1'",
                longCard.Details.StartsWith("1:02:05") && pf.Cards.First(x => x.ProjectName == "Dikey kısa video").Details.EndsWith("9:16")
                && pf.Cards.First(x => x.ProjectName == "Kare gönderi").Details.EndsWith("1:1") && pf.Cards.First(x => x.ProjectName == "Henüz boş proje").Details.StartsWith("video yok"));
            // Sabit "şimdi" (öğlen): gerçek saat gece yarısına yakınken "2 saat önce" → "dün" olmasın.
            DateTime fixedNow = new DateTime(2026, 6, 15, 12, 0, 0);
            Check("bilerek-boz: gece yarısına yakın 'şimdi' ile 2 saat öncesi 'dün' olur (sabit saat bu yüzden gerekli)",
                !ProjectCard.RelativeTime(new DateTime(2026, 6, 14, 23, 0, 0), new DateTime(2026, 6, 15, 1, 0, 0)).EndsWith("saat önce")
                && ProjectCard.RelativeTime(fixedNow.AddHours(-2).AddMinutes(-1), fixedNow).EndsWith("saat önce"));
            Check("bağıl zaman: 5 dk / 2 saat / dün / 3 gün / bir haftadan eski",
                ProjectCard.RelativeTime(fixedNow.AddMinutes(-5), fixedNow) == "5 dakika önce"
                && ProjectCard.RelativeTime(fixedNow.AddHours(-2).AddMinutes(-1), fixedNow) == "2 saat önce"
                && ProjectCard.RelativeTime(DateTime.Today.AddDays(-1).AddHours(12), DateTime.Today.AddHours(9)) == "dün"
                && ProjectCard.RelativeTime(fixedNow.AddDays(-3), fixedNow) == "3 gün önce"
                && ProjectCard.RelativeTime(new DateTime(2025, 11, 3, 9, 0, 0), new DateTime(2026, 1, 20)) == "3 Kasım 2025");
            string darkPng = Path.Combine(_dir, "screen_g49_projelerim_dark.png");
            string how = SandboxShared.ScreenCapture.Capture(pf, darkPng, () => Application.DoEvents());
            Console.WriteLine("   PNG: " + darkPng + "  (" + how + ")");
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Light);
            Application.DoEvents();
            string lightPng = Path.Combine(_dir, "screen_g49_projelerim_light.png");
            how = SandboxShared.ScreenCapture.Capture(pf, lightPng, () => Application.DoEvents());
            Console.WriteLine("   PNG: " + lightPng + "  (" + how + ")");
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
            pf.Close();
            Application.DoEvents();

            // Editör araç şeridi (Kaydet + proje adı + dışa aktar) iki temada, en küçük genişlikte de
            var pf2 = G49ProjectsWindow();
            pf2.OpenProjectAsync(pf2.Cards.First(c => c.ProjectName == "Yaz tatili klibi").Project);
            Pump(() => pf2.LastEditor != null && pf2.LastEditor.Project.FilePath != null, 5000);
            EditorForm ed = pf2.LastEditor;
            Done(ed.OpenVideoAsync(m.Path));
            ed.Size = ed.MinimumSize;
            Application.DoEvents();
            Check("en küçük pencerede (" + ed.Width + " px) araç şeridi taşmıyor: Kaydet, ad ve dışa aktar görünür", G49ToolbarFits(ed));
            string edDark = Path.Combine(_dir, "screen_g49_editor_dark.png");
            how = SandboxShared.ScreenCapture.Capture(ed, edDark, () => Application.DoEvents());
            Console.WriteLine("   PNG: " + edDark + "  (" + how + ")");
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Light);
            Application.DoEvents();
            string edLight = Path.Combine(_dir, "screen_g49_editor_light.png");
            how = SandboxShared.ScreenCapture.Capture(ed, edLight, () => Application.DoEvents());
            Console.WriteLine("   PNG: " + edLight + "  (" + how + ")");
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
            ed.Close();
            Application.DoEvents();
            pf2.Close();
            Application.DoEvents();
        }
    }
}
