using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using MyProject.Entities;

namespace MyProject.DAL
{
    /// <summary>EffectDefinitions tablosu. Yalnız parametreli SQL; sahiplik WHERE UserId = @UserId ile de korunur.</summary>
    public class EffectDefinitionRepository
    {
        private const string SelectColumns = @"
            SELECT EffectDefinitionId, UserId, Code, Name, Category, Description, SkslCode, DescriptorJson,
                   IsBuiltIn, IsPublic, SourceUrl, License, CreatedAt, UpdatedAt
            FROM EffectDefinitions ";

        public List<EffectDefinition> GetBuiltIns()
        {
            var dt = DbConnectionFactory.ExecuteQuery(SelectColumns + "WHERE IsBuiltIn = 1 ORDER BY Category, Name;");
            return MapAll(dt);
        }

        /// <summary>userId null = yerleşik efekt aranır.</summary>
        public EffectDefinition GetByCode(int? userId, string code, SqlTransaction trans = null)
        {
            string query = SelectColumns + "WHERE Code = @Code AND ISNULL(UserId, -1) = ISNULL(@UserId, -1);";
            var dt = DbConnectionFactory.ExecuteQuery(query, new[] {
                new SqlParameter("@Code", SqlDbType.NVarChar, 60) { Value = code },
                new SqlParameter("@UserId", SqlDbType.Int) { Value = (object)userId ?? DBNull.Value }
            }, trans);
            return dt.Rows.Count == 0 ? null : Map(dt.Rows[0]);
        }

        public EffectDefinition GetById(int id)
        {
            var dt = DbConnectionFactory.ExecuteQuery(SelectColumns + "WHERE EffectDefinitionId = @Id;", new[] {
                new SqlParameter("@Id", SqlDbType.Int) { Value = id }
            });
            return dt.Rows.Count == 0 ? null : Map(dt.Rows[0]);
        }

        /// <summary>Yerleşik efektler + kullanıcının kendi efektleri.</summary>
        public List<EffectDefinition> GetVisibleTo(int userId)
        {
            var dt = DbConnectionFactory.ExecuteQuery(
                SelectColumns + "WHERE IsBuiltIn = 1 OR UserId = @UserId ORDER BY Category, Name;",
                new[] { new SqlParameter("@UserId", SqlDbType.Int) { Value = userId } });
            return MapAll(dt);
        }

        public int Insert(EffectDefinition e, SqlTransaction trans = null)
        {
            string query = @"
                INSERT INTO EffectDefinitions (UserId, Code, Name, Category, Description, SkslCode, DescriptorJson, IsBuiltIn, IsPublic, SourceUrl, License, CreatedAt)
                VALUES (@UserId, @Code, @Name, @Category, @Description, @SkslCode, @DescriptorJson, @IsBuiltIn, @IsPublic, @SourceUrl, @License, SYSDATETIME());
                SELECT CAST(SCOPE_IDENTITY() AS INT);";
            object id = DbConnectionFactory.ExecuteScalar(query, WriteParameters(e), trans);
            return Convert.ToInt32(id);
        }

        /// <summary>
        /// Satırı günceller; sahip eşleşmezse (başkasının efekti) 0 satır etkilenir.
        /// Yerleşik efekt için e.UserId = null verilir (senkron). Code değişmez.
        /// </summary>
        public int Update(EffectDefinition e, SqlTransaction trans = null)
        {
            string query = @"
                UPDATE EffectDefinitions
                SET Code = @Code, Name = @Name, Category = @Category, Description = @Description, SkslCode = @SkslCode,
                    DescriptorJson = @DescriptorJson, IsPublic = @IsPublic, SourceUrl = @SourceUrl, License = @License,
                    UpdatedAt = SYSDATETIME()
                WHERE EffectDefinitionId = @Id AND ISNULL(UserId, -1) = ISNULL(@UserId, -1);";
            var p = new List<SqlParameter>(WriteParameters(e));
            p.Add(new SqlParameter("@Id", SqlDbType.Int) { Value = e.EffectDefinitionId });
            return DbConnectionFactory.ExecuteNonQuery(query, p.ToArray(), trans);
        }

        /// <summary>Yalnız kullanıcının KENDİ efektini siler (yerleşik silinemez).</summary>
        public int Delete(int id, int userId, SqlTransaction trans = null)
        {
            string query = "DELETE FROM EffectDefinitions WHERE EffectDefinitionId = @Id AND UserId = @UserId AND IsBuiltIn = 0;";
            return DbConnectionFactory.ExecuteNonQuery(query, new[] {
                new SqlParameter("@Id", SqlDbType.Int) { Value = id },
                new SqlParameter("@UserId", SqlDbType.Int) { Value = userId }
            }, trans);
        }

        /// <summary>Bu efekti kullanan, KULLANICININ kendi presetlerinin adları (başkalarının presetleri sızmaz).</summary>
        public List<string> GetPresetNamesUsing(int effectId, int userId)
        {
            var dt = DbConnectionFactory.ExecuteQuery(
                "SELECT Name FROM EffectPresets WHERE EffectDefinitionId = @Id AND UserId = @UserId ORDER BY Name;",
                new[] {
                    new SqlParameter("@Id", SqlDbType.Int) { Value = effectId },
                    new SqlParameter("@UserId", SqlDbType.Int) { Value = userId }
                });
            var list = new List<string>();
            foreach (DataRow row in dt.Rows) list.Add(row["Name"].ToString());
            return list;
        }

        private static SqlParameter[] WriteParameters(EffectDefinition e)
        {
            return new[] {
                new SqlParameter("@UserId", SqlDbType.Int) { Value = (object)e.UserId ?? DBNull.Value },
                new SqlParameter("@Code", SqlDbType.NVarChar, 60) { Value = e.Code },
                new SqlParameter("@Name", SqlDbType.NVarChar, 100) { Value = e.Name },
                new SqlParameter("@Category", SqlDbType.NVarChar, 40) { Value = e.Category },
                new SqlParameter("@Description", SqlDbType.NVarChar, 500) { Value = (object)e.Description ?? DBNull.Value },
                new SqlParameter("@SkslCode", SqlDbType.NVarChar, -1) { Value = e.SkslCode },
                new SqlParameter("@DescriptorJson", SqlDbType.NVarChar, -1) { Value = (object)e.DescriptorJson ?? DBNull.Value },
                new SqlParameter("@IsBuiltIn", SqlDbType.Bit) { Value = e.IsBuiltIn },
                new SqlParameter("@IsPublic", SqlDbType.Bit) { Value = e.IsPublic },
                new SqlParameter("@SourceUrl", SqlDbType.NVarChar, 400) { Value = (object)e.SourceUrl ?? DBNull.Value },
                new SqlParameter("@License", SqlDbType.NVarChar, 60) { Value = (object)e.License ?? DBNull.Value }
            };
        }

        private static List<EffectDefinition> MapAll(DataTable dt)
        {
            var list = new List<EffectDefinition>();
            foreach (DataRow row in dt.Rows) list.Add(Map(row));
            return list;
        }

        private static EffectDefinition Map(DataRow row)
        {
            return new EffectDefinition
            {
                EffectDefinitionId = Convert.ToInt32(row["EffectDefinitionId"]),
                UserId = row["UserId"] == DBNull.Value ? (int?)null : Convert.ToInt32(row["UserId"]),
                Code = row["Code"].ToString(),
                Name = row["Name"].ToString(),
                Category = row["Category"].ToString(),
                Description = row["Description"] == DBNull.Value ? null : row["Description"].ToString(),
                SkslCode = row["SkslCode"].ToString(),
                DescriptorJson = row["DescriptorJson"] == DBNull.Value ? null : row["DescriptorJson"].ToString(),
                IsBuiltIn = Convert.ToBoolean(row["IsBuiltIn"]),
                IsPublic = Convert.ToBoolean(row["IsPublic"]),
                SourceUrl = row["SourceUrl"] == DBNull.Value ? null : row["SourceUrl"].ToString(),
                License = row["License"] == DBNull.Value ? null : row["License"].ToString(),
                CreatedAt = Convert.ToDateTime(row["CreatedAt"]),
                UpdatedAt = row["UpdatedAt"] == DBNull.Value ? (DateTime?)null : Convert.ToDateTime(row["UpdatedAt"])
            };
        }
    }
}
