using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;
using MyProject.DAL;
using MyProject.Entities;

namespace MyProject.BLL
{
    /// <summary>Açılışta veritabanının durumu.</summary>
    public enum DatabaseState { Ready, DatabaseMissing, TablesMissing, AccessDenied, ServerUnreachable }

    public sealed class DatabaseStatus
    {
        public DatabaseState State { get; internal set; }
        public string Server { get; internal set; }
        public string DatabaseName { get; internal set; }
        /// <summary>TablesMissing iken eksik tablo ve sütunlar ("Packs", "Users.LockoutEndAt").</summary>
        public IReadOnlyList<string> Missing { get; internal set; } = new string[0];
        /// <summary>Sunucunun kendi hata metni (yalnız ayrıntı olarak gösterilir).</summary>
        public string Detail { get; internal set; }
        /// <summary>Sunucu daha önce kullanılmıştı: yanıt vermiyorsa sessizce başkasına geçilmez.</summary>
        public bool WasRemembered { get; internal set; }
        /// <summary>Denenen sunucular, sırasıyla.</summary>
        public IReadOnlyList<string> Tried { get; internal set; } = new string[0];
    }

    /// <summary>Bu bilgisayarda çalıştığı bilinen sunucu. Configured = o sıradaki App.config sunucusu; config değişirse kayıt geçersiz olur.</summary>
    public sealed class RememberedServer
    {
        public string Configured { get; set; }
        public string Server { get; set; }
    }

    /// <summary>
    /// G108: çalışan SQL sunucusunu bulur, veritabanı eksikse kurar. Giriş yapılmadan önce çalışır, bu yüzden oturum denetimi yoktur;
    /// yetkiyi SQL Server'ın kendisi (Windows hesabı) denetler. Var olan tabloya ve veriye dokunmaz.
    /// </summary>
    public class DatabaseSetupService
    {
        /// <summary>App.config'deki sunucu açılmazsa sırayla denenenler (Express kendini SQLEXPRESS adıyla kurar).</summary>
        public static readonly string[] FallbackServers = { "localhost", @".\SQLEXPRESS", @"(localdb)\MSSQLLocalDB" };

        private const int FirstTimeoutSeconds = 5;
        private const int FallbackTimeoutSeconds = 3;
        private const int RememberedTimeoutSeconds = 15;   // Windows yeni açıldıysa hizmet geç başlayabilir
        private const int LocalDbTimeoutSeconds = 30;      // LocalDB ilk bağlantıda başlatılır; kurulu değilse zaten hemen hata verir

        private readonly string _configured;
        private readonly string[] _fallbacks;

        public DatabaseSetupService() : this(DbConnectionFactory.ConfiguredConnectionString, FallbackServers) { }

        /// <summary>Test kurucusu: bağlantı ve yedek sunucular dışarıdan verilir.</summary>
        public DatabaseSetupService(string connectionString, string[] fallbackServers)
        {
            _configured = connectionString;
            _fallbacks = fallbackServers;
        }

        public string ConfiguredServer { get { return new DatabaseSetupRepository(_configured).Server; } }

        /// <summary>
        /// Sunucuyu bulur. Hazırsa uygulamanın bütün bağlantıları o sunucuya yönelir.
        /// Hatırlanan ya da config'deki sunucu yanıt veriyorsa hep o kullanılır; başkaları yalnız o yokken aranır.
        /// </summary>
        public DatabaseStatus Find(RememberedServer remembered = null)
        {
            string configured = ConfiguredServer;
            bool known = remembered != null && !string.IsNullOrWhiteSpace(remembered.Server) && Same(remembered.Configured, configured);

            DatabaseStatus first = Probe(known ? remembered.Server : configured, known ? RememberedTimeoutSeconds : FirstTimeoutSeconds);
            first.WasRemembered = known;
            var tried = new List<string> { first.Server };
            first.Tried = tried;

            // Bilinen sunucu kapalıyken başka sunucuda boş veritabanı açmak, kullanıcıya "her şey silinmiş" gibi görünürdü: durumu bildir, seçimi ona bırak
            bool searchOthers = !known && (first.State == DatabaseState.ServerUnreachable || first.State == DatabaseState.AccessDenied);
            DatabaseStatus best = first;
            if (searchOthers)
                foreach (string server in _fallbacks.Where(s => !Same(s, configured)))
                {
                    DatabaseStatus s = Probe(server, FallbackTimeoutSeconds);
                    tried.Add(server);
                    if (Rank(s.State) < Rank(best.State)) best = s;
                    if (best.State == DatabaseState.Ready) break;
                }
            best.Tried = tried;
            if (best.State == DatabaseState.Ready) Activate(best.Server);
            return best;
        }

        /// <summary>Find'ın bulduğu sunucuda eksikleri tamamlar. Data = kurulumdan sonraki durum (Ready).</summary>
        public DataResult<DatabaseStatus> Install(DatabaseStatus status)
        {
            if (status == null || (status.State != DatabaseState.DatabaseMissing && status.State != DatabaseState.TablesMissing))
                return DataResult<DatabaseStatus>.Fail("Kurulacak bir eksik yok.");
            try
            {
                var repo = new DatabaseSetupRepository(DatabaseSetupRepository.WithServer(_configured, status.Server));
                if (status.State == DatabaseState.DatabaseMissing) repo.CreateDatabase();
                repo.RunScripts();

                DatabaseStatus after = Probe(status.Server, RememberedTimeoutSeconds);
                if (after.State != DatabaseState.Ready)
                    return DataResult<DatabaseStatus>.Fail("Kurulum bitti ama veritabanı hâlâ eksik: " + (after.Missing.Count > 0 ? string.Join(", ", after.Missing) : after.Detail));
                Activate(after.Server);
                new AuditService().Log(null, "DATABASE_INSTALLED", "Veritabanı tabloları kuruldu.");
                return DataResult<DatabaseStatus>.Ok(after, "Veritabanı kuruldu.");
            }
            catch (SqlException ex) when (ex.Number == 262 || ex.Number == 229 || ex.Number == 1088)
            {
                return DataResult<DatabaseStatus>.Fail("Bu Windows hesabının veritabanı oluşturma yetkisi yok. SQL Server'ı kuran hesapla açın ya da yöneticinizden 'dbcreator' yetkisi isteyin.");
            }
            catch (Exception ex)
            {
                return DataResult<DatabaseStatus>.Fail("Veritabanı kurulamadı: " + ex.Message);
            }
        }

        private DatabaseStatus Probe(string server, int timeoutSeconds)
        {
            if (server.StartsWith("(localdb)", StringComparison.OrdinalIgnoreCase)) timeoutSeconds = LocalDbTimeoutSeconds;
            var repo = new DatabaseSetupRepository(DatabaseSetupRepository.WithServer(_configured, server));
            var status = new DatabaseStatus { Server = server, DatabaseName = repo.DatabaseName };
            try
            {
                bool? open = repo.CanOpenDatabase(timeoutSeconds);
                if (open == null) status.State = DatabaseState.DatabaseMissing;
                else if (open == false) status.State = DatabaseState.AccessDenied;
                else
                {
                    status.Missing = repo.MissingObjects(timeoutSeconds);
                    status.State = status.Missing.Count == 0 ? DatabaseState.Ready : DatabaseState.TablesMissing;
                }
            }
            catch (SqlException ex)
            {
                // 18456/18452: oturum açılamadı, 4060/916: veritabanı bu hesaba kapalı → sunucu VAR, yetki yok
                bool denied = ex.Number == 18456 || ex.Number == 18452 || ex.Number == 4060 || ex.Number == 916;
                status.State = denied ? DatabaseState.AccessDenied : DatabaseState.ServerUnreachable;
                status.Detail = ex.Message;
            }
            catch (InvalidOperationException ex)
            {
                status.State = DatabaseState.ServerUnreachable;
                status.Detail = ex.Message;
            }
            return status;
        }

        private void Activate(string server)
        {
            DbConnectionFactory.UseConnection(DatabaseSetupRepository.WithServer(_configured, server));
        }

        private static int Rank(DatabaseState s)
        {
            switch (s)
            {
                case DatabaseState.Ready: return 0;
                case DatabaseState.TablesMissing: return 1;
                case DatabaseState.DatabaseMissing: return 2;
                case DatabaseState.AccessDenied: return 3;
                default: return 4;
            }
        }

        private static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
    }
}
