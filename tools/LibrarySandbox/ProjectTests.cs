using System;
using System.Data.SqlClient;
using System.IO;
using System.Linq;
using MyProject.BLL;
using MyProject.DAL;
using MyProject.Entities;
using MyProject.Helpers;

namespace LibrarySandbox
{
    internal delegate void CheckFn(string name, bool ok, string detail = null);

    /// <summary>G49: ProjectService (Projelerim) — CRUD, sahiplik, ad çakışması önerisi, audit, dosya silme.</summary>
    internal static class ProjectTests
    {
        public static void Run(int a, int b, string emailA, string emailB, CheckFn check)
        {
            string dir = Path.Combine(Path.GetTempPath(), "LibrarySandbox_G49_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(dir);
            try
            {
                RunIn(dir, a, b, emailA, emailB, check);
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
                CurrentSession.Clear();
            }
        }

        private static void RunIn(string dir, int a, int b, string emailA, string emailB, CheckFn check)
        {
            var svc = new ProjectService();
            CurrentSession.Start(a, emailA, "Library", "Sandbox", "User");

            string pathA1 = Path.Combine(dir, "a1.vfxproj");
            File.WriteAllText(pathA1, "{}");
            File.WriteAllText(ProjectService.ThumbnailPathFor(pathA1), "png");

            // --- Ekle / listele
            var c1 = svc.Create("  Birinci  ", pathA1);
            check("G49 Create: proje oluştu, ad kırpıldı", c1.Success && c1.Data.Name == "Birinci" && c1.Data.UserId == a, c1.Message);
            check("G49 Create: LastOpenedAt/CreatedAt dolu", c1.Success && c1.Data.LastOpenedAt.HasValue, c1.Message);
            var again = svc.Create("Başka ad", pathA1);
            check("G49 Create: aynı yol ikinci kez eklenmez (aynı kayıt döner)", again.Success && c1.Success && again.Data.ProjectId == c1.Data.ProjectId, again.Message);
            check("G49 ListMine: 1 proje", svc.ListMine().Count == 1);

            var bad = svc.Create("Yanlış", Path.Combine(dir, "x.txt"));
            check("G49 Create: .vfxproj olmayan uzantı reddedildi", !bad.Success && bad.Message.Contains(".vfxproj"), bad.Message);
            check("G49 Create: boş ad reddedildi", !svc.Create("   ", Path.Combine(dir, "e.vfxproj")).Success);
            var longName = svc.Create(new string('x', 101), Path.Combine(dir, "l.vfxproj"));
            check("G49 Create: 101 karakter ad reddedildi (sınır 100 mesajda)", !longName.Success && longName.Message.Contains("100"), longName.Message);

            // --- Ad çakışması: "bunu mu demek istediniz"
            var dup = svc.Create("birinci", Path.Combine(dir, "a2.vfxproj"));
            check("G49 ad çakışması (büyük/küçük harf duyarsız) reddedildi, 'birinci (2)' önerildi",
                !dup.Success && dup.Message.Contains("Bunu mu demek istediniz") && dup.Message.Contains("birinci (2)"), dup.Message);
            string pathA2 = Path.Combine(dir, "a2.vfxproj");
            File.WriteAllText(pathA2, "{}");
            var c2 = svc.Create("Birinci (2)", pathA2);
            check("G49 önerilen ad kabul edilir; sonraki öneri (3)", c2.Success && svc.SuggestFreeName("Birinci") == "Birinci (3)", c2.Message);

            // --- Yeniden adlandır
            var ren = svc.Rename(c1.Data.ProjectId, "Yeni Ad");
            check("G49 Rename: yeniden adlandırıldı", ren.Success && svc.Get(c1.Data.ProjectId).Data.Name == "Yeni Ad", ren.Message);
            check("G49 Rename: kendi adına dönmek çakışma sayılmaz", svc.Rename(c1.Data.ProjectId, "Yeni Ad").Success);
            check("G49 Rename: başka projenin adı çakışma", !svc.Rename(c1.Data.ProjectId, "Birinci (2)").Success);

            // --- Kayıt bilgisi + Touch
            var upd = svc.UpdateInfo(c1.Data.ProjectId, 12000, 1080, 1920, ProjectService.ThumbnailPathFor(pathA1));
            var got = svc.Get(c1.Data.ProjectId).Data;
            check("G49 UpdateInfo: süre/tuval/küçük resim/UpdatedAt yazıldı",
                upd.Success && got.DurationMs == 12000 && got.CanvasWidth == 1080 && got.CanvasHeight == 1920
                && got.ThumbnailPath != null && got.UpdatedAt.HasValue, upd.Message);
            svc.UpdateInfo(c1.Data.ProjectId, 13000, 1080, 1920, null);
            check("G49 UpdateInfo: küçük resim null verilince eskisi korunur", svc.Get(c1.Data.ProjectId).Data.ThumbnailPath != null);
            var before = svc.Get(c1.Data.ProjectId).Data.LastOpenedAt;
            System.Threading.Thread.Sleep(30);
            svc.Touch(c1.Data.ProjectId);
            var after = svc.Get(c1.Data.ProjectId).Data.LastOpenedAt;
            check("G49 Touch: LastOpenedAt ilerledi", before.HasValue && after.HasValue && after.Value > before.Value);
            check("G49 ListMine: en son açılan üstte", svc.ListMine()[0].ProjectId == c1.Data.ProjectId);
            // Turkish_CI_AS'ta i/I eşleşmez (tr tuzağı); bu yüzden büyük/küçük harf denemesi yalnız uzantıda
            var byPath = svc.GetByPath(pathA1);
            check("G49 GetByPath: bulundu (büyük/küçük harf duyarsız)", byPath.Success && byPath.Data != null
                && svc.GetByPath(Path.ChangeExtension(pathA1, ".VFXPROJ")).Data != null);
            check("G49 GetByPath: olmayan yol → Success, Data null", svc.GetByPath(Path.Combine(dir, "yok.vfxproj")).Data == null);

            // --- Sahiplik: B kullanıcısı A'nın projesine dokunamaz
            CurrentSession.Start(b, emailB, "Library", "Sandbox", "User");
            check("G49 sahiplik: B'nin listesinde A'nın projesi yok", svc.ListMine().Count == 0);
            check("G49 sahiplik: B, A'nın projesini okuyamaz", !svc.Get(c1.Data.ProjectId).Success);
            check("G49 sahiplik: B yeniden adlandıramaz", !svc.Rename(c1.Data.ProjectId, "Ele geçirildi").Success);
            check("G49 sahiplik: B Touch/UpdateInfo yapamaz", !svc.Touch(c1.Data.ProjectId).Success
                && !svc.UpdateInfo(c1.Data.ProjectId, 1, 1, 1, null).Success);
            var delByB = svc.Delete(c1.Data.ProjectId, true);
            check("G49 sahiplik: B silemez, dosya yerinde", !delByB.Success && File.Exists(pathA1) && delByB.Message == "Kayıt bulunamadı ya da erişim izniniz yok.", delByB.Message);
            check("G49 sahiplik: B aynı ada sahip olabilir (ad kullanıcıya özel)", svc.Create("Yeni Ad", Path.Combine(dir, "b1.vfxproj")).Success);
            CurrentSession.Start(a, emailA, "Library", "Sandbox", "User");
            check("G49 sahiplik: A'nın projesi sağlam (adı değişmedi)", svc.Get(c1.Data.ProjectId).Data.Name == "Yeni Ad");

            // --- bilerek-boz: SQL'de sahiplik koşulunu atlayan sahte depo sahiplik kontrolünden DÜŞMELİ, gerçek depo GEÇMELİ
            bool realHolds = OwnershipHolds(a, b, dir, (id, user) => new ProjectRepository().Delete(id, user));
            bool unsafeHolds = OwnershipHolds(a, b, dir, (id, user) => DbConnectionFactory.ExecuteNonQuery(
                "DELETE FROM Projects WHERE ProjectId = @Id;", new[] { new SqlParameter("@Id", id) }));
            check("G49 sahiplik denetimi: gerçek depo (WHERE UserId) başkasının satırını silmez", realHolds);
            check("bilerek-boz: sahiplik koşulunu atlayan sahte depo sahiplik denetiminden DÜŞTÜ", !unsafeHolds);

            // --- Silme: yalnız listeden
            CurrentSession.Start(a, emailA, "Library", "Sandbox", "User");
            var keep = svc.Delete(c2.Data.ProjectId, false);
            check("G49 Delete(deleteFile:false): listeden çıktı, dosya yerinde", keep.Success && File.Exists(pathA2)
                && !svc.ListMine().Any(p => p.ProjectId == c2.Data.ProjectId), keep.Message);

            // --- Silme: dosya Geri Dönüşüm Kutusu'na
            var del = svc.Delete(c1.Data.ProjectId, true);
            check("G49 Delete(deleteFile:true): kayıt gitti, .vfxproj ve küçük resim artık yerinde değil",
                del.Success && !File.Exists(pathA1) && !File.Exists(ProjectService.ThumbnailPathFor(pathA1))
                && !svc.ListMine().Any(p => p.ProjectId == c1.Data.ProjectId), del.Message);
            check("G49 Delete: ikinci silme 'bulunamadı'", !svc.Delete(c1.Data.ProjectId, true).Success);

            // --- Audit
            CurrentSession.Clear();
            Func<string, int> auditCount = type => Convert.ToInt32(DbConnectionFactory.ExecuteScalar(
                "SELECT COUNT(*) FROM AuditLogs WHERE UserId IN (@A, @B) AND EventType = @T;",
                new[] { new SqlParameter("@A", a), new SqlParameter("@B", b), new SqlParameter("@T", type) }));
            check("G49 audit: PROJECT_CREATED kaydı var", auditCount("PROJECT_CREATED") >= 3);
            check("G49 audit: PROJECT_RENAMED kaydı var", auditCount("PROJECT_RENAMED") >= 1);
            check("G49 audit: PROJECT_DELETED kaydı var", auditCount("PROJECT_DELETED") >= 2);

            // --- Oturumsuz çağrı
            bool threw = false;
            try { svc.ListMine(); } catch (UnauthorizedAccessException) { threw = true; }
            check("G49 oturum yokken ListMine reddedilir", threw);
        }

        /// <summary>A'nın bir satırını B'nin kimliğiyle silmeyi dener; satır hâlâ duruyorsa sahiplik tutuyor demektir.</summary>
        private static bool OwnershipHolds(int a, int b, string dir, Func<int, int, int> deleteAs)
        {
            string path = Path.Combine(dir, "own_" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".vfxproj");
            int id = new ProjectRepository().Insert(new UserProject { UserId = a, Name = "Sahiplik " + Guid.NewGuid().ToString("N").Substring(0, 6), FilePath = path });
            try
            {
                deleteAs(id, b);
                return new ProjectRepository().GetById(id) != null;
            }
            finally
            {
                new ProjectRepository().Delete(id, a);
            }
        }
    }
}
