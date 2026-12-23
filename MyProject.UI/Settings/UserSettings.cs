using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Settings
{
    /// <summary>
    /// Makineye özgü tercihler: %LOCALAPPDATA%\VideoEfektEditoru\settings.json →
    /// {"schemaVersion":1,"theme":"dark","recentProjects":["C:\\...\\a.vfxproj", ...]}.
    /// DB'ye gitmez (bu bilgisayarın tercihidir, kullanıcının verisi değil). Dosya yoksa/bozuksa varsayılanlar; asla istisna fırlatmaz.
    /// Her yazım dosyadaki DİĞER alanları korur (tema kaydı son projeleri, son projeler kaydı temayı silmez; eski dosya okunur).
    /// </summary>
    internal static class UserSettings
    {
        private const int SchemaVersion = 1;
        /// <summary>Son projeler listesinin en fazla uzunluğu.</summary>
        public const int MaxRecentProjects = 8;

        /// <summary>Test için: null değilse ayar dosyasının yolu budur (gerçek kullanıcı ayarına dokunulmasın).</summary>
        public static string PathOverride { get; set; }

        /// <summary>Ayar dosyasının yolu.</summary>
        public static string FilePath
        {
            get
            {
                if (!string.IsNullOrEmpty(PathOverride)) return PathOverride;
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VideoEfektEditoru", "settings.json");
            }
        }

        /// <summary>Genel ayar okuma/yazma (G43-c: zaman çizgisi yakalama ve iz yükseklikleri). Dosya yoksa/bozuksa null.</summary>
        public static JToken LoadValue(string key)
        {
            return ReadObject()[key];
        }

        public static bool SaveValue(string key, JToken value)
        {
            JObject obj = ReadObject();
            obj[key] = value;
            return WriteObject(obj);
        }

        /// <summary>Kayıtlı temayı okur; okunamazsa Dark.</summary>
        public static ThemeKind LoadTheme()
        {
            JObject obj = ReadObject();
            string name = obj["theme"] != null && obj["theme"].Type == JTokenType.String ? (string)obj["theme"] : null;
            return string.Equals(name, "light", StringComparison.OrdinalIgnoreCase) ? ThemeKind.Light : ThemeKind.Dark;
        }

        /// <summary>Temayı kaydeder. Başarılıysa true; diske yazılamazsa false (uygulama çalışmaya devam eder).</summary>
        public static bool SaveTheme(ThemeKind kind)
        {
            JObject obj = ReadObject();
            obj["theme"] = kind == ThemeKind.Light ? "light" : "dark";
            return WriteObject(obj);
        }

        /// <summary>Kayıtlı arayüz dilini okur ("language": "tr" | "en"); okunamazsa Türkçe.</summary>
        public static UiLanguage LoadLanguage()
        {
            JToken t = ReadObject()["language"];
            string name = t != null && t.Type == JTokenType.String ? (string)t : null;
            return string.Equals(name, "en", StringComparison.OrdinalIgnoreCase) ? UiLanguage.English : UiLanguage.Turkish;
        }

        public static bool SaveLanguage(UiLanguage language)
        {
            JObject obj = ReadObject();
            obj["language"] = language == UiLanguage.English ? "en" : "tr";
            return WriteObject(obj);
        }

        /// <summary>Son açılan/kaydedilen projeler, en yenisi başta (en çok 8). Dosyanın hâlâ var olup olmadığına bakılmaz.</summary>
        public static List<string> LoadRecentProjects()
        {
            var list = new List<string>();
            var arr = ReadObject()["recentProjects"] as JArray;
            if (arr == null) return list;
            foreach (JToken t in arr)
            {
                if (t.Type != JTokenType.String) continue;
                string p = (string)t;
                if (string.IsNullOrWhiteSpace(p) || list.Any(x => SamePath(x, p))) continue;
                list.Add(p);
                if (list.Count == MaxRecentProjects) break;
            }
            return list;
        }

        /// <summary>Projeyi listenin başına koyar (varsa yerinden alınır); 8'i aşan en eski düşer.</summary>
        public static bool AddRecentProject(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            List<string> list = LoadRecentProjects();
            list.RemoveAll(x => SamePath(x, path));
            list.Insert(0, path);
            if (list.Count > MaxRecentProjects) list.RemoveRange(MaxRecentProjects, list.Count - MaxRecentProjects);
            return SaveRecentProjects(list);
        }

        /// <summary>Projeyi listeden çıkarır (ör. dosyası artık yok).</summary>
        public static bool RemoveRecentProject(string path)
        {
            List<string> list = LoadRecentProjects();
            if (list.RemoveAll(x => SamePath(x, path)) == 0) return true;
            return SaveRecentProjects(list);
        }

        /// <summary>Bu kullanıcının "son projeler"i Projelerim'e daha önce alındı mı? (tek seferlik içe alma)</summary>
        public static bool HasImportedRecent(int userId)
        {
            var arr = ReadObject()["projectsImportedFor"] as JArray;
            return arr != null && arr.Any(t => t.Type == JTokenType.Integer && (int)t == userId);
        }

        /// <summary>İçe alma yapıldı diye işaretler.</summary>
        public static bool MarkImportedRecent(int userId)
        {
            JObject obj = ReadObject();
            var arr = obj["projectsImportedFor"] as JArray ?? new JArray();
            if (!arr.Any(t => t.Type == JTokenType.Integer && (int)t == userId)) arr.Add(userId);
            obj["projectsImportedFor"] = arr;
            return WriteObject(obj);
        }

        /// <summary>"Yeni proje" penceresinde en son seçilen kayıt klasörü (yoksa null).</summary>
        public static string LoadLastProjectDirectory()
        {
            JToken t = ReadObject()["lastProjectDirectory"];
            return t != null && t.Type == JTokenType.String && !string.IsNullOrWhiteSpace((string)t) ? (string)t : null;
        }

        public static bool SaveLastProjectDirectory(string directory)
        {
            JObject obj = ReadObject();
            obj["lastProjectDirectory"] = directory;
            return WriteObject(obj);
        }

        private static bool SaveRecentProjects(List<string> list)
        {
            JObject obj = ReadObject();
            obj["recentProjects"] = new JArray(list.Take(MaxRecentProjects).Select(p => (object)p).ToArray());
            return WriteObject(obj);
        }

        /// <summary>Windows yolları büyük/küçük harf duyarsız (Türkçe "I" tuzağına düşmeden: OrdinalIgnoreCase).</summary>
        private static bool SamePath(string a, string b)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Dosyanın tamamı; yoksa/bozuksa boş nesne (bozuk dosya çökertmez).</summary>
        private static JObject ReadObject()
        {
            try
            {
                string path = FilePath;
                if (!File.Exists(path)) return new JObject();
                return JObject.Parse(File.ReadAllText(path, Encoding.UTF8));
            }
            catch (Exception)
            {
                return new JObject();
            }
        }

        /// <summary>Atomik yazım: .tmp → Replace/Move.</summary>
        private static bool WriteObject(JObject obj)
        {
            try
            {
                string path = FilePath;
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                obj["schemaVersion"] = SchemaVersion;
                // schemaVersion başta dursun (okunurluk)
                var ordered = new JObject { ["schemaVersion"] = SchemaVersion };
                foreach (JProperty p in obj.Properties().Where(p => p.Name != "schemaVersion")) ordered[p.Name] = p.Value.DeepClone();

                string tmp = path + ".tmp";
                File.WriteAllText(tmp, ordered.ToString(Formatting.Indented), new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(tmp, path, null);
                else File.Move(tmp, path);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
