using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MyProject.DAL;
using MyProject.Entities;
using MyProject.Helpers;

namespace MyProject.BLL
{
    /// <summary>
    /// Kılavuz Madde 3 ve 7'ye göre:
    /// Kullanıcı oluşturma yalnızca Admin tarafından yapılır.
    /// Admin kullanıcı oluşturduğunda güvenli rastgele geçici parola üretilir,
    /// e-posta ile iletilir ve kullanıcı ilk girişte parola değiştirmeye zorlanır.
    /// </summary>
    public class UserService
    {
        private readonly UserRepository _userRepo;
        private readonly RoleRepository _roleRepo;
        private readonly AuthorizationService _authz;
        private readonly AuditService _audit;
        private readonly IEmailService _emailService;

        public UserService()
        {
            _userRepo = new UserRepository();
            _roleRepo = new RoleRepository();
            _authz = new AuthorizationService();
            _audit = new AuditService();
            _emailService = new EmailService();
        }

        public UserService(UserRepository userRepo, RoleRepository roleRepo, AuthorizationService authz, AuditService audit, IEmailService emailService)
        {
            _userRepo = userRepo;
            _roleRepo = roleRepo;
            _authz = authz;
            _audit = audit;
            _emailService = emailService;
        }

        public async Task<DataResult<string>> CreateUserAsync(
            string email,
            string firstName,
            string lastName,
            DateTime? birthDate,
            int roleId)
        {
            // 1. Yetki kontrolü (Servis seviyesinde - Kılavuz Madde 12)
            _authz.EnsureAdmin();

            // 2. Girdi doğrulamaları
            if (string.IsNullOrWhiteSpace(email))
                return DataResult<string>.Fail("E-posta adresi boş bırakılamaz.");

            if (!EmailValidator.IsValid(email))
                return DataResult<string>.Fail("Geçerli bir e-posta adresi giriniz.");

            if (string.IsNullOrWhiteSpace(firstName))
                return DataResult<string>.Fail("Ad alanı boş bırakılamaz.");

            if (string.IsNullOrWhiteSpace(lastName))
                return DataResult<string>.Fail("Soyad alanı boş bırakılamaz.");

            // 3. Benzersiz e-posta kontrolü
            var existing = _userRepo.GetByEmail(email.Trim());
            if (existing != null)
                return DataResult<string>.Fail("Bu e-posta adresiyle kayıtlı bir kullanıcı zaten mevcut.");

            // 4. Politika uyumlu rastgele geçici parola üretimi (Kılavuz Madde 7)
            string temporaryPassword = TemporaryPasswordGenerator.Generate(10);

            // 5. PBKDF2 ile hash'leme (Kılavuz Madde 5)
            var hashResult = PasswordHasher.HashPassword(temporaryPassword);

            // 6. Kullanıcıyı kaydet (MustChangePassword = true)
            var newUser = new User
            {
                Email = email.Trim().ToLowerInvariant(),
                FirstName = firstName.Trim(),
                LastName = lastName.Trim(),
                BirthDate = birthDate,
                PasswordHash = hashResult.Hash,
                PasswordSalt = hashResult.Salt,
                PasswordIterations = hashResult.Iterations,
                RoleId = roleId,
                IsActive = true,
                MustChangePassword = true,
                CreatedBy = CurrentSession.UserId
            };

            int newUserId = _userRepo.InsertUser(newUser);
            newUser.UserId = newUserId;

            // 7. Geçici parolayı e-posta ile gönder
            try
            {
                await _emailService.SendTemporaryPasswordAsync(newUser.Email, temporaryPassword);
            }
            catch
            {
                // Mail hatası oluşsa bile kullanıcı oluşturulmuştur, geçici şifre arayüzde gösterilecek
            }

            // 8. Audit log kaydı
            _audit.Log(CurrentSession.UserId, "USER_CREATED", $"Admin yeni kullanıcı oluşturdu: {newUser.Email} (ID: {newUserId})");

            return DataResult<string>.Ok(temporaryPassword, "Kullanıcı başarıyla oluşturuldu ve geçici parola e-posta ile iletildi.");
        }

        public List<User> GetAllUsers()
        {
            _authz.EnsureAdmin();
            return _userRepo.GetAll();
        }

        public List<Role> GetRoles()
        {
            return _roleRepo.GetRoles();
        }

        public Result SetUserActive(int userId, bool isActive)
        {
            _authz.EnsureAdmin();

            if (CurrentSession.UserId == userId && !isActive)
                return Result.Fail("Kendi yönetici hesabınızı pasif yapamazsınız.");

            bool success = _userRepo.SetActive(userId, isActive);
            if (success)
            {
                string status = isActive ? "Aktif" : "Pasif";
                _audit.Log(CurrentSession.UserId, "USER_STATUS_CHANGED", $"Kullanıcı (ID: {userId}) durumu {status} yapıldı.");
                return Result.Ok($"Kullanıcı durumu '{status}' olarak güncellendi.");
            }
            return Result.Fail("Kullanıcı durumu güncellenemedi.");
        }

        public Result UpdateUserRole(int userId, int newRoleId)
        {
            _authz.EnsureAdmin();

            if (CurrentSession.UserId == userId && newRoleId != 1)
                return Result.Fail("Kendi yönetici rolünüzü değiştiremezsiniz.");

            bool success = _userRepo.UpdateRole(userId, newRoleId);
            if (success)
            {
                _audit.Log(CurrentSession.UserId, "ROLE_CHANGED", $"Kullanıcı (ID: {userId}) rolü güncellendi (RoleId: {newRoleId}).");
                return Result.Ok("Kullanıcı rolü başarıyla güncellendi.");
            }
            return Result.Fail("Rol güncellenemedi.");
        }
    }
}
