using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Threading.Tasks;
using MyProject.DAL;
using MyProject.Entities;
using MyProject.Helpers;

namespace MyProject.BLL
{
    /// <summary>
    /// Kılavuz Madde 10'a göre:
    /// 32-byte tahmin edilemez token üretimi, veritabanında SHA-256 hash'i olarak tutma,
    /// 15 dakikalık süre ve tek kullanımlık kontrolü ile güvenli parola sıfırlama servisi.
    /// </summary>
    public class PasswordResetService
    {
        private readonly UserRepository _userRepo;
        private readonly PasswordResetTokenRepository _tokenRepo;
        private readonly PasswordHistoryRepository _historyRepo;
        private readonly AuditService _audit;
        private readonly IEmailService _emailService;

        public PasswordResetService()
        {
            _userRepo = new UserRepository();
            _tokenRepo = new PasswordResetTokenRepository();
            _historyRepo = new PasswordHistoryRepository();
            _audit = new AuditService();
            _emailService = new EmailService();
        }

        public PasswordResetService(
            UserRepository userRepo,
            PasswordResetTokenRepository tokenRepo,
            PasswordHistoryRepository historyRepo,
            AuditService audit,
            IEmailService emailService)
        {
            _userRepo = userRepo;
            _tokenRepo = tokenRepo;
            _historyRepo = historyRepo;
            _audit = audit;
            _emailService = emailService;
        }

        public async Task<DataResult<string>> RequestPasswordResetAsync(string email)
        {
            if (string.IsNullOrWhiteSpace(email) || !EmailValidator.IsValid(email))
                return DataResult<string>.Fail("Geçerli bir e-posta adresi giriniz.");

            var user = _userRepo.GetByEmail(email.Trim());

            // Kılavuz Madde 10 ve 15: Kullanıcı var/yok bilgisi ifşa edilmemeli → her durumda AYNI genel mesaj (yönerge §4.8).
            if (user == null || !user.IsActive)
            {
                return DataResult<string>.Ok(string.Empty, SecurityPolicy.ResetRequestedMessage);
            }

            // Talep sınırı (yönerge §4.8): aynı hesap için son 60 sn'de ≥ 1, 15 dk'da ≥ 3 ya da 24 sa'te ≥ 10 token varsa
            // yeni token ÜRETİLMEZ, e-posta GÖNDERİLMEZ; kullanıcıya yine aynı genel mesaj döner. Sayım DB saatiyle.
            // (IP bazlı sınır masaüstü uygulamada anlamlı değil: tüm istekler aynı makineden gelir.)
            if (_tokenRepo.CountRecentTokens(user.UserId, SecurityPolicy.ResetWindow1Seconds) >= SecurityPolicy.ResetWindow1Max
                || _tokenRepo.CountRecentTokens(user.UserId, SecurityPolicy.ResetWindow2Seconds) >= SecurityPolicy.ResetWindow2Max
                || _tokenRepo.CountRecentTokens(user.UserId, SecurityPolicy.ResetWindow3Seconds) >= SecurityPolicy.ResetWindow3Max)
            {
                _audit.Log(user.UserId, "RESET_RATE_LIMITED", "Parola sıfırlama talebi sıklık sınırına takıldı; yeni token üretilmedi.");
                return DataResult<string>.Ok(string.Empty, SecurityPolicy.ResetRequestedMessage);
            }

            // 32-byte rastgele token üretimi ve SHA-256 hash'i (Kılavuz Madde 10)
            string rawToken = TokenGenerator.GenerateToken();
            string tokenHash = TokenGenerator.HashToken(rawToken);

            DateTime expiresAt = DateTime.Now.AddMinutes(15);
            _tokenRepo.CreateToken(user.UserId, tokenHash, expiresAt);

            // E-posta ile gönder
            try
            {
                await _emailService.SendPasswordResetLinkAsync(user.Email, rawToken);
            }
            catch { }

            _audit.Log(user.UserId, "RESET_REQUESTED", "Parola sıfırlama talebi oluşturuldu ve token iletildi.");

            return DataResult<string>.Ok(rawToken, SecurityPolicy.ResetRequestedMessage);
        }

        /// <summary>
        /// Parola değişti bildirimi (yönerge §4.7). Hata sıfırlamayı bozmaz; UI iş parçacığını kilitlememek için Task.Run ile, en çok 10 sn beklenir.
        /// </summary>
        private void SendChangedNotice(string email)
        {
            try
            {
                Task.Run(() => _emailService.SendPasswordChangedNoticeAsync(email)).Wait(10000);
            }
            catch { }
        }

        public Result ResetPasswordWithToken(string rawToken, string newPassword, string newPasswordConfirm)
        {
            if (string.IsNullOrWhiteSpace(rawToken))
                return Result.Fail("Sıfırlama token'ı boş olamaz.");

            if (string.IsNullOrWhiteSpace(newPassword))
                return Result.Fail("Yeni parola boş bırakılamaz.");

            if (newPassword != newPasswordConfirm)
                return Result.Fail("Yeni parolalar birbiriyle uyuşmuyor.");

            // Token hash'ini hesapla ve veritabanında ara
            string tokenHash = TokenGenerator.HashToken(rawToken);
            PasswordResetToken tokenRecord;
            User user;
            List<PasswordHistory> histories;
            try
            {
                tokenRecord = _tokenRepo.GetValidTokenByHash(tokenHash);
                if (tokenRecord == null || !tokenRecord.IsValid)
                {
                    return Result.Fail("Bağlantının süresi dolmuş veya bağlantı geçersiz.");
                }

                user = _userRepo.GetById(tokenRecord.UserId);
                if (user == null || !user.IsActive)
                {
                    return Result.Fail("Kullanıcı hesabı bulunamadı veya pasif durumda.");
                }

                histories = _historyRepo.GetTop3HistoriesByUserId(user.UserId);
            }
            catch (SqlException ex)
            {
                // Veritabanına ulaşılamadı / sorgu hatası: istisna formu çökertmesin, anlaşılır hata dönsün
                return Result.Fail("Veritabanına ulaşılamadığı için parola sıfırlanamadı. Lütfen biraz sonra tekrar deneyin. (SQL: " + ex.Message + ")");
            }

            // Parola politikası doğrulaması
            var policyResult = PasswordPolicyValidator.Validate(
                newPassword,
                user.FirstName,
                user.LastName,
                user.BirthDate);

            if (!policyResult.IsValid)
            {
                return Result.Fail("Parola politikası kurallarına uymuyor:\n• " + string.Join("\n• ", policyResult.Errors));
            }

            // Mevcut parola ile aynı olamaz
            int userIter = user.PasswordIterations ?? PasswordHasher.LegacyIterations;
            if (PasswordHasher.Verify(newPassword, user.PasswordHash, user.PasswordSalt, userIter))
            {
                return Result.Fail("Yeni parola mevcut parola ile aynı olamaz.");
            }

            // Son 3 şifre geçmişi kontrolü
            foreach (var hist in histories)
            {
                int hIter = hist.PasswordIterations ?? PasswordHasher.LegacyIterations;
                if (PasswordHasher.Verify(newPassword, hist.PasswordHash, hist.PasswordSalt, hIter))
                {
                    return Result.Fail("Yeni parola, daha önce kullandığınız son 3 geçmiş parola ile aynı olamaz!");
                }
            }

            // Yeni PBKDF2 hash üretimi
            var newHash = PasswordHasher.HashPassword(newPassword);

            // SQL Transaction ile atomik güncelleme (Kılavuz Madde 14)
            try
            {
                using (var conn = DbConnectionFactory.CreateConnection())
                {
                    conn.Open();
                    using (var trans = conn.BeginTransaction())
                    {
                        try
                        {
                            // 1. Tokenı kullanılmış işaretle (Kılavuz Madde 10). İLK yazım budur: aynı token'la aynı anda gelen ikinci istek
                            //    bu satırda bekler, ilki bitince 0 satır günceller ve hiçbir şey yazmadan geri alınır (tek kullanımlık garanti).
                            if (_tokenRepo.MarkTokenUsed(tokenRecord.TokenId, trans) == 0)
                            {
                                trans.Rollback();
                                return Result.Fail("Bu bağlantı zaten kullanılmış.");
                            }

                            // 2. Eski parolayı geçmişe ekle
                            _historyRepo.AddHistory(user.UserId, user.PasswordHash, user.PasswordSalt, userIter, trans);

                            // 3. Yeni parolayı güncelle ve MustChangePassword'ü kaldır
                            _userRepo.UpdatePassword(user.UserId, newHash.Hash, newHash.Salt, newHash.Iterations, false, trans);

                            // 4. Kullanıcının diğer tüm açık tokenlarını geçersiz kıl
                            _tokenRepo.InvalidateOtherTokens(user.UserId, trans);

                            // 5. Audit log
                            _audit.Log(user.UserId, "PASSWORD_RESET", "Parola reset token ile başarıyla yenilendi.", trans);

                            trans.Commit();
                            SendChangedNotice(user.Email);
                            return Result.Ok("Parolanız başarıyla sıfırlandı. Yeni parolanızla giriş yapabilirsiniz.");
                        }
                        catch (Exception ex)
                        {
                            trans.Rollback();
                            return Result.Fail("Parola sıfırlanırken hata oluştu: " + ex.Message);
                        }
                    }
                }
            }
            catch (SqlException ex)
            {
                // Bağlantı açılamadı / geri alma başarısız
                return Result.Fail("Veritabanına ulaşılamadığı için parola sıfırlanamadı. Lütfen biraz sonra tekrar deneyin. (SQL: " + ex.Message + ")");
            }
        }
    }
}
