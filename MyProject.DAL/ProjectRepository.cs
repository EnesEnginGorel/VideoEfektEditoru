using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using MyProject.Entities;

namespace MyProject.DAL
{
    /// <summary>Projects tablosu. Yalnız parametreli SQL; her yazma/silme WHERE UserId = @UserId ile korunur.</summary>
    public class ProjectRepository
    {
        private const string SelectColumns = @"
            SELECT ProjectId, UserId, Name, FilePath, ThumbnailPath, DurationMs, CanvasWidth, CanvasHeight,
                   CreatedAt, UpdatedAt, LastOpenedAt
            FROM Projects ";

        /// <summary>Kullanıcının projeleri: en son açılan/kaydedilen/oluşturulan üstte.</summary>
        public List<UserProject> GetByUser(int userId)
        {
            var dt = DbConnectionFactory.ExecuteQuery(
                SelectColumns + "WHERE UserId = @UserId ORDER BY COALESCE(LastOpenedAt, UpdatedAt, CreatedAt) DESC, ProjectId DESC;",
                new[] { new SqlParameter("@UserId", SqlDbType.Int) { Value = userId } });
            var list = new List<UserProject>();
            foreach (DataRow row in dt.Rows) list.Add(Map(row));
            return list;
        }

        public UserProject GetById(int id)
        {
            var dt = DbConnectionFactory.ExecuteQuery(SelectColumns + "WHERE ProjectId = @Id;", new[] {
                new SqlParameter("@Id", SqlDbType.Int) { Value = id }
            });
            return dt.Rows.Count == 0 ? null : Map(dt.Rows[0]);
        }

        /// <summary>Kullanıcının bu dosya yolundaki projesi (yoksa null). Yol karşılaştırması harmanlamayla (büyük/küçük harf duyarsız).</summary>
        public UserProject GetByPath(int userId, string filePath)
        {
            var dt = DbConnectionFactory.ExecuteQuery(SelectColumns + "WHERE UserId = @UserId AND FilePath = @FilePath;", new[] {
                new SqlParameter("@UserId", SqlDbType.Int) { Value = userId },
                new SqlParameter("@FilePath", SqlDbType.NVarChar, 400) { Value = filePath }
            });
            return dt.Rows.Count == 0 ? null : Map(dt.Rows[0]);
        }

        public bool NameExists(int userId, string name, int? excludeId)
        {
            object r = DbConnectionFactory.ExecuteScalar(
                "SELECT COUNT(*) FROM Projects WHERE UserId = @UserId AND Name = @Name AND ProjectId <> @ExcludeId;",
                new[] {
                    new SqlParameter("@UserId", SqlDbType.Int) { Value = userId },
                    new SqlParameter("@Name", SqlDbType.NVarChar, 100) { Value = name },
                    new SqlParameter("@ExcludeId", SqlDbType.Int) { Value = excludeId ?? 0 }
                });
            return Convert.ToInt32(r) > 0;
        }

        public int Insert(UserProject p, SqlTransaction trans = null)
        {
            string query = @"
                INSERT INTO Projects (UserId, Name, FilePath, ThumbnailPath, DurationMs, CanvasWidth, CanvasHeight, CreatedAt, LastOpenedAt)
                VALUES (@UserId, @Name, @FilePath, @ThumbnailPath, @DurationMs, @CanvasWidth, @CanvasHeight, SYSDATETIME(), SYSDATETIME());
                SELECT CAST(SCOPE_IDENTITY() AS INT);";
            return Convert.ToInt32(DbConnectionFactory.ExecuteScalar(query, new[] {
                new SqlParameter("@UserId", SqlDbType.Int) { Value = p.UserId },
                new SqlParameter("@Name", SqlDbType.NVarChar, 100) { Value = p.Name },
                new SqlParameter("@FilePath", SqlDbType.NVarChar, 400) { Value = p.FilePath },
                new SqlParameter("@ThumbnailPath", SqlDbType.NVarChar, 400) { Value = (object)p.ThumbnailPath ?? DBNull.Value },
                new SqlParameter("@DurationMs", SqlDbType.Int) { Value = (object)p.DurationMs ?? DBNull.Value },
                new SqlParameter("@CanvasWidth", SqlDbType.Int) { Value = (object)p.CanvasWidth ?? DBNull.Value },
                new SqlParameter("@CanvasHeight", SqlDbType.Int) { Value = (object)p.CanvasHeight ?? DBNull.Value }
            }, trans));
        }

        /// <summary>Etkilenen satır sayısı; sahip eşleşmezse 0.</summary>
        public int Rename(int id, int userId, string name, SqlTransaction trans = null)
        {
            return DbConnectionFactory.ExecuteNonQuery(
                "UPDATE Projects SET Name = @Name WHERE ProjectId = @Id AND UserId = @UserId;",
                new[] {
                    new SqlParameter("@Name", SqlDbType.NVarChar, 100) { Value = name },
                    new SqlParameter("@Id", SqlDbType.Int) { Value = id },
                    new SqlParameter("@UserId", SqlDbType.Int) { Value = userId }
                }, trans);
        }

        /// <summary>Dosya yolunu (taşınan/yeniden adlandırılan dosya) günceller.</summary>
        public int SetPath(int id, int userId, string filePath, SqlTransaction trans = null)
        {
            return DbConnectionFactory.ExecuteNonQuery(
                "UPDATE Projects SET FilePath = @FilePath WHERE ProjectId = @Id AND UserId = @UserId;",
                new[] {
                    new SqlParameter("@FilePath", SqlDbType.NVarChar, 400) { Value = filePath },
                    new SqlParameter("@Id", SqlDbType.Int) { Value = id },
                    new SqlParameter("@UserId", SqlDbType.Int) { Value = userId }
                }, trans);
        }

        public int Touch(int id, int userId)
        {
            return DbConnectionFactory.ExecuteNonQuery(
                "UPDATE Projects SET LastOpenedAt = SYSDATETIME() WHERE ProjectId = @Id AND UserId = @UserId;",
                new[] {
                    new SqlParameter("@Id", SqlDbType.Int) { Value = id },
                    new SqlParameter("@UserId", SqlDbType.Int) { Value = userId }
                });
        }

        /// <summary>Kayıt bilgisi: süre, tuval, küçük resim (null = küçük resmi değiştirme) ve UpdatedAt.</summary>
        public int UpdateInfo(int id, int userId, int? durationMs, int? canvasWidth, int? canvasHeight, string thumbnailPath)
        {
            return DbConnectionFactory.ExecuteNonQuery(@"
                UPDATE Projects
                SET DurationMs = @DurationMs, CanvasWidth = @CanvasWidth, CanvasHeight = @CanvasHeight,
                    ThumbnailPath = COALESCE(@ThumbnailPath, ThumbnailPath), UpdatedAt = SYSDATETIME()
                WHERE ProjectId = @Id AND UserId = @UserId;",
                new[] {
                    new SqlParameter("@DurationMs", SqlDbType.Int) { Value = (object)durationMs ?? DBNull.Value },
                    new SqlParameter("@CanvasWidth", SqlDbType.Int) { Value = (object)canvasWidth ?? DBNull.Value },
                    new SqlParameter("@CanvasHeight", SqlDbType.Int) { Value = (object)canvasHeight ?? DBNull.Value },
                    new SqlParameter("@ThumbnailPath", SqlDbType.NVarChar, 400) { Value = (object)thumbnailPath ?? DBNull.Value },
                    new SqlParameter("@Id", SqlDbType.Int) { Value = id },
                    new SqlParameter("@UserId", SqlDbType.Int) { Value = userId }
                });
        }

        public int Delete(int id, int userId, SqlTransaction trans = null)
        {
            return DbConnectionFactory.ExecuteNonQuery(
                "DELETE FROM Projects WHERE ProjectId = @Id AND UserId = @UserId;",
                new[] {
                    new SqlParameter("@Id", SqlDbType.Int) { Value = id },
                    new SqlParameter("@UserId", SqlDbType.Int) { Value = userId }
                }, trans);
        }

        private static int? NullableInt(object v)
        {
            return v == DBNull.Value ? (int?)null : Convert.ToInt32(v);
        }

        private static UserProject Map(DataRow row)
        {
            return new UserProject
            {
                ProjectId = Convert.ToInt32(row["ProjectId"]),
                UserId = Convert.ToInt32(row["UserId"]),
                Name = row["Name"].ToString(),
                FilePath = row["FilePath"].ToString(),
                ThumbnailPath = row["ThumbnailPath"] == DBNull.Value ? null : row["ThumbnailPath"].ToString(),
                DurationMs = NullableInt(row["DurationMs"]),
                CanvasWidth = NullableInt(row["CanvasWidth"]),
                CanvasHeight = NullableInt(row["CanvasHeight"]),
                CreatedAt = Convert.ToDateTime(row["CreatedAt"]),
                UpdatedAt = row["UpdatedAt"] == DBNull.Value ? (DateTime?)null : Convert.ToDateTime(row["UpdatedAt"]),
                LastOpenedAt = row["LastOpenedAt"] == DBNull.Value ? (DateTime?)null : Convert.ToDateTime(row["LastOpenedAt"])
            };
        }
    }
}
