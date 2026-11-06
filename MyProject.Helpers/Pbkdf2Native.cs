using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace MyProject.Helpers
{
    /// <summary>
    /// PBKDF2-HMAC-SHA256 türetmesi. Önce Windows'un yerel (CNG, bcrypt.dll) uygulaması denenir; başarısız olursa
    /// (DLL yok, NTSTATUS ≠ 0) .NET'in Rfc2898DeriveBytes'ına düşülür. İkisi AYNI standardı (RFC 8018) uyguladığı için çıktı bayt bayt aynıdır.
    ///
    /// Neden CNG? net48'in Rfc2898DeriveBytes'ı HMAC'i iterasyon başına yönetilen kodda hesaplar: 600.000 iterasyon ≈ 1,3 sn.
    /// CNG aynı işi yerel kodda yapar: ≈ 0,12 sn. Yavaşlık (iterasyon) güvenlik için ister, ama meşru kullanıcıyı da bekletmemeli;
    /// saldırgana ise (kendi donanımıyla) bu fark zaten yetmez, bu yüzden yüksek iterasyon + hızlı uygulama = en iyi denge.
    ///
    /// Tanıtıcı (handle) yönetimi: her çağrıda sağlayıcı açılıp kapatılır (çağrı başına birkaç mikrosaniye; iş parçacığı güvenli,
    /// paylaşılan durum yok). Parola baytları UTF-8'dir (Rfc2898DeriveBytes'ın string kurucusuyla aynı).
    /// </summary>
    public static class Pbkdf2Native
    {
        private const uint BCRYPT_ALG_HANDLE_HMAC_FLAG = 0x00000008;

        [DllImport("bcrypt.dll", CharSet = CharSet.Unicode)]
        private static extern int BCryptOpenAlgorithmProvider(out IntPtr phAlgorithm, string pszAlgId, string pszImplementation, uint dwFlags);

        [DllImport("bcrypt.dll")]
        private static extern int BCryptCloseAlgorithmProvider(IntPtr hAlgorithm, uint dwFlags);

        [DllImport("bcrypt.dll")]
        private static extern int BCryptDeriveKeyPBKDF2(IntPtr hPrf, byte[] pbPassword, int cbPassword, byte[] pbSalt, int cbSalt,
            ulong cIterations, byte[] pbDerivedKey, int cbDerivedKey, uint dwFlags);

        /// <summary>Son çağrıda yerel (CNG) yol mu kullanıldı? (test/tanı için)</summary>
        public static bool LastUsedNative { get; private set; }

        /// <summary>PBKDF2-HMAC-SHA256: parola (UTF-8), tuz, iterasyon, çıktı uzunluğu (bayt).</summary>
        public static byte[] DeriveSha256(string password, byte[] salt, int iterations, int length)
        {
            byte[] native = TryNative(password, salt, iterations, length);
            if (native != null)
            {
                LastUsedNative = true;
                return native;
            }
            LastUsedNative = false;
            return DeriveManaged(password, salt, iterations, length);
        }

        /// <summary>Yalnız yönetilen (Rfc2898DeriveBytes) yol — CNG ile karşılaştırma testi için açık.</summary>
        public static byte[] DeriveManaged(string password, byte[] salt, int iterations, int length)
        {
            using (var pbkdf2 = new Rfc2898DeriveBytes(password, salt, iterations, HashAlgorithmName.SHA256))
                return pbkdf2.GetBytes(length);
        }

        private static byte[] TryNative(string password, byte[] salt, int iterations, int length)
        {
            IntPtr hAlg = IntPtr.Zero;
            try
            {
                byte[] pwd = Encoding.UTF8.GetBytes(password ?? string.Empty);
                int status = BCryptOpenAlgorithmProvider(out hAlg, "SHA256", null, BCRYPT_ALG_HANDLE_HMAC_FLAG);
                if (status != 0) return null;

                byte[] key = new byte[length];
                status = BCryptDeriveKeyPBKDF2(hAlg, pwd, pwd.Length, salt, salt.Length, (ulong)iterations, key, key.Length, 0);
                Array.Clear(pwd, 0, pwd.Length);
                return status == 0 ? key : null;
            }
            catch (DllNotFoundException) { return null; }
            catch (EntryPointNotFoundException) { return null; }
            finally
            {
                if (hAlg != IntPtr.Zero) BCryptCloseAlgorithmProvider(hAlg, 0);
            }
        }
    }
}
