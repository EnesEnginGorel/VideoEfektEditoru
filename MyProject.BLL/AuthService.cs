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
                _auditService.Log(null, "LOGIN_FAILED", $"Tanımsız e-posta ile giriş denemesi: {email.Trim()}");
                return DataResult<User>.Fail("E-posta veya parola hatalı.");
            }

            if (!user.IsActive)
            {
                _auditService.Log(user.UserId, "LOGIN_FAILED", "Pasif kullanıcı giriş denemesi engellendi.");
                return DataResult<User>.Fail("Hesabınız devre dışı bırakılmıştır. Sistem yöneticisine danışınız.");
            }

            int iterations = user.PasswordIterations ?? PasswordHasher.DefaultIterations;
            bool isPasswordValid = PasswordHasher.Verify(password, user.PasswordHash, user.PasswordSalt, iterations);

            if (!isPasswordValid)
            {
                _auditService.Log(user.UserId, "LOGIN_FAILED", "Hatalı parola girildi.");
                return DataResult<User>.Fail("E-posta veya parola hatalı.");
            }

            // Başarılı giriş
            _auditService.Log(user.UserId, "LOGIN_SUCCESS", "Kullanıcı başarıyla giriş yaptı.");
            CurrentSession.Start(user.UserId, user.Email, user.FirstName, user.LastName, user.RoleName);

            return DataResult<User>.Ok(user, "Giriş başarılı.");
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
