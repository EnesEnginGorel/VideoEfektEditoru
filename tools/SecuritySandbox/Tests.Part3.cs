using System;
using System.Data;
using System.Data.SqlClient;
using MyProject.BLL;
using MyProject.DAL;
using MyProject.Entities;
using MyProject.Helpers;

namespace SecuritySandbox
{
    internal static partial class Program
    {
        // 13 · F03 test senaryoları AUTH-02, AUTH-03, AUTH-04 (form satırları otomatik kanıta bağlansın diye)
        private static void Test13_FormScenarios(int roleUserId)
        {
            // AUTH-02 · Admin kendi rolünü değiştiremez (BLL: UserService.UpdateUserRole)
            var repo = new UserRepository { AdminCountEmailSuffix = "_slf@sandbox.local" };   // yalnız bu testin yöneticileri sayılır
            var svc = new UserService(repo, Roles, new AuthorizationService(), Audit, new StubEmail());
            var self = MakeUser("g55_s1_slf@sandbox.local", "Admin", NewPassword(), 600000);
            var other = MakeUser("g55_s2_slf@sandbox.local", "Admin", NewPassword(), 600000);   // iki yönetici: red yalnız "kendi rolü" kuralından gelsin
            CurrentSession.Start(self.UserId, self.Email, "G55", "Sandbox", "Admin");
            var selfChange = svc.UpdateUserRole(self.UserId, roleUserId);
            Check("AUTH-02: Admin kendi rolünü User yapamaz (\"Kendi yönetici rolünüzü değiştiremezsiniz.\")",
                !selfChange.Success && selfChange.Message == "Kendi yönetici rolünüzü değiştiremezsiniz.", selfChange.Message);
            Check("AUTH-02: reddedilen istekten sonra rol hâlâ Admin", Users.GetById(self.UserId).RoleName == "Admin");
            var otherChange = svc.UpdateUserRole(other.UserId, roleUserId);
            Check("bilerek-boz: (AUTH-02) aynı Admin BAŞKA bir yöneticinin rolünü değiştirebilir", otherChange.Success, otherChange.Message);
            CurrentSession.Clear();

            // AUTH-03 · İlk girişte parola değişimi zorunlu: giriş bayrağı taşır, değişimden sonra bayrak kalkar.
            // (Ekran tarafı LoginForm: bayrak varsa ChangePasswordForm açılır; iptal edilirse Logout ve giriş yok.)
            string tempPw = NewPassword();
            var first = MakeUser("g55_first@sandbox.local", "User", tempPw, 600000);
            DbConnectionFactory.ExecuteNonQuery("UPDATE Users SET MustChangePassword = 1 WHERE UserId = @u", new[] { P("@u", first.UserId) });
            var auth = new AuthService();
            var login1 = auth.Login(first.Email, tempPw);
            Check("AUTH-03: geçici parolayla giriş MustChangePassword = true döndürür (ekran parola değişimini açar)",
                login1.Success && login1.Data != null && login1.Data.MustChangePassword, login1.Message);
            string newPw = NewPassword();
            var change = new PasswordService().ChangePassword(first.UserId, tempPw, newPw, newPw, isFirstLogin: true);
            Check("AUTH-03: parola değişince bayrak kalkar", change.Success && !Users.GetById(first.UserId).MustChangePassword, change.Message);
            auth.Logout();
            var login2 = auth.Login(first.Email, newPw);
            Check("bilerek-boz: (AUTH-03) değişimden sonraki girişte zorunluluk YOK", login2.Success && login2.Data != null && !login2.Data.MustChangePassword, login2.Message);
            auth.Logout();

            // AUTH-04 · Süresi dolmuş token reddedilir (kullanılmış token Test11'de)
            var owner = MakeUser("g55_expired@sandbox.local", "User", NewPassword(), 600000);
            string raw = Guid.NewGuid().ToString("N");
            DbConnectionFactory.ExecuteNonQuery(
                "INSERT INTO PasswordResetTokens (UserId, TokenHash, ExpiresAt, UsedAt, CreatedAt) VALUES (@u,@h,DATEADD(MINUTE,-1,SYSDATETIME()),NULL,DATEADD(MINUTE,-16,SYSDATETIME()))",
                new[] { P("@u", owner.UserId), new SqlParameter("@h", SqlDbType.Char, 64) { Value = TokenGenerator.HashToken(raw) } });
            string hashBefore = Users.GetById(owner.UserId).PasswordHash;
            string pw2 = NewPassword();
            var resetSvc = new PasswordResetService();
            var expired = resetSvc.ResetPasswordWithToken(raw, pw2, pw2);
            Check("AUTH-04: süresi dolmuş token reddedilir (\"süresi dolmuş\")", !expired.Success && expired.Message.Contains("süresi dolmuş"), expired.Message);
            Check("AUTH-04: reddedilen istekten sonra parola değişmedi", Users.GetById(owner.UserId).PasswordHash == hashBefore);
            string raw2 = Guid.NewGuid().ToString("N");
            DbConnectionFactory.ExecuteNonQuery(
                "INSERT INTO PasswordResetTokens (UserId, TokenHash, ExpiresAt, UsedAt, CreatedAt) VALUES (@u,@h,DATEADD(MINUTE,14,SYSDATETIME()),NULL,DATEADD(MINUTE,-1,SYSDATETIME()))",
                new[] { P("@u", owner.UserId), new SqlParameter("@h", SqlDbType.Char, 64) { Value = TokenGenerator.HashToken(raw2) } });
            var fresh = resetSvc.ResetPasswordWithToken(raw2, pw2, pw2);
            Check("bilerek-boz: (AUTH-04) süresi dolmamış token aynı yolla KABUL edilir", fresh.Success, fresh.Message);
        }
    }
}
