using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MyProject.DAL;
using MyProject.Entities;
using MyProject.Helpers;

namespace MyProject.BLL
{
    /// <summary>
    /// Kılavuz Madde 3 ve 7'ye göre:
    /// Admin kullanıcı oluşturabilir (geçici parola, Madde 7); kullanıcı da kendi hesabını Register ile açabilir.
    /// Admin kullanıcı oluşturduğunda güvenli rastgele geçici parola üretilir,
    /// e-posta ile iletilir ve kullanıcı ilk girişte parola değiştirmeye zorlanır.
    /// </summary>
    public class UserService
    {
        private readonly UserRepository _userRepo;
        private readonly RoleRepository _roleRepo;
        private readonly PasswordHistoryRepository _historyRepo = new PasswordHistoryRepository();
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
            string temporaryPassword = TemporaryPasswordGenerator.Generate(SecurityPolicy.TemporaryPasswordLength);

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
                PasswordAlgorithm = hashResult.Algorithm,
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

        /// <summary>
        /// Kullanıcının giriş ekranından kendi hesabını açması. Yetki kontrolü yoktur (henüz kimse giriş yapmamıştır).
        /// Rol her zaman "User"dır: kayıt yoluyla Admin olunamaz.
        /// Veriye dönen Data = yeni kullanıcının UserId'si.
        /// </summary>
        public DataResult<int> Register(string email, string firstName, string lastName, DateTime? birthDate, string password, string passwordConfirm)
        {
            // 1. Boş alan ve biçim kontrolleri
            if (string.IsNullOrWhiteSpace(firstName))
                return DataResult<int>.Fail("Ad alanı boş bırakılamaz.");

            if (string.IsNullOrWhiteSpace(lastName))
                return DataResult<int>.Fail("Soyad alanı boş bırakılamaz.");

            if (string.IsNullOrWhiteSpace(email))
                return DataResult<int>.Fail("E-posta adresi boş bırakılamaz.");

            if (!EmailValidator.IsValid(email))
                return DataResult<int>.Fail("Geçerli bir e-posta adresi giriniz.");

            if (string.IsNullOrWhiteSpace(password))
                return DataResult<int>.Fail("Parola boş bırakılamaz.");

            if (password != passwordConfirm)
                return DataResult<int>.Fail("Parolalar birbiriyle uyuşmuyor.");

            // 2. Parola politikası (ad/soyad/doğum yılı içeremez, vb.)
            var policyResult = PasswordPolicyValidator.Validate(password, firstName.Trim(), lastName.Trim(), birthDate);
            if (!policyResult.IsValid)
                return DataResult<int>.Fail("Parola politikası kurallarına uymuyor:\n• " + string.Join("\n• ", policyResult.Errors));

            // 3. Benzersiz e-posta
            string normalizedEmail = email.Trim().ToLowerInvariant();
            if (_userRepo.GetByEmail(normalizedEmail) != null)
                return DataResult<int>.Fail("Bu e-posta adresiyle kayıtlı bir kullanıcı zaten mevcut.");

            // 4. "User" rolünü isimle bul (Id sabit yazılmaz)
            Role userRole = null;
            foreach (var role in _roleRepo.GetRoles())
            {
                if (string.Equals(role.RoleName, "User", StringComparison.OrdinalIgnoreCase))
                {
                    userRole = role;
                    break;
                }
            }
            if (userRole == null)
                return DataResult<int>.Fail("Sistemde 'User' rolü tanımlı değil; kayıt yapılamıyor. Lütfen yöneticiye başvurunuz.");

            // 5. PBKDF2 hash
            var hashResult = PasswordHasher.HashPassword(password);

            var newUser = new User
            {
                Email = normalizedEmail,
                FirstName = firstName.Trim(),
                LastName = lastName.Trim(),
                BirthDate = birthDate,
                PasswordHash = hashResult.Hash,
                PasswordSalt = hashResult.Salt,
                PasswordIterations = hashResult.Iterations,
                PasswordAlgorithm = hashResult.Algorithm,
                RoleId = userRole.RoleId,
                IsActive = true,
                MustChangePassword = false, // parolayı kullanıcı kendisi seçti
                CreatedBy = null            // kendi kendine kayıt
            };

            // 6. Kullanıcı + ilk parola geçmişi + audit TEK transaction'da: ya hepsi yazılır ya hiçbiri
            using (var conn = DbConnectionFactory.CreateConnection())
            {
                conn.Open();
                using (var trans = conn.BeginTransaction())
                {
                    try
                    {
                        int newUserId = _userRepo.InsertUser(newUser, trans);
                        _historyRepo.AddHistory(newUserId, hashResult.Hash, hashResult.Salt, hashResult.Iterations, trans);
                        _audit.Log(newUserId, "USER_REGISTERED", $"Kullanıcı kendi hesabını oluşturdu: {normalizedEmail}", trans);

                        trans.Commit();
                        return DataResult<int>.Ok(newUserId, "Hesabınız oluşturuldu, giriş yapabilirsiniz.");
                    }
                    catch (Exception ex)
                    {
                        trans.Rollback();
                        return DataResult<int>.Fail("Kayıt sırasında veritabanı hatası oluştu: " + ex.Message);
                    }
                }
            }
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

        private const string LastAdminMessage = "Sistemde en az bir etkin yönetici kalmalıdır.";

        private static bool IsAdminRole(string roleName)
        {
            return string.Equals(roleName, "Admin", StringComparison.OrdinalIgnoreCase);
        }

        public Result SetUserActive(int userId, bool isActive)
        {
            _authz.EnsureAdmin();

            if (CurrentSession.UserId == userId && !isActive)
                return Result.Fail("Kendi yönetici hesabınızı pasif yapamazsınız.");

            // Yönerge §4.5: sistemde en az bir etkin yönetici kalmalı
            if (!isActive)
            {
                var target = _userRepo.GetById(userId);
                if (target != null && target.IsActive && IsAdminRole(target.RoleName) && _userRepo.CountActiveAdmins() <= 1)
                    return Result.Fail(LastAdminMessage);
            }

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

            if (CurrentSession.UserId == userId)
            {
                // Admin rolünün kimliği sabit (1) varsayılmaz: Roles tablosundan adıyla bulunur
                Role adminRole = _roleRepo.GetRoles().FirstOrDefault(r => string.Equals(r.RoleName, "Admin", StringComparison.OrdinalIgnoreCase));
                if (adminRole == null)
                    return Result.Fail("Roles tablosunda \"Admin\" rolü bulunamadı; rol değiştirilemedi.");
                if (newRoleId != adminRole.RoleId)
                    return Result.Fail("Kendi yönetici rolünüzü değiştiremezsiniz.");
            }

            // Yönerge §4.5: son etkin yönetici başka role düşürülemez
            var targetUser = _userRepo.GetById(userId);
            if (targetUser != null && targetUser.IsActive && IsAdminRole(targetUser.RoleName) && _userRepo.CountActiveAdmins() <= 1)
            {
                Role newRole = _roleRepo.GetRoles().FirstOrDefault(r => r.RoleId == newRoleId);
                if (newRole == null || !IsAdminRole(newRole.RoleName))
                    return Result.Fail(LastAdminMessage);
            }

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
