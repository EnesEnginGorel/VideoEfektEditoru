using System;
using System.Data;
using System.Diagnostics;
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
        // 1 · CNG = Rfc2898
        private static void Test1_Derivation()
        {
            var cases = new[]
            {
                new { Pwd = "password", Salt = "saltSALTsaltSALT" },
                new { Pwd = "Sentetik!Parola-Ç9", Salt = "tuz-ÖĞÜ-123456" },
                new { Pwd = "x", Salt = "0123456789abcdef" }
            };
            foreach (int iter in new[] { 1, 600000 })
            {
                bool allEqual = true;
                foreach (var c in cases)
                {
                    byte[] salt = Encoding.UTF8.GetBytes(c.Salt);
                    byte[] a = Pbkdf2Native.DeriveSha256(c.Pwd, salt, iter, 32);
                    byte[] b = Pbkdf2Native.DeriveManaged(c.Pwd, salt, iter, 32);
                    if (!a.SequenceEqual(b)) allEqual = false;
                }
                Check($"CNG türetme = Rfc2898 türetme (3 vektör, {iter} iterasyon)", allEqual);
            }
            Check("yerel (CNG) yol kullanıldı", Pbkdf2Native.LastUsedNative, "bcrypt.dll çağrısı başarısız → Rfc2898'e düşüldü (yavaş ama doğru)");
            string known = BitConverter.ToString(Pbkdf2Native.DeriveSha256("password", Encoding.ASCII.GetBytes("salt"), 1, 32)).Replace("-", "").ToLowerInvariant();
            Check("bilinen PBKDF2-HMAC-SHA256 test vektörü (password/salt/1)", known == "120fb6cffcf8b32c43e7225256c4f837a86548c92ccc35480805987cb70be17b", known);
            byte[] s1 = Encoding.UTF8.GetBytes("salt-1"), s2 = Encoding.UTF8.GetBytes("salt-2");
            Check("bilerek-boz: farklı tuzda farklı çıktı",
                !Pbkdf2Native.DeriveSha256("password", s1, 1000, 32).SequenceEqual(Pbkdf2Native.DeriveSha256("password", s2, 1000, 32)));
            Check("varsayılan iterasyon 600000 ve algoritma adı", PasswordHasher.DefaultIterations == 600000 && PasswordHasher.HashPassword("Aa1!aaaaaaaa").Algorithm == "PBKDF2-HMAC-SHA256");
        }

        // 2 · hız
        private static void Test2_Speed()
        {
            var h = PasswordHasher.HashPassword("Hiz-Testi-9!x");
            PasswordHasher.Verify("Hiz-Testi-9!x", h.Hash, h.Salt, h.Iterations); // ısınma
            var sw = Stopwatch.StartNew();
            const int n = 3;
            for (int i = 0; i < n; i++) PasswordHasher.Verify("Hiz-Testi-9!x", h.Hash, h.Salt, h.Iterations);
            double ms = sw.Elapsed.TotalMilliseconds / n;
            bool strict = Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1";
            if (strict) Check($"600000 iterasyon doğrulama ≤ 300 ms (ölçülen {ms:F0} ms)", ms <= 300);
            else Console.WriteLine($"BİLGİ   600000 iterasyon doğrulama = {ms:F0} ms (kapı yalnız VFX_PERF_STRICT=1 iken: ≤ 300 ms)");
            Check("bilerek-boz: yanlış parola doğrulanmaz, doğrusu doğrulanır",
                PasswordHasher.Verify("Hiz-Testi-9!x", h.Hash, h.Salt, h.Iterations) && !PasswordHasher.Verify("Hiz-Testi-9!y", h.Hash, h.Salt, h.Iterations));
        }

        // 3 · şeffaf yükseltme
        private static void Test3_UpgradeOnLogin()
        {
            string pw = NewPassword();
            var u = MakeUser("g55_upgrade@sandbox.local", "User", pw, 100000, legacyNullAlgorithm: true);
            AddHistory(u.UserId, NewPassword(), 100000, 10);
            int hist0 = Scalar("SELECT COUNT(*) FROM PasswordHistories WHERE UserId=@u", P("@u", u.UserId));

            var auth = new AuthService();
            auth.Login(u.Email, pw + "x");   // yanlış parola yükseltmez
            var afterBad = Users.GetById(u.UserId);
            Check("bilerek-boz: yanlış parola hash'i yükseltmez (iterasyon 100000 kalır)", afterBad.PasswordIterations == 100000 && afterBad.PasswordAlgorithm == null);

            var r = auth.Login(u.Email, pw);
            var after = Users.GetById(u.UserId);
            Check("100000 iterasyonlu eski kullanıcı doğru parolayla girer", r.Success, r.Message);
            Check("giriş sonrası kayıt 600000 iterasyon + PasswordAlgorithm dolu", after.PasswordIterations == 600000 && after.PasswordAlgorithm == "PBKDF2-HMAC-SHA256",
                $"iter={after.PasswordIterations} alg={after.PasswordAlgorithm}");
            Check("hash ve tuz değişti (yeniden hash'lendi)", after.PasswordHash != u.PasswordHash && after.PasswordSalt != u.PasswordSalt);
            Check("PasswordHistories satır sayısı değişmedi", Scalar("SELECT COUNT(*) FROM PasswordHistories WHERE UserId=@u", P("@u", u.UserId)) == hist0);
            Check("PASSWORD_HASH_UPGRADED audit satırı yazıldı", AuditCount("PASSWORD_HASH_UPGRADED", u.UserId) == 1);
            CurrentSession.Clear();
            var r2 = auth.Login(u.Email, pw);
            Check("yükseltilmiş hesapla tekrar giriş çalışır ve tekrar yükseltme yapılmaz", r2.Success && AuditCount("PASSWORD_HASH_UPGRADED", u.UserId) == 1);
            CurrentSession.Clear();

            // PasswordIterations NULL (en eski kayıt) = 100000 sayılır
            string pw2 = NewPassword();
            var u2 = MakeUser("g55_upgrade_null@sandbox.local", "User", pw2, 100000, legacyNullAlgorithm: true);
            DbConnectionFactory.ExecuteNonQuery("UPDATE Users SET PasswordIterations = NULL WHERE UserId=@u", new[] { P("@u", u2.UserId) });
            var r3 = auth.Login(u2.Email, pw2);
            Check("PasswordIterations NULL olan eski kayıt da girer ve yükseltilir", r3.Success && Users.GetById(u2.UserId).PasswordIterations == 600000, r3.Message);
            CurrentSession.Clear();
        }

        // 4 · son 3 parola: eski + yeni geçmiş birlikte
        private static void Test4_HistoryMixed()
        {
            string cur = NewPassword(), oldLegacy = NewPassword(), oldNew = NewPassword();
            var u = MakeUser("g55_history@sandbox.local", "User", cur, 600000);
            AddHistory(u.UserId, oldLegacy, 100000, 30);   // eski kayıt (100000)
            AddHistory(u.UserId, oldNew, 600000, 20);      // yeni kayıt (600000)
            var svc = new PasswordService();
            var r1 = svc.ChangePassword(u.UserId, cur, oldLegacy, oldLegacy);
            var r2 = svc.ChangePassword(u.UserId, cur, oldNew, oldNew);
            Check("son 3 parola: 100000 iterasyonlu geçmiş parola reddedilir", !r1.Success && r1.Message.Contains("son 3"), r1.Message);
            Check("son 3 parola: 600000 iterasyonlu geçmiş parola reddedilir", !r2.Success && r2.Message.Contains("son 3"), r2.Message);
            string fresh = NewPassword();
            var r3 = svc.ChangePassword(u.UserId, cur, fresh, fresh);
            Check("bilerek-boz: geçmişte olmayan yeni parola kabul edilir", r3.Success, r3.Message);
            var after = Users.GetById(u.UserId);
            Check("değişen parola yeni iterasyonla yazıldı", after.PasswordIterations == 600000 && PasswordHasher.Verify(fresh, after.PasswordHash, after.PasswordSalt, after.PasswordIterations.Value));
        }

        // 5 · giriş kilidi
        private static void Test5_Lockout()
        {
            string pw = NewPassword();
            var u = MakeUser("g55_lock@sandbox.local", "User", pw, 600000);
            var auth = new AuthService();
            var unknown = auth.Login("g55_yok_boyle_biri@sandbox.local", pw);

            for (int i = 0; i < 4; i++) auth.Login(u.Email, pw + "x");
            var mid = Users.GetById(u.UserId);
            Check("bilerek-boz: 4 hatalı denemede kilit YOK", mid.FailedLoginCount == 4 && mid.LockoutEndAt == null && !mid.IsLockedNow);
            var okAfter4 = auth.Login(u.Email, pw);
            var reset = Users.GetById(u.UserId);
            Check("4 hatadan sonra doğru parola girer, sayaç sıfırlanır", okAfter4.Success && reset.FailedLoginCount == 0, okAfter4.Message);
            CurrentSession.Clear();

            for (int i = 0; i < 5; i++) auth.Login(u.Email, pw + "x");
            var locked = Users.GetById(u.UserId);
            double minutesLeft = locked.LockoutEndAt.HasValue ? (locked.LockoutEndAt.Value - Users.GetDbNow()).TotalMinutes : -1;
            Check("5 hatalı parola → hesap kilitlendi (LockoutEndAt ≈ şimdi+15 dk, sayaç 0)",
                locked.IsLockedNow && locked.FailedLoginCount == 0 && minutesLeft > 14 && minutesLeft <= 15.01, "kalan dk: " + minutesLeft);
            Check("LOGIN_LOCKED audit satırı yazıldı", AuditCount("LOGIN_LOCKED", u.UserId) == 1);

            var sixth = auth.Login(u.Email, pw);
            Check("6. denemede DOĞRU parola da reddedilir", !sixth.Success && !CurrentSession.IsAuthenticated);
            Check("kilitli hesap mesajı tanımsız e-postanınkiyle bayt bayt aynı",
                Encoding.UTF8.GetBytes(sixth.Message).SequenceEqual(Encoding.UTF8.GetBytes(unknown.Message)) && sixth.Message == SecurityPolicy.LoginFailedMessage,
                "kilitli: " + sixth.Message + " | tanımsız: " + unknown.Message);
            var wrongPwd = auth.Login(u.Email, "Baska-Bir-Parola9!");
            Check("hatalı parola mesajı da aynı (kilit öncesi/sonrası ayırt edilemez)", wrongPwd.Message == unknown.Message);

            DbConnectionFactory.ExecuteNonQuery("UPDATE Users SET LockoutEndAt = DATEADD(MINUTE,-1,SYSDATETIME()) WHERE UserId=@u", new[] { P("@u", u.UserId) });
            var unlocked = auth.Login(u.Email, pw);
            var final = Users.GetById(u.UserId);
            Check("kilit süresi dolunca doğru parola girer; sayaç 0, LockoutEndAt NULL",
                unlocked.Success && final.FailedLoginCount == 0 && final.LockoutEndAt == null, unlocked.Message);
            CurrentSession.Clear();

            // pasif hesap: mesaj yalnız doğru parolada gösterilir
            string pw2 = NewPassword();
            var inactive = MakeUser("g55_inactive@sandbox.local", "User", pw2, 600000, active: false);
            var wrongInactive = auth.Login(inactive.Email, pw2 + "x");
            var rightInactive = auth.Login(inactive.Email, pw2);
            Check("pasif hesap + yanlış parola = genel mesaj (pasifliği ele vermez)", !wrongInactive.Success && wrongInactive.Message == SecurityPolicy.LoginFailedMessage);
            Check("pasif hesap + doğru parola = pasif mesajı", !rightInactive.Success && rightInactive.Message.Contains("devre dışı"));
        }

        // 6 · logda kişisel veri yok
        private static void Test6_AuditNoPersonalData()
        {
            string ghost = "g55_tanimsiz_adres@sandbox.local";
            new AuthService().Login(ghost, "Rastgele-Parola-9!x");
            var dt = DbConnectionFactory.ExecuteQuery(
                "SELECT TOP 1 Description FROM AuditLogs WHERE EventType=N'LOGIN_FAILED' AND UserId IS NULL AND CreatedAt>=@s ORDER BY AuditLogId DESC", new[] { P("@s", _start) });
            string d = dt.Rows.Count > 0 ? dt.Rows[0][0].ToString() : "";
            Check("tanımsız e-posta LOGIN_FAILED satırı e-posta adresini içermez", d.Length > 0 && !d.Contains("g55_tanimsiz") && !d.Contains("@"), d);
            Check("tanımsız e-posta satırı \"Tanımsız hesapla giriş denemesi.\"", d == "Tanımsız hesapla giriş denemesi.", d);
            string oldStyle = "Tanımsız e-posta ile giriş denemesi: " + ghost;
            Check("bilerek-boz: eski biçim (e-postalı metin) tarama ölçütünden geçmez", oldStyle.Contains("@") && oldStyle != d);
            // sandbox kullanıcılarının audit satırlarında e-posta ('@') ya da parola izi yok
            var all = DbConnectionFactory.ExecuteQuery(
                "SELECT a.Description FROM AuditLogs a JOIN Users u ON u.UserId=a.UserId WHERE u.Email LIKE @p AND a.EventType IN (N'LOGIN_FAILED',N'LOGIN_SUCCESS',N'LOGIN_LOCKED',N'PASSWORD_HASH_UPGRADED',N'UNAUTHORIZED_ATTEMPT',N'RESET_REQUESTED',N'RESET_RATE_LIMITED')",
                new[] { P("@p", "g55[_]%@sandbox.local") });
            bool clean = all.Rows.Cast<DataRow>().All(r => !r[0].ToString().Contains("@") && r[0].ToString().IndexOf("parola:", StringComparison.OrdinalIgnoreCase) < 0);
            Check($"giriş/kilit/yükseltme/sıfırlama audit metinlerinde e-posta ya da parola yok ({all.Rows.Count} satır tarandı)", all.Rows.Count > 0 && clean);
        }
    }
}
