using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using MyProject.DAL;
using MyProject.Entities;

namespace MyProject.BLL
{
    /// <summary>
    /// "Projelerim": kullanıcının video düzenleme projelerinin LİSTESİ (proje dosyasının kendisi .vfxproj olarak diskte durur).
    /// Her yöntem sahipliği CurrentSession.UserId ile serviste denetler (SQL'deki WHERE UserId = ... ikinci kilit);
    /// başkasının ya da olmayan kayıt için tek mesaj döner, kaydın var olup olmadığı sızmaz.
    /// </summary>
    public class ProjectService
    {
        public const int MaxNameLength = 100;
        public const string ProjectExtension = ".vfxproj";
        public const string ThumbnailSuffix = ".thumb.png";
        public const string ViewStateSuffix = ".view.json";   // editörün bıraktığı yer (oynatma kafası); belgeye girmez

        private readonly ProjectRepository _projects = new ProjectRepository();
        private readonly AuditService _audit = new AuditService();

        /// <summary>Kullanıcının projeleri, en son açılan/kaydedilen üstte.</summary>
        public List<UserProject> ListMine()
        {
            int userId = LibraryHelper.RequireUserId();
            return _projects.GetByUser(userId);
        }

        public DataResult<UserProject> Get(int id)
        {
            int userId = LibraryHelper.RequireUserId();
            var p = _projects.GetById(id);
            if (p == null || p.UserId != userId) return DataResult<UserProject>.Fail(LibraryHelper.NotFound);
            return DataResult<UserProject>.Ok(p);
        }

        /// <summary>Bu kullanıcının bu dosya yolundaki projesi; yoksa Success=true ve Data=null.</summary>
        public DataResult<UserProject> GetByPath(string filePath)
        {
            int userId = LibraryHelper.RequireUserId();
            if (string.IsNullOrWhiteSpace(filePath)) return DataResult<UserProject>.Fail("Dosya yolu boş.");
            return DataResult<UserProject>.Ok(_projects.GetByPath(userId, NormalizePath(filePath)));
        }

        /// <summary>
        /// Ad geçerli mi: boş değil, en çok 100 karakter, bu kullanıcıda yok. Çakışırsa "Proje (2)" gibi boş bir ad önerilir
        /// (bunu mu demek istediniz). excludeId: yeniden adlandırılan projenin kendisi çakışma sayılmaz.
        /// </summary>
        public Result ValidateName(string name, int? excludeId = null)
        {
            int userId = LibraryHelper.RequireUserId();
            return CheckName(userId, name, excludeId);
        }

        /// <summary>Çakışmayan ilk ad: "Proje", yoksa "Proje (2)", "Proje (3)"…</summary>
        public string SuggestFreeName(string name)
        {
            int userId = LibraryHelper.RequireUserId();
            return FreeName(userId, (name ?? string.Empty).Trim(), null);
        }

        /// <summary>
        /// Kayıt ekler (dosyanın diskte olması gerekmez: editör dosyayı hemen ardından yazar). Aynı kullanıcıda aynı yol zaten varsa
        /// o kayıt döner (tekrar listelenmez).
        /// </summary>
        public DataResult<UserProject> Create(string name, string filePath)
        {
            int userId = LibraryHelper.RequireUserId();
            if (string.IsNullOrWhiteSpace(filePath)) return DataResult<UserProject>.Fail("Proje dosyasının yolu boş.");
            string path = NormalizePath(filePath);
            if (!path.EndsWith(ProjectExtension, StringComparison.OrdinalIgnoreCase))
                return DataResult<UserProject>.Fail("Proje dosyasının uzantısı " + ProjectExtension + " olmalı (verilen: '" + Path.GetFileName(path) + "').");

            string trimmed = (name ?? string.Empty).Trim();
            Result nameCheck = CheckName(userId, trimmed, null);
            if (!nameCheck.Success) return DataResult<UserProject>.Fail(nameCheck.Message);

            try
            {
                var existing = _projects.GetByPath(userId, path);
                if (existing != null) return DataResult<UserProject>.Ok(existing, "Bu dosya zaten Projelerim'de.");

                int id = _projects.Insert(new UserProject { UserId = userId, Name = trimmed, FilePath = path });
                _audit.Log(userId, "PROJECT_CREATED", LibraryHelper.Cut("Proje oluşturuldu: " + trimmed + " (ID: " + id + ")"));
                return DataResult<UserProject>.Ok(_projects.GetById(id), "Proje oluşturuldu.");
            }
            catch (Exception ex)
            {
                return DataResult<UserProject>.Fail("Proje kaydedilirken veritabanı hatası oluştu: " + ex.Message);
            }
        }

        public Result Rename(int id, string newName)
        {
            int userId = LibraryHelper.RequireUserId();
            var p = _projects.GetById(id);
            if (p == null || p.UserId != userId) return Result.Fail(LibraryHelper.NotFound);

            string trimmed = (newName ?? string.Empty).Trim();
            Result nameCheck = CheckName(userId, trimmed, id);
            if (!nameCheck.Success) return nameCheck;

            try
            {
                if (_projects.Rename(id, userId, trimmed) == 0) return Result.Fail(LibraryHelper.NotFound);
                _audit.Log(userId, "PROJECT_RENAMED", LibraryHelper.Cut("Proje yeniden adlandırıldı: " + p.Name + " → " + trimmed + " (ID: " + id + ")"));
                return Result.Ok("Proje yeniden adlandırıldı.");
            }
            catch (Exception ex)
            {
                return Result.Fail("Proje yeniden adlandırılırken veritabanı hatası oluştu: " + ex.Message);
            }
        }

        /// <summary>Dosya yolu değişti (kopya/taşıma/Farklı Kaydet sonrası aynı kayıt yeni dosyayı gösterir).</summary>
        public Result SetFilePath(int id, string filePath)
        {
            int userId = LibraryHelper.RequireUserId();
            var p = _projects.GetById(id);
            if (p == null || p.UserId != userId) return Result.Fail(LibraryHelper.NotFound);
            if (string.IsNullOrWhiteSpace(filePath)) return Result.Fail("Proje dosyasının yolu boş.");
            try
            {
                return _projects.SetPath(id, userId, NormalizePath(filePath)) == 0 ? Result.Fail(LibraryHelper.NotFound) : Result.Ok();
            }
            catch (Exception ex)
            {
                return Result.Fail("Dosya yolu güncellenemedi (aynı yol başka bir kayıtta olabilir): " + ex.Message);
            }
        }

        /// <summary>Proje açıldı (LastOpenedAt = şimdi).</summary>
        public Result Touch(int id)
        {
            int userId = LibraryHelper.RequireUserId();
            try
            {
                return _projects.Touch(id, userId) == 0 ? Result.Fail(LibraryHelper.NotFound) : Result.Ok();
            }
            catch (Exception ex)
            {
                return Result.Fail("Proje bilgisi güncellenemedi: " + ex.Message);
            }
        }

        /// <summary>Proje kaydedildi: süre, tuval ve (varsa) küçük resim yolu. thumbnailPath null ise küçük resim değişmez.</summary>
        public Result UpdateInfo(int id, int? durationMs, int? canvasWidth, int? canvasHeight, string thumbnailPath)
        {
            int userId = LibraryHelper.RequireUserId();
            try
            {
                return _projects.UpdateInfo(id, userId, durationMs, canvasWidth, canvasHeight, thumbnailPath) == 0
                    ? Result.Fail(LibraryHelper.NotFound) : Result.Ok();
            }
            catch (Exception ex)
            {
                return Result.Fail("Proje bilgisi güncellenemedi: " + ex.Message);
            }
        }

        /// <summary>
        /// Projeyi listeden kaldırır. deleteFile=true ise .vfxproj ve küçük resmi GERİ DÖNÜŞÜM KUTUSU'na gider (kalıcı silme yok);
        /// false ise dosyalara dokunulmaz. Önce kayıt, sonra dosya: dosya taşınamazsa kayıt yine silinmiş olur ve mesaj bunu söyler.
        /// </summary>
        public Result Delete(int id, bool deleteFile)
        {
            int userId = LibraryHelper.RequireUserId();
            var p = _projects.GetById(id);
            if (p == null || p.UserId != userId) return Result.Fail(LibraryHelper.NotFound);

            try
            {
                if (_projects.Delete(id, userId) == 0) return Result.Fail(LibraryHelper.NotFound);
                _audit.Log(userId, "PROJECT_DELETED", LibraryHelper.Cut("Proje silindi: " + p.Name + " (ID: " + id + (deleteFile ? ", dosya Geri Dönüşüm Kutusu'na" : ", dosya yerinde kaldı") + ")"));
            }
            catch (Exception ex)
            {
                return Result.Fail("Proje silinirken veritabanı hatası oluştu, hiçbir şey silinmedi: " + ex.Message);
            }

            if (!deleteFile) return Result.Ok("Proje listeden kaldırıldı; dosyası yerinde duruyor.");
            try
            {
                SendToRecycleBin(p.FilePath);
                SendToRecycleBin(p.FilePath + ".bak");
                SendToRecycleBin(p.ThumbnailPath);
                if (!string.Equals(p.ThumbnailPath, ThumbnailPathFor(p.FilePath), StringComparison.OrdinalIgnoreCase)) SendToRecycleBin(ThumbnailPathFor(p.FilePath));   // kayıtta yolu yazılmamış olsa da yanındaki küçük resim
                SendToRecycleBin(ViewStatePathFor(p.FilePath));
                return Result.Ok("Proje silindi; dosyası Geri Dönüşüm Kutusu'na gönderildi.");
            }
            catch (Exception ex)
            {
                return Result.Ok("Proje listeden kaldırıldı ama dosyası Geri Dönüşüm Kutusu'na gönderilemedi (elle silebilirsiniz): " + ex.Message);
            }
        }

        // ---------------------------------------------------------------- Yardımcılar

        /// <summary>Projenin küçük resim yolu: &lt;proje&gt;.thumb.png (proje dosyasının yanında).</summary>
        public static string ThumbnailPathFor(string projectFilePath)
        {
            return Path.ChangeExtension(projectFilePath, null) + ThumbnailSuffix;
        }

        /// <summary>Varsayılan proje klasörü: Belgeler\VideoEfektEditoru\Projeler\&lt;kullanıcı adı&gt;\ (dosya adına uygun hâle getirilmiş).</summary>
        public static string DefaultDirectory()
        {
            string user = CurrentSessionName();
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "VideoEfektEditoru", "Projeler", user);
        }

        private static string CurrentSessionName()
        {
            string raw = (MyProject.Helpers.CurrentSession.FullName ?? string.Empty).Trim();
            var sb = new System.Text.StringBuilder();
            char[] bad = Path.GetInvalidFileNameChars();
            foreach (char c in raw) sb.Append(Array.IndexOf(bad, c) >= 0 ? '_' : c);
            string s = sb.ToString().Trim().TrimEnd('.');
            return s.Length == 0 ? "kullanici" : s;
        }

        /// <summary>
        /// "Yeni proje" penceresinin doğrulaması: ad (boş değil, en çok 100, bu kullanıcıda yok → "Ad (2)" önerisi) ve klasör
        /// (tam yol; oluşturulabilir ve yazılabilir olmalı). Hata mesajı pencerede satır içi gösterilir.
        /// </summary>
        public Result ValidateNewProject(string name, string directory)
        {
            int userId = LibraryHelper.RequireUserId();
            Result nameCheck = CheckName(userId, name, null);
            if (!nameCheck.Success) return nameCheck;
            if (string.IsNullOrWhiteSpace(directory)) return Result.Fail("Kayıt klasörü boş bırakılamaz. 'Değiştir…' ile bir klasör seçin.");
            string full;
            try { full = Path.GetFullPath(directory.Trim()); }
            catch (Exception) { return Result.Fail("Kayıt klasörü geçerli bir yol değil: '" + directory + "'. Örnek: D:/Projeler"); }
            try
            {
                Directory.CreateDirectory(full);
                string probe = Path.Combine(full, ".yazma-denemesi-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                File.WriteAllText(probe, "x");
                File.Delete(probe);
            }
            catch (Exception ex)
            {
                return Result.Fail("Bu klasöre yazılamıyor (" + ex.Message + "). Başka bir klasör seçin.");
            }
            return Result.Ok();
        }

        /// <summary>Editörün bıraktığı yer: &lt;proje&gt;.view.json (proje dosyasının yanında).</summary>
        public static string ViewStatePathFor(string projectFilePath)
        {
            return Path.ChangeExtension(projectFilePath, null) + ViewStateSuffix;
        }

        private static string NormalizePath(string path)
        {
            return Path.GetFullPath(path.Trim());
        }

        private Result CheckName(int userId, string name, int? excludeId)
        {
            string trimmed = (name ?? string.Empty).Trim();
            if (trimmed.Length == 0) return Result.Fail("Proje adı boş bırakılamaz.");
            if (trimmed.Length > MaxNameLength)
                return Result.Fail("Proje adı en çok " + MaxNameLength + " karakter olabilir (şu an " + trimmed.Length + ").");
            if (_projects.NameExists(userId, trimmed, excludeId))
                return Result.Fail("'" + trimmed + "' adlı bir projeniz zaten var. Bunu mu demek istediniz: '" + FreeName(userId, trimmed, excludeId) + "'?");
            return Result.Ok();
        }

        private string FreeName(int userId, string name, int? excludeId)
        {
            if (name.Length == 0) name = "Proje";
            if (!_projects.NameExists(userId, name, excludeId)) return name;
            for (int n = 2; n < 1000; n++)
            {
                string candidate = name + " (" + n.ToString(CultureInfo.InvariantCulture) + ")";
                if (candidate.Length > MaxNameLength) candidate = name.Substring(0, Math.Max(1, MaxNameLength - 6)) + " (" + n.ToString(CultureInfo.InvariantCulture) + ")";
                if (!_projects.NameExists(userId, candidate, excludeId)) return candidate;
            }
            return name + " (" + Guid.NewGuid().ToString("N").Substring(0, 6) + ")";
        }

        private static void SendToRecycleBin(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(path,
                Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
        }
    }
}
