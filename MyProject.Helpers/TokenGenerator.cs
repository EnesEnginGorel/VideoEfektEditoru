using System;
using System.Security.Cryptography;
using System.Text;

namespace MyProject.Helpers
{
    /// <summary>
    /// Kılavuz Madde 10'a göre:
    /// Şifre sıfırlama için 32-byte kriptografik rastgele token üretir
    /// ve veritabanında saklanmak üzere SHA-256 hash'ini hesaplar.
    /// </summary>
    public static class TokenGenerator
    {
        public static string GenerateToken()
        {
            byte[] tokenBytes = new byte[32];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(tokenBytes);
            }
            return ToHexString(tokenBytes);
        }

        public static string HashToken(string token)
        {
            if (string.IsNullOrEmpty(token)) return string.Empty;

            using (var sha256 = SHA256.Create())
            {
                byte[] inputBytes = Encoding.UTF8.GetBytes(token.Trim());
                byte[] hashBytes = sha256.ComputeHash(inputBytes);
                return ToHexString(hashBytes);
            }
        }

        private static string ToHexString(byte[] bytes)
        {
            var sb = new StringBuilder(bytes.Length * 2);
            foreach (byte b in bytes)
            {
                sb.Append(b.ToString("x2"));
            }
            return sb.ToString();
        }
    }
}
