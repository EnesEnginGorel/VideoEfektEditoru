using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using MyProject.BLL;
using MyProject.Engine;
using MyProject.Entities;
using MyProject.Video;
using MyProject.UI.Editor.Project;

namespace MyProject.UI.Projects
{
    /// <summary>
    /// "Yeni proje": ad sorulmadan hemen bir proje oluşturur (CapCut gibi) — otomatik ad ("Proje 3 Kasım 14.05"), boş bir .vfxproj dosyası
    /// ve Projelerim kaydı. Projelerim penceresi ve ana menüdeki "Video Editörü" düğmesi aynı yolu kullanır.
    /// </summary>
    public static class ProjectCreator
    {
        private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

        /// <summary>Test için: null değilse yeni projeler bu klasöre yazılır (gerçek Belgeler klasörüne dokunulmasın).</summary>
        public static string DirectoryOverride { get; set; }

        /// <summary>Yeni proje dosyalarının klasörü (Belgeler\Video Efekt Projeleri).</summary>
        public static string Directory
        {
            get { return string.IsNullOrEmpty(DirectoryOverride) ? ProjectController.DefaultProjectDirectory : DirectoryOverride; }
        }

        /// <summary>"Proje 3 Kasım 14.05" — gün, ay adı (Türkçe) ve saat.dakika.</summary>
        public static string AutoName(DateTime now)
        {
            return "Proje " + now.ToString("d MMMM HH.mm", Turkish);
        }

        /// <summary>Tuval seçenekleri (yeni proje penceresindeki sekmeler). 0 = videoya göre: tuval ilk video açılınca videonun boyutu olur.</summary>
        public static readonly string[] CanvasLabels = { "Videoya göre", "16:9 YouTube", "9:16 TikTok/Reels", "1:1 Instagram" };
        private static readonly int[][] CanvasSizes = { null, new[] { 1920, 1080 }, new[] { 1080, 1920 }, new[] { 1080, 1080 } };

        /// <summary>Pencerenin varsayılan klasörü: test geçersiz kılması, yoksa son seçilen, yoksa Belgeler\VideoEfektEditoru\Projeler\&lt;kullanıcı&gt;.</summary>
        public static string DefaultDirectory()
        {
            if (!string.IsNullOrEmpty(DirectoryOverride)) return DirectoryOverride;
            string last = MyProject.UI.Settings.UserSettings.LoadLastProjectDirectory();
            return last ?? ProjectService.DefaultDirectory();
        }

        /// <summary>Otomatik ad kullanan, varsayılan klasöre yazan kısa yol (ana menüdeki "Video Editörü").</summary>
        public static DataResult<UserProject> CreateNew(ProjectService service, DateTime now)
        {
            return CreateNew(service, service.SuggestFreeName(AutoName(now)), DefaultDirectory(), 0);
        }

        /// <summary>
        /// Projeyi oluşturur: seçilen tuvalle boş belge dosyaya yazılır (setCanvas komutuyla), sonra Projelerim kaydı eklenir
        /// (kayıt başarısızsa dosya silinir). Ad ve klasör doğrulaması ProjectService'te.
        /// </summary>
        public static DataResult<UserProject> CreateNew(ProjectService service, string name, string directory, int canvasIndex)
        {
            Result valid = service.ValidateNewProject(name, directory);
            if (!valid.Success) return DataResult<UserProject>.Fail(valid.Message);
            name = name.Trim();
            string path = FreePath(service, directory, name);
            try
            {
                System.IO.Directory.CreateDirectory(directory);
                ProjectDocument doc = ProjectDocument.CreateEmpty(new FrameRate(30, 1));
                int[] size = canvasIndex > 0 && canvasIndex < CanvasSizes.Length ? CanvasSizes[canvasIndex] : null;
                if (size != null)
                {
                    var session = new EditorSession(doc, new BuiltInEffectSource());
                    CommandResult r = session.Execute("setCanvas", new Newtonsoft.Json.Linq.JObject { ["width"] = size[0], ["height"] = size[1] });
                    if (!r.Ok) return DataResult<UserProject>.Fail("Tuval ayarlanamadı: " + string.Join("; ", r.Errors.Select(e => e.Message)));
                    doc = session.Document;
                }
                ProjectFile.Save(path, doc);
            }
            catch (Exception ex)
            {
                return DataResult<UserProject>.Fail("Proje dosyası oluşturulamadı: " + ex.Message
                    + " (Klasöre yazma izniniz olduğundan emin olun.)");
            }
            DataResult<UserProject> created = service.Create(name, path);
            if (!created.Success)
            {
                try { File.Delete(path); } catch (Exception) { }
            }
            return created;
        }

        /// <summary>Çakışmayan dosya yolu: &lt;klasör&gt;\&lt;ad&gt;.vfxproj, varsa "ad (2).vfxproj"…</summary>
        public static string FreePath(ProjectService service, string directory, string name)
        {
            string baseName = SafeFileName(name);
            for (int n = 1; n < 10000; n++)
            {
                string file = n == 1 ? baseName : baseName + " (" + n.ToString(CultureInfo.InvariantCulture) + ")";
                string path = Path.Combine(directory, file + ProjectService.ProjectExtension);
                bool taken = File.Exists(path) || service.GetByPath(path).Data != null;
                if (!taken) return path;
            }
            return Path.Combine(directory, Guid.NewGuid().ToString("N") + ProjectService.ProjectExtension);
        }

        /// <summary>Dosya adında geçersiz karakterleri "_" yapar.</summary>
        public static string SafeFileName(string name)
        {
            var sb = new StringBuilder(name.Length);
            char[] bad = Path.GetInvalidFileNameChars();
            foreach (char c in name) sb.Append(Array.IndexOf(bad, c) >= 0 ? '_' : c);
            string s = sb.ToString().Trim();
            return s.Length == 0 ? "Proje" : s;
        }
    }
}
