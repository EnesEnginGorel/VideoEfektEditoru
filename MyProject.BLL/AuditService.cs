using System;
using System.Data.SqlClient;
using MyProject.DAL;

namespace MyProject.BLL
{
    /// <summary>
    /// Kılavuz Madde 16'ya göre:
    /// Giriş, kullanıcı oluşturma, parola değişimi, reset talebi ve rol değişikliği için
    /// açık parola veya token içermeyen audit log tutar.
    /// </summary>
    public class AuditService
    {
        private readonly AuditLogRepository _repo;

        public AuditService()
        {
            _repo = new AuditLogRepository();
        }

        public AuditService(AuditLogRepository repo)
        {
            _repo = repo;
        }

        public void Log(int? userId, string eventType, string description, SqlTransaction trans = null)
        {
            try
            {
                _repo.InsertAuditLog(userId, eventType, description, trans);
            }
            catch
            {
                // Loglama hatası ana akışı engellemesin
            }
        }

        public System.Collections.Generic.List<Entities.AuditLog> GetAuditLogs(int top = 200, string eventType = null)
        {
            new AuthorizationService().EnsureAdmin();
            return _repo.GetAuditLogs(top, eventType);
        }
    }
}
