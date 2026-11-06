using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using MyProject.Entities;

namespace MyProject.DAL
{
    public class PasswordHistoryRepository
    {
        public void AddHistory(int userId, string hash, string salt, int iterations, SqlTransaction trans = null, string algorithm = "PBKDF2-HMAC-SHA256")
        {
            string query = @"
                INSERT INTO PasswordHistories (UserId, PasswordHash, PasswordSalt, PasswordIterations, PasswordAlgorithm, CreatedAt)
                VALUES (@UserId, @Hash, @Salt, @Iterations, @Algorithm, SYSDATETIME());";

            var parameters = new[] {
                new SqlParameter("@UserId", SqlDbType.Int) { Value = userId },
                new SqlParameter("@Hash", SqlDbType.NVarChar, 500) { Value = hash },
                new SqlParameter("@Salt", SqlDbType.NVarChar, 500) { Value = salt },
                new SqlParameter("@Iterations", SqlDbType.Int) { Value = iterations },
                new SqlParameter("@Algorithm", SqlDbType.NVarChar, 40) { Value = (object)algorithm ?? DBNull.Value }
            };

            DbConnectionFactory.ExecuteNonQuery(query, parameters, trans);
        }

        public List<PasswordHistory> GetTop3HistoriesByUserId(int userId)
        {
            var list = new List<PasswordHistory>();
            string query = @"
                SELECT TOP 3 PasswordHistoryId, UserId, PasswordHash, PasswordSalt, PasswordIterations, PasswordAlgorithm, CreatedAt
                FROM PasswordHistories
                WHERE UserId = @UserId
                ORDER BY CreatedAt DESC";

            var dt = DbConnectionFactory.ExecuteQuery(query, new[] {
                new SqlParameter("@UserId", SqlDbType.Int) { Value = userId }
            });

            foreach (DataRow row in dt.Rows)
            {
                list.Add(new PasswordHistory
                {
                    PasswordHistoryId = Convert.ToInt64(row["PasswordHistoryId"]),
                    UserId = Convert.ToInt32(row["UserId"]),
                    PasswordHash = row["PasswordHash"].ToString(),
                    PasswordSalt = row["PasswordSalt"] == DBNull.Value ? null : row["PasswordSalt"].ToString(),
                    PasswordIterations = row["PasswordIterations"] == DBNull.Value ? (int?)null : Convert.ToInt32(row["PasswordIterations"]),
                    PasswordAlgorithm = row["PasswordAlgorithm"] == DBNull.Value ? null : row["PasswordAlgorithm"].ToString(),
                    CreatedAt = Convert.ToDateTime(row["CreatedAt"])
                });
            }

            return list;
        }
    }
}
