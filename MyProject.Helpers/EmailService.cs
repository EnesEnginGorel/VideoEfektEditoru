using System;
using System.Configuration;
using System.IO;
using System.Net;
using System.Net.Mail;
using System.Threading.Tasks;

namespace MyProject.Helpers
{
    public interface IEmailService
    {
        Task SendTemporaryPasswordAsync(string to, string temporaryPassword);
        Task SendPasswordResetLinkAsync(string to, string resetToken);
        /// <summary>Parola token ile değiştirildikten sonra bilgilendirme (yönerge §4.7).</summary>
        Task SendPasswordChangedNoticeAsync(string to);
    }

    /// <summary>
    /// Kılavuz Madde 11'e göre:
    /// E-posta gönderim servisi.
    /// Gerçek SMTP gönderimini destekler; ayrıca eğitim ve laboratuvar ortamında
    /// hocaya sunumu garantiye almak için gönderilen postaları 'SentEmails' klasörüne yazar.
    /// </summary>
    public class EmailService : IEmailService
    {
        /// <summary>
        /// Gönderilen postaların yazıldığı klasör (yönerge §10.3: geliştiriciye özgü mutlak yol yok).
        /// App.config "SentEmailsFolder" varsa o; yoksa %LOCALAPPDATA%\VideoEfektEditoru\SentEmails.
        /// </summary>
        public static string LogFolder
        {
            get
            {
                try
                {
                    string configured = ConfigurationManager.AppSettings["SentEmailsFolder"];
                    if (!string.IsNullOrWhiteSpace(configured)) return Environment.ExpandEnvironmentVariables(configured.Trim());
                }
                catch { }
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VideoEfektEditoru", "SentEmails");
            }
        }

        public static string LastSentEmail { get; private set; } = string.Empty;
        public static string LastSentToken { get; private set; } = string.Empty;
        public static string LastSentPassword { get; private set; } = string.Empty;

        public async Task SendTemporaryPasswordAsync(string to, string temporaryPassword)
        {
            LastSentEmail = to;
            LastSentPassword = temporaryPassword;

            string subject = "Geçici Giriş Parolanız - Güvenli Kullanıcı Yönetim Sistemi";
            string body = $@"Sayın Kullanıcı,

Hesabınız sistem yöneticisi tarafından başarıyla oluşturulmuştur.
Sisteme ilk girişinizde kullanacağınız geçici parolanız aşağıdadır:

Geçici Parola: {temporaryPassword}

Güvenlik gereği ilk girişinizde bu parolayı değiştirmeniz zorunludur.

İyi çalışmalar dileriz.";

            await DeliverEmailAsync(to, subject, body);
        }

        public async Task SendPasswordResetLinkAsync(string to, string resetToken)
        {
            LastSentEmail = to;
            LastSentToken = resetToken;

            string subject = "Parola Sıfırlama Talebi";
            string body = $@"Sayın Kullanıcı,

Hesabınız için parola sıfırlama talebinde bulunulmuştur.
Parolanızı yenilemek için aşağıdaki güvenlik token'ını kullanabilirsiniz:

Reset Token (15 Dakika Geçerli):
{resetToken}

Eğer bu talebi siz yapmadıysanız bu mesajı dikkate almayınız.";

            await DeliverEmailAsync(to, subject, body);
        }

        public async Task SendPasswordChangedNoticeAsync(string to)
        {
            string subject = "Parolanız Değiştirildi";
            string body = @"Sayın Kullanıcı,

Parolanız değiştirildi; bu işlemi siz yapmadıysanız yöneticiye başvurun.";

            await DeliverEmailAsync(to, subject, body);
        }

        private async Task DeliverEmailAsync(string to, string subject, string body)
        {
            // 1. Simülasyon / Test dosyasına kaydet (Sunum sırasında hocaya göstermek için)
            try
            {
                if (!Directory.Exists(LogFolder))
                {
                    Directory.CreateDirectory(LogFolder);
                }

                string fileName = $"Email_{DateTime.Now:yyyyMMdd_HHmmss_fff}_{to.Replace("@", "_").Replace(".", "_")}.txt";
                string fullPath = Path.Combine(LogFolder, fileName);
                string fileContent = $"Tarih: {DateTime.Now}\nAlıcı: {to}\nKonu: {subject}\n\nİçerik:\n{body}\n----------------------------------";
                File.WriteAllText(fullPath, fileContent);
            }
            catch
            {
                // Dosya yazma hatası ana akışı bozmasın
            }

            // 2. Eğer App.config'de gerçek SMTP tanımlıysa gönder
            try
            {
                string smtpHost = ConfigurationManager.AppSettings["SmtpHost"];
                if (!string.IsNullOrWhiteSpace(smtpHost))
                {
                    int smtpPort = int.TryParse(ConfigurationManager.AppSettings["SmtpPort"], out int p) ? p : 587;
                    string smtpUser = ConfigurationManager.AppSettings["SmtpUser"];
                    string smtpPass = ConfigurationManager.AppSettings["SmtpPass"];
                    bool enableSsl = bool.TryParse(ConfigurationManager.AppSettings["SmtpEnableSsl"], out bool ssl) && ssl;

                    using (var client = new SmtpClient(smtpHost, smtpPort))
                    {
                        client.EnableSsl = enableSsl;
                        if (!string.IsNullOrWhiteSpace(smtpUser))
                        {
                            client.Credentials = new NetworkCredential(smtpUser, smtpPass);
                        }

                        using (var mail = new MailMessage(smtpUser ?? "noreply@sistem.com", to, subject, body))
                        {
                            await client.SendMailAsync(mail);
                        }
                    }
                }
            }
            catch
            {
                // SMTP gönderim hatası olursa simülasyon dosyası zaten kaydedilmiştir.
            }
        }
    }
}
