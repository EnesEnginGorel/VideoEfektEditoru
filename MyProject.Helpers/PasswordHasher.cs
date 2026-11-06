using System;
using System.Security.Cryptography;

namespace MyProject.Helpers
{
    public sealed class PasswordHashResult
    {
        public string Hash { get; set; } = string.Empty;
        public string Salt { get; set; } = string.Empty;
        public int Iterations { get; set; }
        /// <summary>Türetme algoritması adı (PasswordHasher.AlgorithmName).</summary>
        public string Algorithm { get; set; } = PasswordHasher.AlgorithmName;
    }

    /// <summary>
    /// Kılavuz Madde 5 ve 16'ya göre:
    /// PBKDF2-HMAC-SHA256 (Windows CNG; yoksa Rfc2898DeriveBytes), 600.000 iterasyon (G55, yönerge §4.2), 16-byte benzersiz salt ve sabit zamanlı doğrulama.
    /// MD5, SHA-1 veya düz SHA-256 kullanılmaz.
    /// </summary>
    public static class PasswordHasher
    {
        public const int DefaultIterations = 600000;
        /// <summary>Veritabanındaki PasswordAlgorithm sütununun değeri (NULL = eski kayıt = aynı algoritma).</summary>
        public const string AlgorithmName = "PBKDF2-HMAC-SHA256";
        /// <summary>PasswordIterations sütunu NULL olan en eski kayıtlar bu iterasyonla üretilmişti.</summary>
        public const int LegacyIterations = 100000;
        private const int SaltSize = 16;
        private const int KeySize = 32;

        public static PasswordHashResult HashPassword(string password, int iterations = DefaultIterations)
        {
            if (password == null) password = string.Empty;

            byte[] salt = new byte[SaltSize];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(salt);
            }

            byte[] hash = Pbkdf2Native.DeriveSha256(password, salt, iterations, KeySize);
            return new PasswordHashResult
            {
                Hash = Convert.ToBase64String(hash),
                Salt = Convert.ToBase64String(salt),
                Iterations = iterations,
                Algorithm = AlgorithmName
            };
        }

        public static bool Verify(string password, string storedHash, string storedSalt, int iterations = DefaultIterations)
        {
            if (string.IsNullOrEmpty(password) || string.IsNullOrEmpty(storedHash) || string.IsNullOrEmpty(storedSalt))
                return false;

            try
            {
                byte[] salt = Convert.FromBase64String(storedSalt);
                byte[] expectedHash = Convert.FromBase64String(storedHash);

                int iter = iterations > 0 ? iterations : DefaultIterations;

                byte[] actualHash = Pbkdf2Native.DeriveSha256(password, salt, iter, expectedHash.Length);
                return FixedTimeEquals(actualHash, expectedHash);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Timing attack (zamanlama analizi) saldırılarını engellemek için sabit zamanlı bayt karşılaştırması.
        /// </summary>
        private static bool FixedTimeEquals(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length)
                return false;

            int diff = 0;
            for (int i = 0; i < a.Length; i++)
            {
                diff |= a[i] ^ b[i];
            }
            return diff == 0;
        }
    }
}
