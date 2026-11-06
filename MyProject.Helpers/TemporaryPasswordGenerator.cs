using System;
using System.Security.Cryptography;
using System.Text;

namespace MyProject.Helpers
{
    /// <summary>
    /// Kılavuz Madde 7'ye göre:
    /// Yeni kullanıcı oluşturulduğunda parola politikasına (büyük harf, küçük harf, rakam, sembol)
    /// tam uyumlu, ardışık sayı içermeyen rastgele geçici parola üretir.
    /// </summary>
    public static class TemporaryPasswordGenerator
    {
        private const string Upper = "ABCDEFGHJKLMNPQRSTUVWXYZ"; // Benzer harfler (I, O) çıkarıldı
        private const string Lower = "abcdefghjkmnpqrstuvwxyz";  // Benzer harfler (l, o) çıkarıldı
        private const string Digits = "23456789";               // Benzer rakamlar (0, 1) çıkarıldı
        private const string Special = "!@#$%*?";

        public static string Generate(int length = SecurityPolicy.TemporaryPasswordLength)
        {
            if (length < SecurityPolicy.TemporaryPasswordLength) length = SecurityPolicy.TemporaryPasswordLength; // yönerge §4.6: en az 12

            while (true)
            {
                var sb = new StringBuilder();
                sb.Append(GetRandomChar(Upper));
                sb.Append(GetRandomChar(Lower));
                sb.Append(GetRandomChar(Digits));
                sb.Append(GetRandomChar(Special));

                string all = Upper + Lower + Digits + Special;
                for (int i = 4; i < length; i++)
                {
                    sb.Append(GetRandomChar(all));
                }

                // Karakterleri güvenli şekilde karıştır (Fisher-Yates Shuffle)
                char[] array = sb.ToString().ToCharArray();
                Shuffle(array);
                string candidate = new string(array);

                // Politika doğrulaması (Ardışık rakam olmaması vb.)
                var valResult = PasswordPolicyValidator.Validate(candidate);
                if (valResult.IsValid)
                {
                    return candidate;
                }
            }
        }

        private static char GetRandomChar(string charSet)
        {
            byte[] b = new byte[1];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(b);
            }
            return charSet[b[0] % charSet.Length];
        }

        private static void Shuffle(char[] array)
        {
            using (var rng = RandomNumberGenerator.Create())
            {
                byte[] box = new byte[1];
                for (int i = array.Length - 1; i > 0; i--)
                {
                    rng.GetBytes(box);
                    int j = box[0] % (i + 1);
                    char temp = array[i];
                    array[i] = array[j];
                    array[j] = temp;
                }
            }
        }
    }
}
