using System;
using MyProject.DAL;
using MyProject.Entities;
using MyProject.Helpers;

namespace MyProject.BLL
{
    /// <summary>
    /// Kılavuz Madde 8'e göre:
    /// Kimlik doğrulama, oturum başlatma ve ilk giriş kontrolü.
    /// </summary>
    public class AuthService
    {
        private readonly UserRepository _userRepo;
        private readonly AuditService _auditService;

        public AuthService()
        {
            _userRepo = new UserRepository();
            _auditService = new AuditService();
        }

        public AuthService(UserRepository userRepo, AuditService auditService)
        {
            _userRepo = userRepo;
            _auditService = auditService;
        }

        // Hesap yokken/kilitliyken de bir türetme yapılır: yanıt süresi hesabın varlığını ele vermesin (zamanlama farkı yok).
        private static readonly Lazy<PasswordHashResult> DummyHash =
            new Lazy<PasswordHashResult>(() => PasswordHasher.HashPassword("dummy-password-for-timing"));

        private static void BurnVerifyTime(string password)
        {
            var d = DummyHash.Value;
            PasswordHasher.Verify(password, d.Hash, d.Salt, d.Iterations);
        }

        public DataResult<User> Login(string email, string password)
        {
            if (string.IsNullOrWhiteSpace(email))
                return DataResult<User>.Fail("E-posta alanı boş bırakılamaz.");

            if (string.IsNullOrWhiteSpace(password))
                return DataResult<User>.Fail("Parola alanı boş bırakılamaz.");

            if (!EmailValidator.IsValid(email))
                return DataResult<User>.Fail("Geçerli bir e-posta formatı giriniz.");

            var user = _userRepo.GetByEmail(email.Trim());
            if (user == null)
            {
                BurnVerifyTime(password);
                // Yönerge §5.3: e-posta adresi loga yazılmaz
                _auditService.Log(null, "LOGIN_FAILED", "Tanımsız hesapla giriş denemesi.");
                return DataResult<User>.Fail(SecurityPolicy.LoginFailedMessage);
            }

            // Kilitliyse parola DOĞRULANMAZ (doğru parola da reddedilir); mesaj tanımsız hesapla aynı.
            if (user.IsLockedNow)
            {
                BurnVerifyTime(password);
                _auditService.Log(user.UserId, "LOGIN_FAILED", "Kilitli hesaba giriş denemesi reddedildi.");
                return DataResult<User>.Fail(SecurityPolicy.LoginFailedMessage);
            }

            int iterations = user.PasswordIterations ?? PasswordHasher.LegacyIterations;
            bool isPasswordValid = PasswordHasher.Verify(password, user.PasswordHash, user.PasswordSalt, iterations);

            if (!isPasswordValid)
            {
                bool lockedNow = _userRepo.RegisterFailedLogin(user.UserId, SecurityPolicy.MaxFailedLogins, SecurityPolicy.LockoutMinutes);
                _auditService.Log(user.UserId, "LOGIN_FAILED", "Hatalı parola girildi.");
                if (lockedNow)
                    _auditService.Log(user.UserId, "LOGIN_LOCKED", $"Art arda {SecurityPolicy.MaxFailedLogins} hatalı giriş denemesi; hesap {SecurityPolicy.LockoutMinutes} dakika kilitlendi.");
                return DataResult<User>.Fail(SecurityPolicy.LoginFailedMessage);
            }

            // Parola doğru. Pasif hesap mesajı yalnız parola doğrulandıktan SONRA gösterilir (hesap varlığı sızmasın).
            if (!user.IsActive)
            {
                _auditService.Log(user.UserId, "LOGIN_FAILED", "Pasif kullanıcı giriş denemesi engellendi.");
                return DataResult<User>.Fail("Hesabınız devre dışı bırakılmıştır. Sistem yöneticisine danışınız.");
            }

            // Başarılı giriş: sayaç ve kilit sıfırlanır
            _userRepo.ClearFailedLogins(user.UserId);
            user.FailedLoginCount = 0;
            user.LockoutEndAt = null;

            UpgradeHashIfNeeded(user, password);

            _auditService.Log(user.UserId, "LOGIN_SUCCESS", "Kullanıcı başarıyla giriş yaptı.");
            CurrentSession.Start(user.UserId, user.Email, user.FirstName, user.LastName, user.RoleName);

            return DataResult<User>.Ok(user, "Giriş başarılı.");
        }

        /// <summary>
        /// Şeffaf yükseltme (yönerge §4.2): eski (&lt; 600.000) iterasyonlu kayıt, doğru parola elimizdeyken yeni iterasyonla yeniden hash'lenir.
        /// Parola DEĞİŞMEDİ: PasswordHistories'e satır eklenmez. Hata girişi engellemez.
        /// </summary>
        private void UpgradeHashIfNeeded(User user, string password)
        {
            int current = user.PasswordIterations ?? PasswordHasher.LegacyIterations;
            if (current >= PasswordHasher.DefaultIterations) return;   // zaten güncel (algoritma adı NULL = aynı algoritma)

            try
            {
                var fresh = PasswordHasher.HashPassword(password);
                bool done = _userRepo.UpgradePasswordHash(user.UserId, user.PasswordHash, fresh.Hash, fresh.Salt, fresh.Iterations, fresh.Algorithm);
                if (done)
                {
                    user.PasswordHash = fresh.Hash;
                    user.PasswordSalt = fresh.Salt;
                    user.PasswordIterations = fresh.Iterations;
                    user.PasswordAlgorithm = fresh.Algorithm;
                    _auditService.Log(user.UserId, "PASSWORD_HASH_UPGRADED", $"Parola hash'i {current} → {fresh.Iterations} iterasyona yükseltildi.");
                }
            }
            catch
            {
                // Yükseltme başarısızsa giriş yine de geçerlidir; bir sonraki girişte tekrar denenir.
            }
        }

        public void Logout()
        {
            if (CurrentSession.IsAuthenticated)
            {
                _auditService.Log(CurrentSession.UserId, "LOGOUT", "Kullanıcı oturumu kapattı.");
                CurrentSession.Clear();
            }
        }
    }
}
