using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using MyProject.BLL;
using MyProject.DAL;
using MyProject.Entities;
using MyProject.Helpers;

namespace SecuritySandbox
{
    /// <summary>
    /// G55 güvenlik uyumu testi (DB'li). Test kullanıcıları g55_*@sandbox.local; başta ve sonda kendi kayıtlarını siler.
    /// "--deneme-db": hepsi yeni açılan ve sonda silinen G108_Deneme_… veritabanında koşar (asıl veritabanına hiç bağlanmaz).
    /// Gerçek hesaplara DOKUNMAZ. Parolalar sentetiktir (rastgele üretilir, yalnız bellekte).
    /// </summary>
    internal static partial class Program
    {
        private static int _failed, _total, _sabotage;
        private static readonly UserRepository Users = new UserRepository();
        private static readonly RoleRepository Roles = new RoleRepository();
        private static readonly AuditService Audit = new AuditService();
        private static DateTime _start;   // DB saatiyle: bu çalıştırmanın başı (yetim audit satırlarını silmek için)

        private static void Check(string name, bool ok, string detail = null)
        {
            if (name.StartsWith("bilerek-boz:", StringComparison.Ordinal)) _sabotage++;
            _total++;
            if (!ok) _failed++;
            Console.WriteLine((ok ? "GEÇTİ  " : "KALDI  ") + name + (!ok && detail != null ? "\n         -> " + detail : ""));
        }

        private static int Main(string[] args)
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            if (!args.Contains("--deneme-db")) return Run();

            string trial = TrialConnection();
            try
            {
                var setup = new DatabaseSetupService(trial, new string[0]);
                var installed = setup.Install(setup.Find());   // başarılıysa bütün bağlantılar deneme veritabanına yönelir
                if (!installed.Success) { Console.WriteLine("Deneme veritabanı kurulamadı: " + installed.Message); return 1; }
                Console.WriteLine("Deneme veritabanı: " + installed.Data.DatabaseName);
                return Run();
            }
            finally { DropTrial(trial); }
        }

        private static int Run()
        {
            MyProject.Video.PowerThrottling.DisableForCurrentProcess(); // Windows güç kısmasından çık (B-006): yoksa hız ölçümü E-çekirdekte 5× yavaş
            try { DbConnectionFactory.ExecuteScalar("SELECT 1;"); }
            catch (Exception ex)
            {
                Console.WriteLine("SQL Server'a bağlanılamadı: " + ex.Message);
                return 1;
            }
            try
            {
                // Veritabanı betiği uygulanmış mı?
                object col = DbConnectionFactory.ExecuteScalar("SELECT COL_LENGTH('Users','LockoutEndAt');");
                if (col == null || col == DBNull.Value)
                {
                    Console.WriteLine("Database/UpdateSecurity_G55.sql çalıştırılmamış: sqlcmd -S localhost -E -C -i Database/UpdateSecurity_G55.sql");
                    return 1;
                }
                _start = Convert.ToDateTime(DbConnectionFactory.ExecuteScalar("SELECT SYSDATETIME();"));
                Cleanup();
                RunAll();
            }
            catch (Exception ex)
            {
                Check("beklenmeyen istisna", false, ex.ToString());
            }
            finally
            {
                try { CurrentSession.Clear(); } catch { }
                try { Cleanup(); } catch (Exception ex) { Console.WriteLine("Temizlik hatası: " + ex.Message); }
            }

            Console.WriteLine();
            Console.WriteLine($"{_total - _failed}/{_total} kontrol geçti ({_sabotage} bilerek-boz).");
            if (_failed == 0 && _sabotage > 0) { Console.WriteLine("TÜM KONTROLLER GEÇTİ"); return 0; }
            Console.WriteLine(_failed > 0 ? "KALAN KONTROL VAR" : "bilerek-boz kontrolü yok");
            return 1;
        }

        // ---------------------------------------------------------------- yardımcılar

        private static SqlParameter P(string n, object v) { return new SqlParameter(n, v ?? DBNull.Value); }

        private static int RoleId(string name)
        {
            return Roles.GetRoles().First(r => string.Equals(r.RoleName, name, StringComparison.OrdinalIgnoreCase)).RoleId;
        }

        private static string NewPassword() { return TemporaryPasswordGenerator.Generate(14); }

        private static User MakeUser(string email, string role, string password, int iterations, bool legacyNullAlgorithm = false, bool active = true)
        {
            var h = PasswordHasher.HashPassword(password, iterations);
            int id = Users.InsertUser(new User
            {
                Email = email, FirstName = "G55", LastName = "Sandbox",
                PasswordHash = h.Hash, PasswordSalt = h.Salt, PasswordIterations = h.Iterations,
                PasswordAlgorithm = legacyNullAlgorithm ? null : h.Algorithm,
                RoleId = RoleId(role), IsActive = active, MustChangePassword = false
            });
            return Users.GetById(id);
        }

        private static void AddHistory(int userId, string password, int iterations, int minutesAgo)
        {
            var h = PasswordHasher.HashPassword(password, iterations);
            DbConnectionFactory.ExecuteNonQuery(
                "INSERT INTO PasswordHistories (UserId, PasswordHash, PasswordSalt, PasswordIterations, PasswordAlgorithm, CreatedAt) VALUES (@u,@h,@s,@i,NULL,DATEADD(MINUTE,-@m,SYSDATETIME()))",
                new[] { P("@u", userId), P("@h", h.Hash), P("@s", h.Salt), P("@i", iterations), P("@m", minutesAgo) });
        }

        private static int Scalar(string sql, params SqlParameter[] ps)
        {
            return Convert.ToInt32(DbConnectionFactory.ExecuteScalar(sql, ps));
        }

        private static int AuditCount(string eventType, int? userId)
        {
            if (userId.HasValue)
                return Scalar("SELECT COUNT(*) FROM AuditLogs WHERE EventType=@e AND UserId=@u AND CreatedAt>=@s", P("@e", eventType), P("@u", userId.Value), P("@s", _start));
            return Scalar("SELECT COUNT(*) FROM AuditLogs WHERE EventType=@e AND UserId IS NULL AND CreatedAt>=@s", P("@e", eventType), P("@s", _start));
        }

        private static void Cleanup()
        {
            const string like = "g55[_]%@sandbox.local";
            const string ids = "(SELECT UserId FROM Users WHERE Email LIKE @p)";
            DbConnectionFactory.ExecuteNonQuery("DELETE FROM AuditLogs WHERE UserId IN " + ids, new[] { P("@p", like) });
            DbConnectionFactory.ExecuteNonQuery("DELETE FROM PasswordResetTokens WHERE UserId IN " + ids, new[] { P("@p", like) });
            DbConnectionFactory.ExecuteNonQuery("DELETE FROM PasswordHistories WHERE UserId IN " + ids, new[] { P("@p", like) });
            // Sahipsiz (UserId NULL) satırlar: yalnız bu çalıştırmanın ürettiği olay türleri
            DbConnectionFactory.ExecuteNonQuery(
                "DELETE FROM AuditLogs WHERE UserId IS NULL AND CreatedAt >= @s AND EventType IN (N'LOGIN_FAILED', N'UNAUTHORIZED_ATTEMPT', N'INITIAL_ACCOUNTS_CREATED')",
                new[] { P("@s", _start) });
            DbConnectionFactory.ExecuteNonQuery("DELETE FROM Users WHERE Email LIKE @p", new[] { P("@p", like) });
            // E-posta dosyaları
            try
            {
                string dir = EmailService.LogFolder;
                if (Directory.Exists(dir))
                    foreach (var f in Directory.GetFiles(dir, "Email_*_g55_*_sandbox_local.txt")) File.Delete(f);
            }
            catch { }
        }

        private sealed class StubEmail : IEmailService
        {
            public int ResetSent;
            public Task SendTemporaryPasswordAsync(string to, string temporaryPassword) { return Task.FromResult(0); }
            public Task SendPasswordResetLinkAsync(string to, string resetToken) { ResetSent++; return Task.FromResult(0); }
            public Task SendPasswordChangedNoticeAsync(string to) { return Task.FromResult(0); }
        }

        private static void RunAll()
        {
            Test1_Derivation();
            Test2_Speed();
            int roleUser = RoleId("User");
            Test3_UpgradeOnLogin();
            Test4_HistoryMixed();
            Test5_Lockout();
            Test6_AuditNoPersonalData();
            Test7_TemporaryPassword();
            Test8_LastAdmin(roleUser);
            Test9_Unauthorized();
            Test10_ResetRateLimit();
            Test11_NoticeEmail();
            Test12_Setup();
            Test13_FormScenarios(roleUser);
            Test14_DatabaseSetup();
        }
    }
}
