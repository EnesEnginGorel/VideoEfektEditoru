using System;
using System.Data.SqlClient;
using System.Linq;
using MyProject.BLL;
using MyProject.DAL;

namespace SecuritySandbox
{
    /// <summary>
    /// G108: sunucu bulma ve veritabanı kurulumu. Yalnız kendi açtığı "G108_Deneme_…" veritabanlarında çalışır ve sonunda onları siler;
    /// asıl veritabanına bağlanmaz.
    /// </summary>
    internal static partial class Program
    {
        private const string TrialPrefix = "G108_Deneme_";

        private static string TrialConnection()
        {
            return new SqlConnectionStringBuilder(DbConnectionFactory.ConfiguredConnectionString)
            { InitialCatalog = TrialPrefix + Guid.NewGuid().ToString("N").Substring(0, 10) }.ConnectionString;
        }

        private static void RunOn(string connectionString, string database, string sql)
        {
            var b = new SqlConnectionStringBuilder(connectionString) { Pooling = false };
            if (database != null) b.InitialCatalog = database;
            using (var conn = new SqlConnection(b.ConnectionString))
            using (var cmd = new SqlCommand(sql, conn)) { conn.Open(); cmd.ExecuteNonQuery(); }
        }

        private static int Count(string connectionString, string sql)
        {
            var b = new SqlConnectionStringBuilder(connectionString) { Pooling = false };
            using (var conn = new SqlConnection(b.ConnectionString))
            using (var cmd = new SqlCommand(sql, conn)) { conn.Open(); return Convert.ToInt32(cmd.ExecuteScalar()); }
        }

        /// <summary>Yalnız deneme veritabanını siler; başka ad gelirse durur.</summary>
        private static void DropTrial(string connectionString)
        {
            string name = new SqlConnectionStringBuilder(connectionString).InitialCatalog;
            if (!name.StartsWith(TrialPrefix, StringComparison.Ordinal) || !name.All(c => char.IsLetterOrDigit(c) || c == '_'))
                throw new InvalidOperationException("Deneme veritabanı değil, silinmedi: " + name);
            SqlConnection.ClearAllPools();
            using (var conn = new SqlConnection(new SqlConnectionStringBuilder(connectionString) { InitialCatalog = "master", Pooling = false }.ConnectionString))
            using (var cmd = new SqlCommand(
                "IF DB_ID(@db) IS NOT NULL BEGIN DECLARE @s NVARCHAR(600) = N'ALTER DATABASE ' + QUOTENAME(@db) + N' SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE ' + QUOTENAME(@db); EXEC(@s); END", conn))
            {
                cmd.Parameters.Add(P("@db", name));
                conn.Open();
                cmd.ExecuteNonQuery();
            }
        }

        private static void Test14_DatabaseSetup()
        {
            string previous = DbConnectionFactory.ConnectionString;
            string cs = TrialConnection(), broken = TrialConnection();
            var none = new string[0];
            try
            {
                var batches = DatabaseSetupRepository.SplitBatches("USE master;\r\nGO\r\nCREATE DATABASE SecureUserManagementDB;\r\nGO\r\nUSE SecureUserManagementDB;\r\nGO\r\nSELECT 1;\r\ngo\r\nSELECT 'GO';\r\n");
                Check("G108 GO'dan bölme: USE ve CREATE DATABASE atılır, metin içindeki GO bölmez", batches.Count == 2 && batches[1].Trim() == "SELECT 'GO';", string.Join("|", batches));
                bool stopped = false;
                try { DatabaseSetupRepository.SplitBatches("DELETE FROM SecureUserManagementDB.dbo.Users;"); } catch (InvalidOperationException) { stopped = true; }
                Check("bilerek-boz: G108 asıl veritabanının adını taşıyan parça çalıştırılmaz", stopped);

                var svc = new DatabaseSetupService(cs, none);
                DatabaseStatus st = svc.Find();
                Check("G108 veritabanı yokken: DatabaseMissing, Find hiçbir şey kurmaz",
                    st.State == DatabaseState.DatabaseMissing && svc.Find().State == DatabaseState.DatabaseMissing, st.State + " " + st.Detail);
                var r = svc.Install(st);
                Check("G108 Kur: boş sunucuda veritabanı hazır olur", r.Success && r.Data.State == DatabaseState.Ready, r.Message);
                if (!r.Success) return;
                Check("G108 roller ve kurulum audit satırı var",
                    Count(cs, "SELECT COUNT(*) FROM Roles WHERE RoleName IN (N'Admin', N'User')") == 2 && Count(cs, "SELECT COUNT(*) FROM AuditLogs WHERE EventType = N'DATABASE_INSTALLED'") == 1);
                Check("G108 uygulamanın bağlantısı bulunan sunucu ve veritabanına yöneldi",
                    new SqlConnectionStringBuilder(DbConnectionFactory.ConnectionString).InitialCatalog == new SqlConnectionStringBuilder(cs).InitialCatalog);

                // Eski sürümden kalan veritabanı: tablo ve sütun eksik, içinde veri var
                RunOn(cs, null, "INSERT INTO AuditLogs(EventType) VALUES (N'G108_SATIR'); ALTER TABLE Packs DROP COLUMN ContentJson; DROP TABLE Projects;");
                st = svc.Find();
                Check("G108 eksikler adıyla söylenir", st.State == DatabaseState.TablesMissing && st.Missing.OrderBy(m => m, StringComparer.Ordinal).SequenceEqual(new[] { "Packs.ContentJson", "Projects" }), string.Join(", ", st.Missing));
                r = svc.Install(st);
                Check("G108 yalnız eksikler eklendi, var olan satır duruyor, roller çoğalmadı", r.Success
                    && Count(cs, "SELECT COUNT(*) FROM AuditLogs WHERE EventType = N'G108_SATIR'") == 1 && Count(cs, "SELECT COUNT(*) FROM Roles") == 2, r.Message);

                // Yarıda kalan kurulum: "Packs" adını bir görünüm tutuyor → CREATE TABLE hata verir
                RunOn(broken, "master", "CREATE DATABASE [" + new SqlConnectionStringBuilder(broken).InitialCatalog + "];");
                RunOn(broken, null, "EXEC(N'CREATE VIEW Packs AS SELECT 1 AS Bir');");
                var bad = new DatabaseSetupService(broken, none);
                r = bad.Install(bad.Find());
                Check("bilerek-boz: G108 kurulum yarıda hata verirse hiçbir tablo kalmaz", !r.Success && Count(broken, "SELECT COUNT(*) FROM sys.tables") == 0, r.Message);

                // Sunucu arama: olmayan örnek adı hızlı hata verir
                string server = new SqlConnectionStringBuilder(cs).DataSource, missing = @".\G108YOK";
                string wrong = DatabaseSetupRepository.WithServer(cs, missing);
                var search = new DatabaseSetupService(wrong, new[] { @".\G108YOK2", server });
                st = search.Find();
                Check("G108 config'deki sunucu yoksa sıradaki çalışan bulunur", st.State == DatabaseState.Ready && st.Server == server && st.Tried.Count == 3
                    && new SqlConnectionStringBuilder(DbConnectionFactory.ConnectionString).DataSource == server, st.State + " " + st.Server);
                st = search.Find(new RememberedServer { Configured = missing, Server = server });
                Check("G108 hatırlanan sunucu ilk denenir", st.State == DatabaseState.Ready && st.WasRemembered && st.Tried.Count == 1);
                st = search.Find(new RememberedServer { Configured = "eski-config", Server = @".\G108YOK2" });
                Check("G108 config değiştiyse eski kayıt yok sayılır", st.State == DatabaseState.Ready && !st.WasRemembered);
                st = search.Find(new RememberedServer { Configured = missing, Server = @".\G108YOK2" });
                Check("bilerek-boz: G108 hatırlanan sunucu kapalıyken sessizce başkasına geçilmez", st.State == DatabaseState.ServerUnreachable && st.WasRemembered && st.Tried.Count == 1);
                st = new DatabaseSetupService(TrialConnection(), new[] { server }).Find();
                Check("G108 config'deki sunucu açılıyorsa veritabanı yokken de onda kalınır", st.State == DatabaseState.DatabaseMissing && st.Tried.Count == 1);
            }
            finally
            {
                DropTrial(cs);
                DropTrial(broken);
                DbConnectionFactory.UseConnection(previous);
            }
        }
    }
}
