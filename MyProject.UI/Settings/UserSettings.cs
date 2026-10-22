using System;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Settings
{
    /// <summary>
    /// Makineye özgü görünüm tercihleri: %LOCALAPPDATA%\VideoEfektEditoru\settings.json → {"schemaVersion":1,"theme":"dark"}.
    /// DB'ye gitmez (bu bilgisayarın tercihidir, kullanıcının verisi değil). Dosya yoksa/bozuksa varsayılan Dark; asla istisna fırlatmaz.
    /// </summary>
    internal static class UserSettings
    {
        private const int SchemaVersion = 1;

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

        /// <summary>Kayıtlı temayı okur; okunamazsa Dark.</summary>
        public static ThemeKind LoadTheme()
        {
            try
            {
                string path = FilePath;
                if (!File.Exists(path)) return ThemeKind.Dark;
                var obj = JObject.Parse(File.ReadAllText(path, Encoding.UTF8));
                string name = (string)obj["theme"];
                if (string.Equals(name, "light", StringComparison.OrdinalIgnoreCase)) return ThemeKind.Light;
                return ThemeKind.Dark;
            }
            catch (Exception)
            {
                return ThemeKind.Dark;   // bozuk dosya çökertmez
            }
        }

        /// <summary>Temayı kaydeder (atomik: .tmp → Replace/Move). Başarılıysa true; diske yazılamazsa false (uygulama çalışmaya devam eder).</summary>
        public static bool SaveTheme(ThemeKind kind)
        {
            try
            {
                string path = FilePath;
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                var obj = new JObject
                {
                    ["schemaVersion"] = SchemaVersion,
                    ["theme"] = kind == ThemeKind.Light ? "light" : "dark"
                };
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, obj.ToString(Formatting.Indented), new UTF8Encoding(false));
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
