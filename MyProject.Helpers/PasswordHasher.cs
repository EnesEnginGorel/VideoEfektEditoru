using System;
using System.Security.Cryptography;

namespace MyProject.Helpers
{
    public sealed class PasswordHashResult
    {
        public string Hash { get; set; } = string.Empty;
        public string Salt { get; set; } = string.Empty;
        public int Iterations { get; set; }
    }

    /// <summary>
    /// Kılavuz Madde 5 ve 16'ya göre:
    /// PBKDF2 (Rfc2898DeriveBytes), 100.000 iterasyon, 16-byte benzersiz salt ve sabit zamanlı doğrulama.
    /// MD5, SHA-1 veya düz SHA-256 kullanılmaz.
    /// </summary>
    public static class PasswordHasher
    {
        public const int DefaultIterations = 100000;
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

            using (var pbkdf2 = new Rfc2898DeriveBytes(password, salt, iterations, HashAlgorithmName.SHA256))
            {
                byte[] hash = pbkdf2.GetBytes(KeySize);
                return new PasswordHashResult
                {
                    Hash = Convert.ToBase64String(hash),
                    Salt = Convert.ToBase64String(salt),
                    Iterations = iterations
                };
            }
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

                using (var pbkdf2 = new Rfc2898DeriveBytes(password, salt, iter, HashAlgorithmName.SHA256))
                {
                    byte[] actualHash = pbkdf2.GetBytes(expectedHash.Length);
                    return FixedTimeEquals(actualHash, expectedHash);
                }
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
