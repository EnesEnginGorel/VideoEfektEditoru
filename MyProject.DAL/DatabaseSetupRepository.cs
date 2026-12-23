using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace MyProject.DAL
{
    /// <summary>
    /// G108: veritabanının var olup olmadığına bakar ve gömülü Database\*.sql script'lerini çalıştırır (sqlcmd gerekmez).
    /// Hedef sunucu ve veritabanı YALNIZ verilen bağlantı dizesinden gelir; script'lerdeki "USE ..." satırları kullanılmaz.
    /// Bağlantı havuzu kapalıdır: havuz, başarısız bir açılışın hatasını saniyelerce saklar ve "Yeniden dene"yi yanıltırdı.
    /// </summary>
    public sealed class DatabaseSetupRepository
    {
        /// <summary>Script'lerin zorunlu sırası.</summary>
        public static readonly string[] ScriptNames =
            { "CreateDatabase", "CreateEffectTables", "CreateProjectTables", "UpdateSecurity_G55", "UpdateCombos_G89" };

        /// <summary>Uygulamanın beklediği tablolar ("Tablo") ve sonradan eklenen sütunlar ("Tablo.Sütun").</summary>
        private static readonly string[] Required =
        {
            "Roles", "Users", "PasswordHistories", "PasswordResetTokens", "AuditLogs",
            "EffectDefinitions", "EffectPresets", "Packs", "PackItems", "Projects",
            "Users.PasswordAlgorithm", "Users.FailedLoginCount", "Users.LockoutEndAt", "PasswordHistories.PasswordAlgorithm", "Packs.ContentJson"
        };

        private const string DefaultDatabase = "SecureUserManagementDB";
        private const int CommandTimeoutSeconds = 120;   // yavaş diskte CREATE DATABASE uzun sürebilir

        private readonly string _connectionString;

        public DatabaseSetupRepository(string connectionString)
        {
            var b = new SqlConnectionStringBuilder(connectionString);
            if (string.IsNullOrWhiteSpace(b.InitialCatalog)) b.InitialCatalog = DefaultDatabase;
            b.Pooling = false;
            _connectionString = b.ConnectionString;
            Server = b.DataSource;
            DatabaseName = b.InitialCatalog;
        }

        public string Server { get; private set; }
        public string DatabaseName { get; private set; }

        /// <summary>Aynı bağlantının başka sunucuya bakan hali.</summary>
        public static string WithServer(string connectionString, string server)
        {
            return new SqlConnectionStringBuilder(connectionString) { DataSource = server }.ConnectionString;
        }

        /// <summary>null = veritabanı yok, false = var ama bu Windows hesabı açamıyor (ya da veritabanı çevrimdışı), true = açılabilir.</summary>
        public bool? CanOpenDatabase(int timeoutSeconds)
        {
            using (var conn = Open("master", timeoutSeconds))
            using (var cmd = new SqlCommand("SELECT CASE WHEN DB_ID(@db) IS NULL THEN -1 ELSE ISNULL(HAS_DBACCESS(@db), 0) END;", conn))
            {
                cmd.Parameters.Add(new SqlParameter("@db", DatabaseName));
                int value = Convert.ToInt32(cmd.ExecuteScalar());
                return value < 0 ? (bool?)null : value == 1;
            }
        }

        /// <summary>Eksik tablo ve sütunlar; boş liste = veritabanı hazır.</summary>
        public List<string> MissingObjects(int timeoutSeconds)
        {
            var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var conn = Open(DatabaseName, timeoutSeconds))
            using (var cmd = new SqlCommand("SELECT t.name, c.name FROM sys.tables t JOIN sys.columns c ON c.object_id = t.object_id;", conn))
            using (var reader = cmd.ExecuteReader())
                while (reader.Read())
                {
                    found.Add(reader.GetString(0));
                    found.Add(reader.GetString(0) + "." + reader.GetString(1));
                }
            return Required.Where(r => !found.Contains(r)).ToList();
        }

        /// <summary>Boş veritabanını oluşturur (varsa dokunmaz). Ad QUOTENAME ile sunucuda tırnaklanır; metne eklenmez.</summary>
        public void CreateDatabase()
        {
            using (var conn = Open("master", 30))
            using (var cmd = new SqlCommand(
                "IF DB_ID(@db) IS NULL BEGIN DECLARE @sql NVARCHAR(400) = N'CREATE DATABASE ' + QUOTENAME(@db); EXEC(@sql); END", conn))
            {
                cmd.CommandTimeout = CommandTimeoutSeconds;
                cmd.Parameters.Add(new SqlParameter("@db", DatabaseName));
                cmd.ExecuteNonQuery();
            }
        }

        /// <summary>Tablo script'lerini sırayla, TEK transaction'da çalıştırır: yarıda hata olursa veritabanı eski halinde kalır.</summary>
        public void RunScripts()
        {
            using (var conn = Open(DatabaseName, 30))
            using (var trans = conn.BeginTransaction())
            {
                foreach (string name in ScriptNames)
                    foreach (string batch in SplitBatches(ReadScript(name)))
                        using (var cmd = new SqlCommand(batch, conn, trans))
                        {
                            cmd.CommandTimeout = CommandTimeoutSeconds;
                            cmd.ExecuteNonQuery();
                        }
                trans.Commit();
            }
        }

        /// <summary>
        /// Script'i GO satırlarından böler. USE satırları ve CREATE DATABASE parçası atılır (hedefi bağlantı belirler);
        /// geriye başka bir veritabanı adı kalırsa çalıştırmak yerine durur.
        /// </summary>
        public static List<string> SplitBatches(string script)
        {
            const RegexOptions options = RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
            string text = script.Replace("\r\n", "\n");
            text = Regex.Replace(text, @"^[ \t]*USE[ \t]+\[?\w+\]?[ \t]*;?[ \t]*$", "", options);
            var batches = Regex.Split(text, @"^[ \t]*GO[ \t]*$", options)
                .Where(b => !Regex.IsMatch(b, @"^[ \t]*CREATE[ \t]+DATABASE\b", options))
                .Where(b => b.Trim().Length > 0)
                .ToList();
            if (batches.Any(b => b.IndexOf(DefaultDatabase, StringComparison.OrdinalIgnoreCase) >= 0))
                throw new InvalidOperationException("Script veritabanı adını kendi içinde kullanıyor; ad yalnız USE satırında ya da CREATE DATABASE parçasında geçebilir.");
            return batches;
        }

        private static string ReadScript(string name)
        {
            string resource = "MyProject.DAL.Database." + name + ".sql";
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
            {
                if (stream == null) throw new InvalidOperationException("Gömülü script bulunamadı: " + resource);
                using (var reader = new StreamReader(stream, Encoding.UTF8)) return reader.ReadToEnd();
            }
        }

        private SqlConnection Open(string database, int timeoutSeconds)
        {
            var b = new SqlConnectionStringBuilder(_connectionString) { InitialCatalog = database, ConnectTimeout = timeoutSeconds };
            var conn = new SqlConnection(b.ConnectionString);
            try { conn.Open(); return conn; }
            catch { conn.Dispose(); throw; }
        }
    }
}
