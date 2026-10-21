using System;
using System.Data;
using System.Data.SqlClient;

namespace MyProject.DAL
{
    public class AuditLogRepository
    {
        public void InsertAuditLog(int? userId, string eventType, string description, SqlTransaction trans = null)
        {
            string query = @"
                INSERT INTO AuditLogs (UserId, EventType, Description, CreatedAt)
                VALUES (@UserId, @EventType, @Description, SYSDATETIME());";

            var parameters = new[] {
                new SqlParameter("@UserId", SqlDbType.Int) { Value = (object)userId ?? DBNull.Value },
                new SqlParameter("@EventType", SqlDbType.NVarChar, 50) { Value = eventType },
                new SqlParameter("@Description", SqlDbType.NVarChar, 500) { Value = (object)description ?? DBNull.Value }
            };

            DbConnectionFactory.ExecuteNonQuery(query, parameters, trans);
        }

        public System.Collections.Generic.List<Entities.AuditLog> GetAuditLogs(int top = 200, string eventType = null)
        {
            var list = new System.Collections.Generic.List<Entities.AuditLog>();
            string query = @"
                SELECT TOP (@Top) a.AuditLogId, a.UserId, u.Email AS UserEmail, a.EventType, a.Description, a.CreatedAt
                FROM AuditLogs a
                LEFT JOIN Users u ON a.UserId = u.UserId ";

            var paramList = new System.Collections.Generic.List<SqlParameter>
            {
                new SqlParameter("@Top", SqlDbType.Int) { Value = top }
            };

            if (!string.IsNullOrWhiteSpace(eventType) && eventType != "Tümü")
            {
                query += " WHERE a.EventType = @EventType ";
                paramList.Add(new SqlParameter("@EventType", SqlDbType.NVarChar, 50) { Value = eventType });
            }

            query += " ORDER BY a.CreatedAt DESC;";

            DataTable dt = DbConnectionFactory.ExecuteQuery(query, paramList.ToArray());
            foreach (DataRow row in dt.Rows)
            {
                list.Add(new Entities.AuditLog
                {
                    AuditLogId = Convert.ToInt64(row["AuditLogId"]),
                    UserId = row["UserId"] == DBNull.Value ? (int?)null : Convert.ToInt32(row["UserId"]),
                    UserEmail = row["UserEmail"] == DBNull.Value ? "-" : row["UserEmail"].ToString(),
                    EventType = row["EventType"].ToString(),
                    Description = row["Description"] == DBNull.Value ? "" : row["Description"].ToString(),
                    CreatedAt = Convert.ToDateTime(row["CreatedAt"])
                });
            }

            return list;
        }
    }
}
