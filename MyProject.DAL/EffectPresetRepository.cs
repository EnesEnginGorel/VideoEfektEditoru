using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using MyProject.Entities;

namespace MyProject.DAL
{
    /// <summary>EffectPresets tablosu. Yalnız parametreli SQL; her yazma/silme WHERE UserId = @UserId ile korunur.</summary>
    public class EffectPresetRepository
    {
        private const string SelectColumns = @"
            SELECT p.EffectPresetId, p.UserId, p.EffectDefinitionId, p.Name, p.ParamValuesJson, p.IsPublic,
                   p.CreatedAt, p.UpdatedAt, e.Name AS EffectName, e.Code AS EffectCode
            FROM EffectPresets p
            INNER JOIN EffectDefinitions e ON e.EffectDefinitionId = p.EffectDefinitionId ";

        /// <summary>search boşsa hepsi; doluysa ad ya da efekt adında geçenler (%, _, [ düz harf sayılır).</summary>
        public List<EffectPreset> GetByUser(int userId, string search)
        {
            string query = SelectColumns + "WHERE p.UserId = @UserId ";
            var ps = new List<SqlParameter> { new SqlParameter("@UserId", SqlDbType.Int) { Value = userId } };
            if (!string.IsNullOrWhiteSpace(search))
            {
                query += "AND (p.Name LIKE @Search OR e.Name LIKE @Search) ";
                ps.Add(new SqlParameter("@Search", SqlDbType.NVarChar, 300) { Value = SqlLike.Contains(search) });
            }
            query += "ORDER BY p.Name;";

            var list = new List<EffectPreset>();
            foreach (DataRow row in DbConnectionFactory.ExecuteQuery(query, ps.ToArray()).Rows) list.Add(Map(row));
            return list;
        }

        public EffectPreset GetById(int id)
        {
            var dt = DbConnectionFactory.ExecuteQuery(SelectColumns + "WHERE p.EffectPresetId = @Id;", new[] {
                new SqlParameter("@Id", SqlDbType.Int) { Value = id }
            });
            return dt.Rows.Count == 0 ? null : Map(dt.Rows[0]);
        }

        /// <summary>Kullanıcının bu adlı preseti (yoksa null). Ad karşılaştırması veritabanı harmanlamasıyla (büyük/küçük harf duyarsız).</summary>
        public EffectPreset GetByName(int userId, string name)
        {
            var dt = DbConnectionFactory.ExecuteQuery(SelectColumns + "WHERE p.UserId = @UserId AND p.Name = @Name;", new[] {
                new SqlParameter("@UserId", SqlDbType.Int) { Value = userId },
                new SqlParameter("@Name", SqlDbType.NVarChar, 100) { Value = name }
            });
            return dt.Rows.Count == 0 ? null : Map(dt.Rows[0]);
        }

        public bool NameExists(int userId, string name, int? excludeId)
        {
            object r = DbConnectionFactory.ExecuteScalar(
                "SELECT COUNT(*) FROM EffectPresets WHERE UserId = @UserId AND Name = @Name AND EffectPresetId <> @ExcludeId;",
                new[] {
                    new SqlParameter("@UserId", SqlDbType.Int) { Value = userId },
                    new SqlParameter("@Name", SqlDbType.NVarChar, 100) { Value = name },
                    new SqlParameter("@ExcludeId", SqlDbType.Int) { Value = excludeId ?? 0 }
                });
            return Convert.ToInt32(r) > 0;
        }

        public int Insert(EffectPreset p, SqlTransaction trans = null)
        {
            string query = @"
                INSERT INTO EffectPresets (UserId, EffectDefinitionId, Name, ParamValuesJson, IsPublic, CreatedAt)
                VALUES (@UserId, @EffectDefinitionId, @Name, @ParamValuesJson, @IsPublic, SYSDATETIME());
                SELECT CAST(SCOPE_IDENTITY() AS INT);";
            return Convert.ToInt32(DbConnectionFactory.ExecuteScalar(query, WriteParameters(p), trans));
        }

        /// <summary>Etkilenen satır sayısı; sahip eşleşmezse 0.</summary>
        public int Update(EffectPreset p, SqlTransaction trans = null)
        {
            string query = @"
                UPDATE EffectPresets
                SET EffectDefinitionId = @EffectDefinitionId, Name = @Name, ParamValuesJson = @ParamValuesJson,
                    IsPublic = @IsPublic, UpdatedAt = SYSDATETIME()
                WHERE EffectPresetId = @Id AND UserId = @UserId;";
            var ps = new List<SqlParameter>(WriteParameters(p));
            ps.Add(new SqlParameter("@Id", SqlDbType.Int) { Value = p.EffectPresetId });
            return DbConnectionFactory.ExecuteNonQuery(query, ps.ToArray(), trans);
        }

        public int Delete(int id, int userId, SqlTransaction trans = null)
        {
            return DbConnectionFactory.ExecuteNonQuery(
                "DELETE FROM EffectPresets WHERE EffectPresetId = @Id AND UserId = @UserId;",
                new[] {
                    new SqlParameter("@Id", SqlDbType.Int) { Value = id },
                    new SqlParameter("@UserId", SqlDbType.Int) { Value = userId }
                }, trans);
        }

        /// <summary>Bu presetin yer aldığı paketlerin adları (tekrarsız).</summary>
        public List<string> GetPackNamesUsing(int presetId)
        {
            var dt = DbConnectionFactory.ExecuteQuery(@"
                SELECT DISTINCT k.Name
                FROM PackItems i
                INNER JOIN Packs k ON k.PackId = i.PackId
                WHERE i.EffectPresetId = @Id
                ORDER BY k.Name;",
                new[] { new SqlParameter("@Id", SqlDbType.Int) { Value = presetId } });
            var list = new List<string>();
            foreach (DataRow row in dt.Rows) list.Add(row["Name"].ToString());
            return list;
        }

        public List<int> GetIdsByEffect(int effectId, int userId)
        {
            var dt = DbConnectionFactory.ExecuteQuery(
                "SELECT EffectPresetId FROM EffectPresets WHERE EffectDefinitionId = @Id AND UserId = @UserId ORDER BY EffectPresetId;",
                new[] {
                    new SqlParameter("@Id", SqlDbType.Int) { Value = effectId },
                    new SqlParameter("@UserId", SqlDbType.Int) { Value = userId }
                });
            var list = new List<int>();
            foreach (DataRow row in dt.Rows) list.Add(Convert.ToInt32(row["EffectPresetId"]));
            return list;
        }

        private static SqlParameter[] WriteParameters(EffectPreset p)
        {
            return new[] {
                new SqlParameter("@UserId", SqlDbType.Int) { Value = p.UserId },
                new SqlParameter("@EffectDefinitionId", SqlDbType.Int) { Value = p.EffectDefinitionId },
                new SqlParameter("@Name", SqlDbType.NVarChar, 100) { Value = p.Name },
                new SqlParameter("@ParamValuesJson", SqlDbType.NVarChar, -1) { Value = p.ParamValuesJson },
                new SqlParameter("@IsPublic", SqlDbType.Bit) { Value = p.IsPublic }
            };
        }

        private static EffectPreset Map(DataRow row)
        {
            return new EffectPreset
            {
                EffectPresetId = Convert.ToInt32(row["EffectPresetId"]),
                UserId = Convert.ToInt32(row["UserId"]),
                EffectDefinitionId = Convert.ToInt32(row["EffectDefinitionId"]),
                Name = row["Name"].ToString(),
                ParamValuesJson = row["ParamValuesJson"].ToString(),
                IsPublic = Convert.ToBoolean(row["IsPublic"]),
                CreatedAt = Convert.ToDateTime(row["CreatedAt"]),
                UpdatedAt = row["UpdatedAt"] == DBNull.Value ? (DateTime?)null : Convert.ToDateTime(row["UpdatedAt"]),
                EffectName = row["EffectName"].ToString(),
                EffectCode = row["EffectCode"].ToString()
            };
        }
    }
}
