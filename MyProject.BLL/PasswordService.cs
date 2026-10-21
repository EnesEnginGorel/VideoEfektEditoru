using System;
using System.Data.SqlClient;
using MyProject.DAL;
using MyProject.Entities;
using MyProject.Helpers;

namespace MyProject.BLL
{
    /// <summary>
    /// Kılavuz Madde 5, 9 ve 14'e göre:
    /// Parola politikası doğrulaması, son 3 şifre kontrolü ve
    /// SQL Transaction ile atomik şifre güncelleme servisi.
    /// </summary>
    public class PasswordService
    {
        private readonly UserRepository _userRepo;
        private readonly PasswordHistoryRepository _historyRepo;
        private readonly AuditService _audit;

        public PasswordService()
        {
            _userRepo = new UserRepository();
            _historyRepo = new PasswordHistoryRepository();
            _audit = new AuditService();
        }

        public PasswordService(UserRepository userRepo, PasswordHistoryRepository historyRepo, AuditService audit)
        {
            _userRepo = userRepo;
            _historyRepo = historyRepo;
            _audit = audit;
        }

        public Result ChangePassword(
            int userId,
            string currentPassword,
            string newPassword,
            string newPasswordConfirm,
            bool isFirstLogin = false)
        {
            // 1. Yeni parola eşleşme kontrolü
            if (string.IsNullOrWhiteSpace(newPassword))
                return Result.Fail("Yeni parola boş bırakılamaz.");

            if (newPassword != newPasswordConfirm)
                return Result.Fail("Yeni parolalar birbiriyle uyuşmuyor.");

            // 2. Kullanıcıyı getir
            var user = _userRepo.GetById(userId);
            if (user == null)
                return Result.Fail("Kullanıcı bulunamadı.");

            // 3. İlk giriş değilse mevcut parolayı doğrula
            if (!isFirstLogin)
            {
                if (string.IsNullOrWhiteSpace(currentPassword))
                    return Result.Fail("Mevcut parola boş bırakılamaz.");

                int currentIter = user.PasswordIterations ?? PasswordHasher.DefaultIterations;
                if (!PasswordHasher.Verify(currentPassword, user.PasswordHash, user.PasswordSalt, currentIter))
                {
                    return Result.Fail("Mevcut parolanızı yanlış girdiniz.");
                }
            }

            // 4. Parola Politikası Doğrulaması (Kılavuz Madde 6: Uzunluk, büyük/küçük/rakam, ad/soyad/doğum yılı, ardışık sayı)
            var policyResult = PasswordPolicyValidator.Validate(
                newPassword,
                user.FirstName,
                user.LastName,
                user.BirthDate);

            if (!policyResult.IsValid)
            {
                return Result.Fail("Parola politikası kurallarına uymuyor:\n• " + string.Join("\n• ", policyResult.Errors));
            }

            // 5. Yeni parola mevcut parola ile aynı mı? (Kılavuz Madde 9)
            int userIter = user.PasswordIterations ?? PasswordHasher.DefaultIterations;
            if (PasswordHasher.Verify(newPassword, user.PasswordHash, user.PasswordSalt, userIter))
            {
                return Result.Fail("Yeni parola mevcut parola ile aynı olamaz.");
            }

            // 6. Son 3 şifre geçmişi kontrolü (Kılavuz Madde 9: Her geçmiş salt'ı ile tek tek Verify edilir)
            var histories = _historyRepo.GetTop3HistoriesByUserId(userId);
            foreach (var hist in histories)
            {
                int hIter = hist.PasswordIterations ?? PasswordHasher.DefaultIterations;
                if (PasswordHasher.Verify(newPassword, hist.PasswordHash, hist.PasswordSalt, hIter))
                {
                    return Result.Fail("Yeni parola, daha önce kullandığınız son 3 geçmiş parola ile aynı olamaz! Lütfen farklı bir parola belirleyiniz.");
                }
            }

            // 7. Yeni PBKDF2 hash üretimi
            var newHash = PasswordHasher.HashPassword(newPassword);

            // 8. SQL Transaction ile atomik güncelleme (Kılavuz Madde 14)
            using (var conn = DbConnectionFactory.CreateConnection())
            {
                conn.Open();
                using (var trans = conn.BeginTransaction())
                {
                    try
                    {
                        // A. Mevcut parolayı geçmişe ekle
                        _historyRepo.AddHistory(user.UserId, user.PasswordHash, user.PasswordSalt, userIter, trans);

                        // B. Kullanıcı tablosunda yeni parolayı kaydet ve MustChangePassword'ü kaldır
                        _userRepo.UpdatePassword(user.UserId, newHash.Hash, newHash.Salt, newHash.Iterations, false, trans);

                        // C. Audit log kaydı
                        _audit.Log(user.UserId, "PASSWORD_CHANGED", "Kullanıcı parolasını başarıyla değiştirdi.", trans);

                        trans.Commit();
                        user.MustChangePassword = false;
                        return Result.Ok("Parolanız başarıyla güncellendi.");
                    }
                    catch (Exception ex)
                    {
                        trans.Rollback();
                        return Result.Fail("Parola güncellenirken veritabanı hatası oluştu: " + ex.Message);
                    }
                }
            }
        }
    }
}
