using System;
using System.Linq;
using MyProject.DAL;
using MyProject.Entities;
using MyProject.Helpers;

namespace MyProject.BLL
{
    /// <summary>Başlangıç hesapları ve bir kereliğine gösterilecek geçici parolaları. Parolalar yalnız bu nesnede, bellekte durur.</summary>
    public sealed class InitialAccountsInfo
    {
        public string AdminEmail { get; set; }
        public string AdminPassword { get; set; }
        public string UserEmail { get; set; }
        public string UserPassword { get; set; }
    }

    /// <summary>
    /// Yönerge §3.1 ve §4.5: sistemde hiç Admin yoksa ilk Admin ve bir User hesabı oluşturur.
    /// Parolalar rastgele geçici parolalardır (TemporaryPasswordGenerator, 12 karakter), MustChangePassword = 1;
    /// düz metin hiçbir yere yazılmaz (log, dosya, SQL) — yalnız dönüş değerinde BİR KEZ döner.
    /// Admin zaten varsa hiçbir şey yapmaz (mevcut veritabanı etkilenmez).
    /// </summary>
    public class SetupService
    {
        public const string DefaultAdminEmail = "admin@vfx.local";
        public const string DefaultUserEmail = "user@vfx.local";

        private readonly UserRepository _userRepo;
        private readonly RoleRepository _roleRepo;
        private readonly PasswordHistoryRepository _historyRepo = new PasswordHistoryRepository();
        private readonly AuditService _audit;
        private readonly Func<bool> _adminExists;
        private readonly string _adminEmail;
        private readonly string _userEmail;

        public SetupService()
        {
            _userRepo = new UserRepository();
            _roleRepo = new RoleRepository();
            _audit = new AuditService();
            _adminEmail = DefaultAdminEmail;
            _userEmail = DefaultUserEmail;
            _adminExists = () => _userRepo.CountActiveAdmins() > 0 || AnyAdminAtAll();
        }

        /// <summary>Test kurucusu: "Admin var mı" denetimi ve hesap e-postaları dışarıdan verilir (gerçek yöneticilere dokunulmaz).</summary>
        public SetupService(Func<bool> adminExists, string adminEmail, string userEmail)
        {
            _userRepo = new UserRepository();
            _roleRepo = new RoleRepository();
            _audit = new AuditService();
            _adminExists = adminExists;
            _adminEmail = adminEmail;
            _userEmail = userEmail;
        }

        // Pasif de olsa Admin rolünde biri varsa kurulum yapılmış sayılır (pasif yönetici yeniden etkinleştirilebilir).
        private bool AnyAdminAtAll()
        {
            try { return _userRepo.GetAll().Any(u => string.Equals(u.RoleName, "Admin", StringComparison.OrdinalIgnoreCase)); }
            catch { return true; } // veritabanı okunamıyorsa yeni hesap açma
        }

        /// <summary>Data = oluşturulan hesaplar (parolalarla) ya da null (Admin zaten var → hiçbir şey yapılmadı).</summary>
        public DataResult<InitialAccountsInfo> EnsureInitialAccounts()
        {
            try
            {
                if (_adminExists()) return DataResult<InitialAccountsInfo>.Ok(null, "Yönetici hesabı zaten var.");

                Role adminRole = null, userRole = null;
                foreach (var r in _roleRepo.GetRoles())
                {
                    if (string.Equals(r.RoleName, "Admin", StringComparison.OrdinalIgnoreCase)) adminRole = r;
                    if (string.Equals(r.RoleName, "User", StringComparison.OrdinalIgnoreCase)) userRole = r;
                }
                if (adminRole == null || userRole == null)
                    return DataResult<InitialAccountsInfo>.Fail("Roles tablosunda 'Admin' ve 'User' rolleri tanımlı olmalı (Database/CreateDatabase.sql).");
                if (_userRepo.GetByEmail(_adminEmail) != null)
                    return DataResult<InitialAccountsInfo>.Fail("Başlangıç yönetici e-postası (" + _adminEmail + ") başka bir rolde kayıtlı; otomatik hesap açılamadı.");

                var info = new InitialAccountsInfo { AdminEmail = _adminEmail, AdminPassword = TemporaryPasswordGenerator.Generate(SecurityPolicy.TemporaryPasswordLength) };
                bool createUser = _userRepo.GetByEmail(_userEmail) == null;
                if (createUser)
                {
                    info.UserEmail = _userEmail;
                    info.UserPassword = TemporaryPasswordGenerator.Generate(SecurityPolicy.TemporaryPasswordLength);
                }

                using (var conn = DbConnectionFactory.CreateConnection())
                {
                    conn.Open();
                    using (var trans = conn.BeginTransaction())
                    {
                        try
                        {
                            Insert(_adminEmail, "Sistem", "Yöneticisi", adminRole.RoleId, info.AdminPassword, trans);
                            if (createUser) Insert(_userEmail, "Örnek", "Kullanıcı", userRole.RoleId, info.UserPassword, trans);
                            _audit.Log(null, "INITIAL_ACCOUNTS_CREATED", createUser
                                ? "Başlangıç yönetici ve kullanıcı hesapları oluşturuldu (geçici parola, ilk girişte değiştirilecek)."
                                : "Başlangıç yönetici hesabı oluşturuldu (geçici parola, ilk girişte değiştirilecek).", trans);
                            trans.Commit();
                        }
                        catch
                        {
                            trans.Rollback();
                            throw;
                        }
                    }
                }
                return DataResult<InitialAccountsInfo>.Ok(info, "Başlangıç hesapları oluşturuldu.");
            }
            catch (Exception ex)
            {
                return DataResult<InitialAccountsInfo>.Fail("Başlangıç hesapları oluşturulamadı: " + ex.Message);
            }
        }

        private void Insert(string email, string first, string last, int roleId, string password, System.Data.SqlClient.SqlTransaction trans)
        {
            var h = PasswordHasher.HashPassword(password);
            int id = _userRepo.InsertUser(new User
            {
                Email = email,
                FirstName = first,
                LastName = last,
                PasswordHash = h.Hash,
                PasswordSalt = h.Salt,
                PasswordIterations = h.Iterations,
                PasswordAlgorithm = h.Algorithm,
                RoleId = roleId,
                IsActive = true,
                MustChangePassword = true,
                CreatedBy = null
            }, trans);
            _historyRepo.AddHistory(id, h.Hash, h.Salt, h.Iterations, trans);
        }
    }
}
