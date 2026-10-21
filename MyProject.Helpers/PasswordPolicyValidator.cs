using System;
using System.Collections.Generic;
using System.Linq;

namespace MyProject.Helpers
{
    public class PasswordValidationResult
    {
        public bool IsValid { get; }
        public List<string> Errors { get; }

        public string ErrorMessage => string.Join("\n", Errors);

        public PasswordValidationResult(bool isValid, List<string> errors)
        {
            IsValid = isValid;
            Errors = errors ?? new List<string>();
        }
    }

    /// <summary>
    /// Kılavuz Madde 5 ve 6'ya göre:
    /// Parola karmaşıklık, uzunluk, ad-soyad-doğum yılı ve ardışık rakam kontrollerini tek noktada toplar.
    /// </summary>
    public static class PasswordPolicyValidator
    {
        public static PasswordValidationResult Validate(
            string password,
            string firstName = null,
            string lastName = null,
            DateTime? birthDate = null)
        {
            var errors = new List<string>();

            if (string.IsNullOrWhiteSpace(password))
            {
                errors.Add("Parola boş bırakılamaz.");
                return new PasswordValidationResult(false, errors);
            }

            // 1. Uzunluk kontrolü (Kılavuz: En az 6 karakter)
            if (password.Length < 6)
            {
                errors.Add("Parola en az 6 karakter olmalıdır.");
            }

            // 2. Çeşitlilik (Büyük harf, küçük harf, rakam)
            if (!password.Any(char.IsUpper))
            {
                errors.Add("Parola en az bir büyük harf içermelidir.");
            }

            if (!password.Any(char.IsLower))
            {
                errors.Add("Parola en az bir küçük harf içermelidir.");
            }

            if (!password.Any(char.IsDigit))
            {
                errors.Add("Parola en az bir rakam içermelidir.");
            }

            string pLower = password.ToLowerInvariant();

            // 3. Kişisel bilgi kontrolü (Ad, Soyad, Doğum Yılı)
            if (!string.IsNullOrWhiteSpace(firstName) && firstName.Trim().Length >= 2)
            {
                if (pLower.Contains(firstName.Trim().ToLowerInvariant()))
                {
                    errors.Add("Parola adınızı içeremez.");
                }
            }

            if (!string.IsNullOrWhiteSpace(lastName) && lastName.Trim().Length >= 2)
            {
                if (pLower.Contains(lastName.Trim().ToLowerInvariant()))
                {
                    errors.Add("Parola soyadınızı içeremez.");
                }
            }

            if (birthDate.HasValue && birthDate.Value.Year > 1900)
            {
                string yearStr = birthDate.Value.Year.ToString();
                if (pLower.Contains(yearStr))
                {
                    errors.Add("Parola doğum yılınızı içeremez.");
                }
            }

            // 4. En az 3 haneli ardışık rakam kontrolü (123, 234, ... veya 321, 432, ...)
            if (ContainsSequentialDigits(password))
            {
                errors.Add("Parola en az 3 haneli ardışık rakam dizisi (örn: 123, 321 vb.) içeremez.");
            }

            return new PasswordValidationResult(errors.Count == 0, errors);
        }

        /// <summary>
        /// 123, 234, 345, 456, 567, 678, 789 veya 321, 432, 543, 654, 765, 876, 987 gibi dizileri yakalar.
        /// </summary>
        public static bool ContainsSequentialDigits(string text)
        {
            if (string.IsNullOrEmpty(text) || text.Length < 3)
                return false;

            for (int i = 0; i < text.Length - 2; i++)
            {
                char c1 = text[i];
                char c2 = text[i + 1];
                char c3 = text[i + 2];

                if (char.IsDigit(c1) && char.IsDigit(c2) && char.IsDigit(c3))
                {
                    int d1 = c1 - '0';
                    int d2 = c2 - '0';
                    int d3 = c3 - '0';

                    // İleri yönlü ardışık (örn: 1-2-3)
                    if (d2 == d1 + 1 && d3 == d2 + 1)
                        return true;

                    // Geri yönlü ardışık (örn: 3-2-1)
                    if (d2 == d1 - 1 && d3 == d2 - 1)
                        return true;
                }
            }

            return false;
        }
    }
}
