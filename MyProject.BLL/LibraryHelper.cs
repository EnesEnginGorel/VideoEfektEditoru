using System;
using System.Data.SqlClient;
using MyProject.DAL;
using MyProject.Helpers;

namespace MyProject.BLL
{
    /// <summary>Efekt kütüphanesi servislerinin ortak küçük yardımcıları.</summary>
    internal static class LibraryHelper
    {
        /// <summary>Başkasının ya da olmayan kayıt için tek mesaj: kaydın var olup olmadığı sızmaz.</summary>
        public const string NotFound = "Kayıt bulunamadı ya da erişim izniniz yok.";

        /// <summary>Oturum yoksa UnauthorizedAccessException; varsa oturumdaki UserId.</summary>
        public static int RequireUserId()
        {
            new AuthorizationService().EnsureAuthenticated();
            return CurrentSession.UserId.Value;
        }

        /// <summary>Audit açıklaması en çok 500 karakter.</summary>
        public static string Cut(string text, int max = 500)
        {
            if (text == null) return null;
            return text.Length <= max ? text : text.Substring(0, max - 3) + "...";
        }

        /// <summary>İş başarısız olursa geri alır (hiçbir şey yazılmaz) ve istisnayı yeniden fırlatır.</summary>
        public static void InTransaction(Action<SqlTransaction> work)
        {
            using (var conn = DbConnectionFactory.CreateConnection())
            {
                conn.Open();
                using (var trans = conn.BeginTransaction())
                {
                    try
                    {
                        work(trans);
                        trans.Commit();
                    }
                    catch
                    {
                        try { trans.Rollback(); } catch { }
                        throw;
                    }
                }
            }
        }

        public static string Bullets(System.Collections.Generic.IEnumerable<string> lines)
        {
            return "• " + string.Join("\n• ", lines);
        }
    }
}
