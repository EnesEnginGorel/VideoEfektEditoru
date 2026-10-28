using System;
using System.Data;
using System.Data.SqlClient;
using MyProject.Entities;

namespace MyProject.DAL
{
    public class PasswordResetTokenRepository
    {
        public void CreateToken(int userId, string tokenHash, DateTime expiresAt, SqlTransaction trans = null)
        {
            // Varsa eski açık tokenları iptal et
            InvalidateOtherTokens(userId, trans);

            string query = @"
                INSERT INTO PasswordResetTokens (UserId, TokenHash, ExpiresAt, UsedAt, CreatedAt)
                VALUES (@UserId, @TokenHash, @ExpiresAt, NULL, SYSDATETIME());";

            var parameters = new[] {
                new SqlParameter("@UserId", SqlDbType.Int) { Value = userId },
                new SqlParameter("@TokenHash", SqlDbType.Char, 64) { Value = tokenHash },
                new SqlParameter("@ExpiresAt", SqlDbType.DateTime2) { Value = expiresAt }
            };

            DbConnectionFactory.ExecuteNonQuery(query, parameters, trans);
        }

        public PasswordResetToken GetValidTokenByHash(string tokenHash)
        {
            if (string.IsNullOrWhiteSpace(tokenHash)) return null;

            string query = @"
                SELECT TOP 1 TokenId, UserId, TokenHash, ExpiresAt, UsedAt, CreatedAt
                FROM PasswordResetTokens
                WHERE TokenHash = @TokenHash AND UsedAt IS NULL AND ExpiresAt >= SYSDATETIME()
                ORDER BY CreatedAt DESC";

            var dt = DbConnectionFactory.ExecuteQuery(query, new[] {
                new SqlParameter("@TokenHash", SqlDbType.Char, 64) { Value = tokenHash.Trim() }
            });

            if (dt.Rows.Count == 0) return null;

            var row = dt.Rows[0];
            return new PasswordResetToken
            {
                TokenId = Convert.ToInt64(row["TokenId"]),
                UserId = Convert.ToInt32(row["UserId"]),
                TokenHash = row["TokenHash"].ToString().Trim(),
                ExpiresAt = Convert.ToDateTime(row["ExpiresAt"]),
                UsedAt = row["UsedAt"] == DBNull.Value ? (DateTime?)null : Convert.ToDateTime(row["UsedAt"]),
                CreatedAt = Convert.ToDateTime(row["CreatedAt"])
            };
        }

        /// <summary>
        /// Token'ı kullanılmış işaretler; yalnız henüz kullanılmamışsa (UsedAt IS NULL). Etkilenen satır sayısını döndürür:
        /// 0 = başka bir istek bu token'ı az önce kullandı. Aynı anda gelen iki istekten SQL Server satır kilidiyle yalnız biri 1 alır.
        /// </summary>
        public int MarkTokenUsed(long tokenId, SqlTransaction trans = null)
        {
            string query = "UPDATE PasswordResetTokens SET UsedAt = SYSDATETIME() WHERE TokenId = @TokenId AND UsedAt IS NULL";
            return DbConnectionFactory.ExecuteNonQuery(query, new[] {
                new SqlParameter("@TokenId", SqlDbType.BigInt) { Value = tokenId }
            }, trans);
        }

        public void InvalidateOtherTokens(int userId, SqlTransaction trans = null)
        {
            string query = "UPDATE PasswordResetTokens SET UsedAt = SYSDATETIME() WHERE UserId = @UserId AND UsedAt IS NULL";
            DbConnectionFactory.ExecuteNonQuery(query, new[] {
                new SqlParameter("@UserId", SqlDbType.Int) { Value = userId }
            }, trans);
        }
    }
}
