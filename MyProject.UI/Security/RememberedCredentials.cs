using System;
using System.IO;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Security
{
    /// <summary>Hatırlanan giriş bilgisi (yalnız bellekte düz durur; diskte hep DPAPI ile şifreli).</summary>
    internal sealed class SavedLogin
    {
        public string Email;
        public string Password;
    }

    /// <summary>
    /// Girişteki "Şifremi hatırla": e-posta + parola Windows DPAPI ile şifrelenip %LOCALAPPDATA%\VideoEfektEditoru\credentials.bin'e yazılır.
    /// DPAPI anahtarı Windows kullanıcı hesabına bağlıdır (DataProtectionScope.CurrentUser): dosya başka hesaba/bilgisayara kopyalansa çözülemez.
    /// Ek entropi = uygulamaya özgü sabit + kullanıcının SID'i; aynı hesapta çalışan başka bir program dosyayı bu entropiyi bilmeden açamaz.
    /// Parola ASLA düz metin diske, settings.json'a ya da veritabanına gitmez. Hiçbir yöntem istisna fırlatmaz; okunamayan kayıt silinir.
    /// </summary>
    internal static class RememberedCredentials
    {
        private const int SchemaVersion = 1;
        private const string AppEntropy = "VideoEfektEditoru.RememberedCredentials.v1";

        /// <summary>Test için: null değilse dosya yolu budur (gerçek %LOCALAPPDATA% dosyasına dokunulmasın).</summary>
        public static string PathOverride { get; set; }

        /// <summary>Kayıt dosyasının yolu.</summary>
        public static string FilePath
        {
            get
            {
                if (!string.IsNullOrEmpty(PathOverride)) return PathOverride;
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VideoEfektEditoru", "credentials.bin");
            }
        }

        /// <summary>Kayıt var mı (içeriğe bakmadan).</summary>
        public static bool Exists { get { return File.Exists(FilePath); } }

        /// <summary>Kaydı okur. Yoksa null; bozuksa ya da çözülemiyorsa (başka hesap, değişmiş entropi) dosyayı siler ve null döner.</summary>
        public static SavedLogin Load()
        {
            string path = FilePath;
            if (!File.Exists(path)) return null;
            try
            {
                byte[] plain = ProtectedData.Unprotect(File.ReadAllBytes(path), Entropy(), DataProtectionScope.CurrentUser);
                JObject obj = JObject.Parse(Encoding.UTF8.GetString(plain));
                Array.Clear(plain, 0, plain.Length);   // düz baytlar bellekte gereğinden uzun kalmasın
                var login = new SavedLogin { Email = (string)obj["email"], Password = (string)obj["password"] };
                if (string.IsNullOrEmpty(login.Email) || string.IsNullOrEmpty(login.Password)) { Clear(); return null; }
                return login;
            }
            catch (Exception)
            {
                // CryptographicException (çözülemedi), JsonException (bozuk), IOException...: kayıt kullanılamaz → sessizce sil
                Clear();
                return null;
            }
        }

        /// <summary>Şifreleyip atomik yazar (.tmp → yerine koy). Başarılıysa true; DPAPI/disk hatasında kaydı siler, false döner.</summary>
        public static bool Save(string email, string password)
        {
            if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password)) { Clear(); return false; }
            string path = FilePath;
            string tmp = path + ".tmp";
            try
            {
                var obj = new JObject { ["schemaVersion"] = SchemaVersion, ["email"] = email, ["password"] = password };
                byte[] plain = Encoding.UTF8.GetBytes(obj.ToString(Formatting.None));
                byte[] cipher = ProtectedData.Protect(plain, Entropy(), DataProtectionScope.CurrentUser);
                Array.Clear(plain, 0, plain.Length);

                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(tmp, cipher);
                if (File.Exists(path)) File.Replace(tmp, path, null);
                else File.Move(tmp, path);
                return true;
            }
            catch (Exception)
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch (Exception) { }
                Clear();
                return false;
            }
        }

        /// <summary>Kaydı siler (yoksa bir şey yapmaz).</summary>
        public static void Clear()
        {
            try
            {
                string path = FilePath;
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception) { }
        }

        /// <summary>Ek entropi: uygulama sabiti + Windows kullanıcı SID'i (test başka entropiyle çözülemediğini doğrular).</summary>
        internal static byte[] Entropy()
        {
            string sid = string.Empty;
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                    sid = id.User != null ? id.User.Value : string.Empty;
            }
            catch (Exception) { }
            return Encoding.UTF8.GetBytes(AppEntropy + "|" + sid);
        }
    }
}
