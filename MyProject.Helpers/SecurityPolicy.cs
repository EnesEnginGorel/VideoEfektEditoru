namespace MyProject.Helpers
{
    /// <summary>
    /// Güvenlik eşikleri tek yerde (yönerge §4.4, §4.6, §4.8). Değerler sabit koda gömülmez; buradan okunur.
    /// </summary>
    public static class SecurityPolicy
    {
        /// <summary>Art arda bu kadar hatalı parolada hesap kilitlenir.</summary>
        public const int MaxFailedLogins = 5;

        /// <summary>Kilit süresi (dakika).</summary>
        public const int LockoutMinutes = 15;

        /// <summary>Geçici parola uzunluğu (alt sınır da budur).</summary>
        public const int TemporaryPasswordLength = 12;

        /// <summary>Sıfırlama talebi sınırları: aynı hesap için pencere (sn) → o penceredeki en çok token sayısı.</summary>
        public const int ResetWindow1Seconds = 60;
        public const int ResetWindow1Max = 1;
        public const int ResetWindow2Seconds = 15 * 60;
        public const int ResetWindow2Max = 3;
        public const int ResetWindow3Seconds = 24 * 60 * 60;
        public const int ResetWindow3Max = 10;

        /// <summary>Giriş başarısızlığında hesabın var olup olmadığını ele vermeyen TEK mesaj.</summary>
        public const string LoginFailedMessage =
            "Giriş yapılamadı. E-posta veya parola hatalı olabilir; art arda 5 hatalı denemeden sonra hesap 15 dakika bekletilir.";

        /// <summary>Sıfırlama talebinde her durumda gösterilen genel mesaj.</summary>
        public const string ResetRequestedMessage =
            "Bu e-posta sistemde kayıtlıysa sıfırlama bağlantısı gönderildi. Art arda çok istek gönderilirse yeni bağlantı bir süre üretilmez.";
    }
}
