using System;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Linq;
using System.Text;
using MyProject.BLL;
using MyProject.DAL;
using MyProject.Entities;
using MyProject.Helpers;

namespace SecuritySandbox
{
    internal static partial class Program
    {
        // 7 · geçici parola
        private static void Test7_TemporaryPassword()
        {
            bool allOk = true; int shortest = int.MaxValue;
            for (int i = 0; i < 200; i++)
            {
                string p = TemporaryPasswordGenerator.Generate();
                shortest = Math.Min(shortest, p.Length);
                if (p.Length < 12 || !PasswordPolicyValidator.Validate(p).IsValid) allOk = false;
            }
            Check($"200 geçici parolanın hepsi ≥ 12 karakter ve politikadan geçer (en kısa {shortest})", allOk);
            Check("bilerek-boz: 8 karakter istense bile alt sınır 12 uygulanır", TemporaryPasswordGenerator.Generate(8).Length >= 12);
            Check("bilerek-boz: politika denetçisi kısa (5 karakter) parolayı reddeder", !PasswordPolicyValidator.Validate("Ab1!x").IsValid);
        }

        // 8 · son etkin Admin
        private static void Test8_LastAdmin(int roleUserId)
        {
            int roleAdminId = RoleId("Admin");
            var repo = new UserRepository { AdminCountEmailSuffix = "_adm@sandbox.local" };   // yalnız bu testin yöneticileri sayılır
            var svc = new UserService(repo, Roles, new AuthorizationService(), Audit, new StubEmail());
            var a1 = MakeUser("g55_a1_adm@sandbox.local", "Admin", NewPassword(), 600000);
            var a2 = MakeUser("g55_a2_adm@sandbox.local", "Admin", NewPassword(), 600000);
            const string msg = "Sistemde en az bir etkin yönetici kalmalıdır.";

            CurrentSession.Start(a1.UserId, a1.Email, "G55", "Sandbox", "Admin");
            Check("iki etkin Admin varken sayaç 2", repo.CountActiveAdmins() == 2);
            var d1 = svc.SetUserActive(a2.UserId, false);
            Check("iki Admin varken birini pasife almak GEÇER", d1.Success, d1.Message);

            CurrentSession.Start(a2.UserId, a2.Email, "G55", "Sandbox", "Admin");   // oturum iddiası: pasifleşen yönetici (kendi kendine engel olmasın)
            var d2 = svc.SetUserActive(a1.UserId, false);
            Check("bilerek-boz: tek kalan etkin Admin pasife alınamaz", !d2.Success && d2.Message == msg, d2.Message);
            var d3 = svc.UpdateUserRole(a1.UserId, roleUserId);
            Check("bilerek-boz: tek kalan etkin Admin'in rolü düşürülemez", !d3.Success && d3.Message == msg, d3.Message);
            Check("reddedilen işlemler veriyi değiştirmedi", Users.GetById(a1.UserId).IsActive && Users.GetById(a1.UserId).RoleName == "Admin");
            var d4 = svc.UpdateUserRole(a1.UserId, roleAdminId);
            Check("Admin → Admin (rol aynı kalıyor) reddedilmez", d4.Success, d4.Message);

            CurrentSession.Start(a1.UserId, a1.Email, "G55", "Sandbox", "Admin");
            svc.SetUserActive(a2.UserId, true);
            var d5 = svc.UpdateUserRole(a2.UserId, roleUserId);
            Check("iki Admin varken birinin rolünü düşürmek GEÇER", d5.Success && Users.GetById(a2.UserId).RoleName == "User", d5.Message);
            CurrentSession.Clear();
        }

        // 9 · yetkisiz girişim
        private static void AdminOnlyOperation() { new AuthorizationService().EnsureAdmin(); }
        private static void LoginRequiredOperation() { new AuthorizationService().EnsureAuthenticated(); }

        private static void Test9_Unauthorized()
        {
            var u = MakeUser("g55_plain@sandbox.local", "User", NewPassword(), 600000);
            CurrentSession.Start(u.UserId, u.Email, "G55", "Sandbox", "User");
            bool threw = false;
            try { AdminOnlyOperation(); } catch (UnauthorizedAccessException) { threw = true; }
            Check("EnsureAdmin User oturumunda istisna fırlatır (davranış aynı)", threw);
            var dt = DbConnectionFactory.ExecuteQuery("SELECT Description FROM AuditLogs WHERE EventType=N'UNAUTHORIZED_ATTEMPT' AND UserId=@u", new[] { P("@u", u.UserId) });
            Check("UNAUTHORIZED_ATTEMPT satırı: kullanıcı kimliği + çağıran metot adı, e-posta yok",
                dt.Rows.Count == 1 && dt.Rows[0][0].ToString().Contains("AdminOnlyOperation") && !dt.Rows[0][0].ToString().Contains("@"),
                dt.Rows.Count > 0 ? dt.Rows[0][0].ToString() : "satır yok");
            CurrentSession.Clear();
            int before = AuditCount("UNAUTHORIZED_ATTEMPT", null);
            bool threw2 = false;
            try { LoginRequiredOperation(); } catch (UnauthorizedAccessException) { threw2 = true; }
            Check("EnsureAuthenticated oturumsuzken istisna fırlatır ve audit yazar (UserId NULL)", threw2 && AuditCount("UNAUTHORIZED_ATTEMPT", null) == before + 1);
            CurrentSession.Start(u.UserId, u.Email, "G55", "Sandbox", "Admin");
            bool threw3 = false; int c0 = AuditCount("UNAUTHORIZED_ATTEMPT", u.UserId);
            try { AdminOnlyOperation(); } catch (UnauthorizedAccessException) { threw3 = true; }
            Check("bilerek-boz: Admin oturumunda istisna YOK ve audit satırı eklenmez", !threw3 && AuditCount("UNAUTHORIZED_ATTEMPT", u.UserId) == c0);
            CurrentSession.Clear();
        }

        // 10 · sıfırlama talep sınırı
        private static void Test10_ResetRateLimit()
        {
            var mail = new StubEmail();
            var svc = new PasswordResetService(new UserRepository(), new PasswordResetTokenRepository(), new PasswordHistoryRepository(), Audit, mail);
            var u = MakeUser("g55_reset@sandbox.local", "User", NewPassword(), 600000);
            Func<string, DataResult<string>> req = e => svc.RequestPasswordResetAsync(e).GetAwaiter().GetResult();
            Func<int> tokenCount = () => Scalar("SELECT COUNT(*) FROM PasswordResetTokens WHERE UserId=@u", P("@u", u.UserId));
            Action<int> backdate = minutes => DbConnectionFactory.ExecuteNonQuery(
                "UPDATE PasswordResetTokens SET CreatedAt = DATEADD(MINUTE,-@m,CreatedAt) WHERE UserId=@u", new[] { P("@u", u.UserId), P("@m", minutes) });

            var r1 = req(u.Email);
            Check("1. talep token üretir ve e-posta gönderir", r1.Success && !string.IsNullOrEmpty(r1.Data) && tokenCount() == 1 && mail.ResetSent == 1);
            var r2 = req(u.Email);
            Check("2. talep (60 sn içinde) token ÜRETMEZ, e-posta göndermez", r2.Success && string.IsNullOrEmpty(r2.Data) && tokenCount() == 1 && mail.ResetSent == 1);
            Check("RESET_RATE_LIMITED audit satırı yazıldı", AuditCount("RESET_RATE_LIMITED", u.UserId) == 1);
            var unk = req("g55_hic_kayitli_degil@sandbox.local");
            Check("tanımsız e-posta mesajı kayıtlı e-postanınkiyle (ve sınırlanmış olanla) aynı",
                unk.Message == r1.Message && unk.Message == r2.Message && unk.Message == SecurityPolicy.ResetRequestedMessage,
                unk.Message + " | " + r1.Message + " | " + r2.Message);

            backdate(2);                     // 60 sn penceresi boşaldı; 15 dk'da 1 token
            var r3 = req(u.Email);           // 2. token
            backdate(2);
            var r4 = req(u.Email);           // 3. token
            backdate(2);
            var r5 = req(u.Email);           // 15 dk'da 3 var → sınırlı
            Check("15 dk / 3 sınırı: 2. ve 3. token üretilir", !string.IsNullOrEmpty(r3.Data) && !string.IsNullOrEmpty(r4.Data));
            Check("15 dk / 3 sınırı: 4. talep (15 dk içinde 3 token varken) reddedilir", string.IsNullOrEmpty(r5.Data) && tokenCount() == 3 && AuditCount("RESET_RATE_LIMITED", u.UserId) == 2);
            backdate(20);                    // hepsi 15 dk'dan eski
            var r6 = req(u.Email);
            Check("bilerek-boz: 15 dk geçince yeniden token üretilir", !string.IsNullOrEmpty(r6.Data));

            // 24 sa / 10
            DbConnectionFactory.ExecuteNonQuery("DELETE FROM PasswordResetTokens WHERE UserId=@u", new[] { P("@u", u.UserId) });
            for (int i = 0; i < 9; i++) InsertOldToken(u.UserId);
            var r7 = req(u.Email);
            Check("bilerek-boz: 24 sa içinde 9 token varken 10. talep GEÇER", !string.IsNullOrEmpty(r7.Data) && tokenCount() == 10);
            DbConnectionFactory.ExecuteNonQuery("UPDATE PasswordResetTokens SET CreatedAt = DATEADD(HOUR,-2,SYSDATETIME()) WHERE UserId=@u", new[] { P("@u", u.UserId) });
            var r8 = req(u.Email);
            Check("24 sa / 10 sınırı: 10 token varken 11. talep reddedilir", string.IsNullOrEmpty(r8.Data) && tokenCount() == 10 && AuditCount("RESET_RATE_LIMITED", u.UserId) == 3);
        }

        private static void InsertOldToken(int userId)
        {
            string hash = TokenGenerator.HashToken(Guid.NewGuid().ToString("N"));
            DbConnectionFactory.ExecuteNonQuery(
                "INSERT INTO PasswordResetTokens (UserId, TokenHash, ExpiresAt, UsedAt, CreatedAt) VALUES (@u,@h,DATEADD(MINUTE,30,SYSDATETIME()),SYSDATETIME(),DATEADD(HOUR,-2,SYSDATETIME()))",
                new[] { P("@u", userId), new SqlParameter("@h", SqlDbType.Char, 64) { Value = hash } });
        }

        // 11 · bilgilendirme e-postası
        private static void Test11_NoticeEmail()
        {
            string folder = EmailService.LogFolder;
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            Check("SentEmails klasörü %LOCALAPPDATA% altında, C:\\Proje değil",
                folder.StartsWith(localApp, StringComparison.OrdinalIgnoreCase) && folder.IndexOf("\\Proje", StringComparison.OrdinalIgnoreCase) < 0, folder);

            var svc = new PasswordResetService();   // gerçek EmailService (dosya yazar)
            var u = MakeUser("g55_notice@sandbox.local", "User", NewPassword(), 600000);
            var req = svc.RequestPasswordResetAsync(u.Email).GetAwaiter().GetResult();
            // aynı kullanıcının ikinci, hâlâ açık tokenı (sıfırlamadan sonra geçersiz olmalı)
            string otherHash = TokenGenerator.HashToken(Guid.NewGuid().ToString("N"));
            DbConnectionFactory.ExecuteNonQuery(
                "INSERT INTO PasswordResetTokens (UserId, TokenHash, ExpiresAt, UsedAt, CreatedAt) VALUES (@u,@h,DATEADD(MINUTE,10,SYSDATETIME()),NULL,SYSDATETIME())",
                new[] { P("@u", u.UserId), new SqlParameter("@h", SqlDbType.Char, 64) { Value = otherHash } });
            string newPw = NewPassword();
            var rr = svc.ResetPasswordWithToken(req.Data, newPw, newPw);
            Check("token ile sıfırlama başarılı", rr.Success, rr.Message);
            var files = Directory.Exists(folder) ? Directory.GetFiles(folder, "*g55_notice_sandbox_local.txt") : new string[0];
            bool noticeWritten = files.Any(f => File.ReadAllText(f, Encoding.UTF8).Contains("Parolanız değiştirildi; bu işlemi siz yapmadıysanız yöneticiye başvurun."));
            Check($"parola değişti bilgilendirme e-postası SentEmails'e yazıldı ({files.Length} dosya)", noticeWritten);
            Check("diğer açık token(lar) geçersizleşti (InvalidateOtherTokens)", Scalar("SELECT COUNT(*) FROM PasswordResetTokens WHERE UserId=@u AND UsedAt IS NULL", P("@u", u.UserId)) == 0);
            var after = Users.GetById(u.UserId);
            Check("yeni parola 600000 iterasyonla yazıldı ve doğrulanır", after.PasswordIterations == 600000 && PasswordHasher.Verify(newPw, after.PasswordHash, after.PasswordSalt, 600000));
            var again = svc.ResetPasswordWithToken(req.Data, NewPassword(), "x");
            Check("bilerek-boz: aynı token ikinci kez kullanılamaz", !again.Success);
        }

        // 12 · başlangıç hesapları
        private static void Test12_Setup()
        {
            const string ea = "g55_admin@sandbox.local", eu = "g55_user@sandbox.local";
            Func<bool> adminExists = () => Scalar("SELECT COUNT(*) FROM Users WHERE Email=@e", P("@e", ea)) > 0;
            var setup = new SetupService(adminExists, ea, eu);
            int before = Scalar("SELECT COUNT(*) FROM Users WHERE Email LIKE @p", P("@p", "g55[_]%@sandbox.local"));
            var r = setup.EnsureInitialAccounts();
            Check("Admin yokken EnsureInitialAccounts iki hesap oluşturur", r.Success && r.Data != null &&
                Scalar("SELECT COUNT(*) FROM Users WHERE Email LIKE @p", P("@p", "g55[_]%@sandbox.local")) == before + 2, r.Message);
            if (r.Data == null) return;
            var a = Users.GetByEmail(ea); var us = Users.GetByEmail(eu);
            Check("Admin rolü + User rolü, MustChangePassword = 1, 600000 iterasyon",
                a != null && us != null && a.RoleName == "Admin" && us.RoleName == "User" && a.MustChangePassword && us.MustChangePassword
                && a.PasswordIterations == 600000 && us.PasswordIterations == 600000);
            Check("parolalar ≥ 12 karakter ve politikaya uygun, ikisi farklı",
                r.Data.AdminPassword.Length >= 12 && r.Data.UserPassword.Length >= 12 && PasswordPolicyValidator.Validate(r.Data.AdminPassword).IsValid
                && PasswordPolicyValidator.Validate(r.Data.UserPassword).IsValid && r.Data.AdminPassword != r.Data.UserPassword);
            var login = new AuthService().Login(ea, r.Data.AdminPassword);
            Check("dönen geçici parola ile giriş yapılır (MustChangePassword bayrağıyla)", login.Success && login.Data.MustChangePassword, login.Message);
            CurrentSession.Clear();
            Check("INITIAL_ACCOUNTS_CREATED audit satırı var ve parola/e-posta içermez",
                DbConnectionFactory.ExecuteQuery("SELECT Description FROM AuditLogs WHERE EventType=N'INITIAL_ACCOUNTS_CREATED' AND CreatedAt>=@s", new[] { P("@s", _start) })
                    .Rows.Cast<DataRow>().Any(x => !x[0].ToString().Contains(r.Data.AdminPassword) && !x[0].ToString().Contains(r.Data.UserPassword) && !x[0].ToString().Contains("@")));
            var again = setup.EnsureInitialAccounts();
            Check("bilerek-boz: ikinci çağrı hiçbir şey yapmaz (Admin var)", again.Success && again.Data == null &&
                Scalar("SELECT COUNT(*) FROM Users WHERE Email LIKE @p", P("@p", "g55[_]%@sandbox.local")) == before + 2);
        }
    }
}
