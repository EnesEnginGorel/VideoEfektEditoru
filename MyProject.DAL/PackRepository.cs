using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using MyProject.Entities;

namespace MyProject.DAL
{
    /// <summary>Packs ve PackItems tabloları. Yalnız parametreli SQL; paket yazma/silme WHERE UserId = @UserId ile korunur.</summary>
    public class PackRepository
    {
        // G89: ContentJson sütunu Database\UpdateCombos_G89.sql ile eklenir. Henüz yoksa sorgular sütunsuz çalışır (uygulama açılır, eski kombolar çalışır).
        // Sütun bir kez görülünce yeniden sorulmaz; yoksa her seferinde yeniden bakılır (script koşulunca uygulamayı kapatmak gerekmesin).
        private static volatile bool _contentColumnSeen;
        private static Func<bool> _contentColumnProbe = () =>
        {
            object length = DbConnectionFactory.ExecuteScalar("SELECT COL_LENGTH('Packs', 'ContentJson');");
            return length != null && length != DBNull.Value;
        };

        public bool HasContentColumn
        {
            get
            {
                if (_contentColumnSeen) return true;
                return _contentColumnSeen = _contentColumnProbe();
            }
        }

        private string ContentColumn { get { return HasContentColumn ? "k.ContentJson" : "CAST(NULL AS NVARCHAR(MAX)) AS ContentJson"; } }

        public List<Pack> GetByUser(int userId, string search)
        {
            string query = @"
                SELECT " + ContentColumn + @", k.PackId, k.UserId, k.Name, k.Description, k.IsPublic, k.CreatedAt, k.UpdatedAt,
                       (SELECT COUNT(*) FROM PackItems i WHERE i.PackId = k.PackId) AS ItemCount
                FROM Packs k
                WHERE k.UserId = @UserId ";
            var ps = new List<SqlParameter> { new SqlParameter("@UserId", SqlDbType.Int) { Value = userId } };
            if (!string.IsNullOrWhiteSpace(search))
            {
                query += "AND k.Name LIKE @Search ";
                ps.Add(new SqlParameter("@Search", SqlDbType.NVarChar, 300) { Value = SqlLike.Contains(search) });
            }
            query += "ORDER BY k.Name;";

            var list = new List<Pack>();
            foreach (DataRow row in DbConnectionFactory.ExecuteQuery(query, ps.ToArray()).Rows) list.Add(Map(row));
            return list;
        }

        public Pack GetById(int id)
        {
            var dt = DbConnectionFactory.ExecuteQuery(@"
                SELECT " + ContentColumn + @", k.PackId, k.UserId, k.Name, k.Description, k.IsPublic, k.CreatedAt, k.UpdatedAt,
                       (SELECT COUNT(*) FROM PackItems i WHERE i.PackId = k.PackId) AS ItemCount
                FROM Packs k
                WHERE k.PackId = @Id;",
                new[] { new SqlParameter("@Id", SqlDbType.Int) { Value = id } });
            return dt.Rows.Count == 0 ? null : Map(dt.Rows[0]);
        }

        /// <summary>Kullanıcının bu adlı paketi (harmanlama gereği büyük/küçük harf duyarsız); yoksa null.</summary>
        public Pack GetByName(int userId, string name)
        {
            object id = DbConnectionFactory.ExecuteScalar("SELECT PackId FROM Packs WHERE UserId = @UserId AND Name = @Name;", new[] {
                new SqlParameter("@UserId", SqlDbType.Int) { Value = userId },
                new SqlParameter("@Name", SqlDbType.NVarChar, 100) { Value = name }
            });
            return id == null || id == DBNull.Value ? null : GetById(Convert.ToInt32(id));
        }

        /// <summary>G89: kombo içeriğini yazar (yalnız sahibinin paketine). Sütun yoksa çağrılmaz (HasContentColumn).</summary>
        public int UpdateContent(int packId, int userId, string contentJson, SqlTransaction trans = null)
        {
            return DbConnectionFactory.ExecuteNonQuery(
                "UPDATE Packs SET ContentJson = @Content, UpdatedAt = SYSDATETIME() WHERE PackId = @Id AND UserId = @UserId;",
                new[] {
                    new SqlParameter("@Content", SqlDbType.NVarChar, -1) { Value = (object)contentJson ?? DBNull.Value },
                    new SqlParameter("@Id", SqlDbType.Int) { Value = packId },
                    new SqlParameter("@UserId", SqlDbType.Int) { Value = userId }
                }, trans);
        }

        /// <summary>SortOrder sıralı öğeler; PresetName ve EffectName JOIN ile dolar.</summary>
        public List<PackItem> GetItems(int packId)
        {
            var dt = DbConnectionFactory.ExecuteQuery(@"
                SELECT i.PackItemId, i.PackId, i.EffectPresetId, i.OffsetMs, i.SortOrder, i.Intensity, i.Mix, i.Seed,
                       p.Name AS PresetName, e.Name AS EffectName
                FROM PackItems i
                INNER JOIN EffectPresets p ON p.EffectPresetId = i.EffectPresetId
                INNER JOIN EffectDefinitions e ON e.EffectDefinitionId = p.EffectDefinitionId
                WHERE i.PackId = @PackId
                ORDER BY i.SortOrder, i.PackItemId;",
                new[] { new SqlParameter("@PackId", SqlDbType.Int) { Value = packId } });
            var list = new List<PackItem>();
            foreach (DataRow row in dt.Rows)
            {
                list.Add(new PackItem
                {
                    PackItemId = Convert.ToInt32(row["PackItemId"]),
                    PackId = Convert.ToInt32(row["PackId"]),
                    EffectPresetId = Convert.ToInt32(row["EffectPresetId"]),
                    OffsetMs = Convert.ToInt32(row["OffsetMs"]),
                    SortOrder = Convert.ToInt32(row["SortOrder"]),
                    Intensity = Convert.ToDouble(row["Intensity"]),
                    Mix = Convert.ToDouble(row["Mix"]),
                    Seed = Convert.ToInt32(row["Seed"]),
                    PresetName = row["PresetName"].ToString(),
                    EffectName = row["EffectName"].ToString()
                });
            }
            return list;
        }

        public bool NameExists(int userId, string name, int? excludeId)
        {
            object r = DbConnectionFactory.ExecuteScalar(
                "SELECT COUNT(*) FROM Packs WHERE UserId = @UserId AND Name = @Name AND PackId <> @ExcludeId;",
                new[] {
                    new SqlParameter("@UserId", SqlDbType.Int) { Value = userId },
                    new SqlParameter("@Name", SqlDbType.NVarChar, 100) { Value = name },
                    new SqlParameter("@ExcludeId", SqlDbType.Int) { Value = excludeId ?? 0 }
                });
            return Convert.ToInt32(r) > 0;
        }

        public int Insert(Pack pack, SqlTransaction trans = null)
        {
            string query = @"
                INSERT INTO Packs (UserId, Name, Description, IsPublic, CreatedAt)
                VALUES (@UserId, @Name, @Description, @IsPublic, SYSDATETIME());
                SELECT CAST(SCOPE_IDENTITY() AS INT);";
            return Convert.ToInt32(DbConnectionFactory.ExecuteScalar(query, WriteParameters(pack), trans));
        }

        public int Update(Pack pack, SqlTransaction trans = null)
        {
            string query = @"
                UPDATE Packs SET Name = @Name, Description = @Description, IsPublic = @IsPublic, UpdatedAt = SYSDATETIME()
                WHERE PackId = @Id AND UserId = @UserId;";
            var ps = new List<SqlParameter>(WriteParameters(pack));
            ps.Add(new SqlParameter("@Id", SqlDbType.Int) { Value = pack.PackId });
            return DbConnectionFactory.ExecuteNonQuery(query, ps.ToArray(), trans);
        }

        /// <summary>Paketi siler; öğeler FK CASCADE ile gider.</summary>
        public int Delete(int id, int userId, SqlTransaction trans = null)
        {
            return DbConnectionFactory.ExecuteNonQuery(
                "DELETE FROM Packs WHERE PackId = @Id AND UserId = @UserId;",
                new[] {
                    new SqlParameter("@Id", SqlDbType.Int) { Value = id },
                    new SqlParameter("@UserId", SqlDbType.Int) { Value = userId }
                }, trans);
        }

        /// <summary>Paketin öğelerini siler (yalnız paket kullanıcının ise).</summary>
        public int DeleteItems(int packId, int userId, SqlTransaction trans = null)
        {
            return DbConnectionFactory.ExecuteNonQuery(@"
                DELETE FROM PackItems
                WHERE PackId = @PackId AND PackId IN (SELECT PackId FROM Packs WHERE UserId = @UserId);",
                new[] {
                    new SqlParameter("@PackId", SqlDbType.Int) { Value = packId },
                    new SqlParameter("@UserId", SqlDbType.Int) { Value = userId }
                }, trans);
        }

        public int InsertItem(PackItem item, SqlTransaction trans = null)
        {
            string query = @"
                INSERT INTO PackItems (PackId, EffectPresetId, OffsetMs, SortOrder, Intensity, Mix, Seed)
                VALUES (@PackId, @EffectPresetId, @OffsetMs, @SortOrder, @Intensity, @Mix, @Seed);
                SELECT CAST(SCOPE_IDENTITY() AS INT);";
            return Convert.ToInt32(DbConnectionFactory.ExecuteScalar(query, new[] {
                new SqlParameter("@PackId", SqlDbType.Int) { Value = item.PackId },
                new SqlParameter("@EffectPresetId", SqlDbType.Int) { Value = item.EffectPresetId },
                new SqlParameter("@OffsetMs", SqlDbType.Int) { Value = item.OffsetMs },
                new SqlParameter("@SortOrder", SqlDbType.Int) { Value = item.SortOrder },
                new SqlParameter("@Intensity", SqlDbType.Float) { Value = item.Intensity },
                new SqlParameter("@Mix", SqlDbType.Float) { Value = item.Mix },
                new SqlParameter("@Seed", SqlDbType.Int) { Value = item.Seed }
            }, trans));
        }

        /// <summary>Bir presetin tüm paket öğelerini siler (yalnız kullanıcının paketlerindekileri).</summary>
        public int DeleteItemsByPreset(int presetId, int userId, SqlTransaction trans = null)
        {
            return DbConnectionFactory.ExecuteNonQuery(@"
                DELETE FROM PackItems
                WHERE EffectPresetId = @PresetId AND PackId IN (SELECT PackId FROM Packs WHERE UserId = @UserId);",
                new[] {
                    new SqlParameter("@PresetId", SqlDbType.Int) { Value = presetId },
                    new SqlParameter("@UserId", SqlDbType.Int) { Value = userId }
                }, trans);
        }

        private static SqlParameter[] WriteParameters(Pack pack)
        {
            return new[] {
                new SqlParameter("@UserId", SqlDbType.Int) { Value = pack.UserId },
                new SqlParameter("@Name", SqlDbType.NVarChar, 100) { Value = pack.Name },
                new SqlParameter("@Description", SqlDbType.NVarChar, 500) { Value = (object)pack.Description ?? DBNull.Value },
                new SqlParameter("@IsPublic", SqlDbType.Bit) { Value = pack.IsPublic }
            };
        }

        private static Pack Map(DataRow row)
        {
            return new Pack
            {
                PackId = Convert.ToInt32(row["PackId"]),
                UserId = Convert.ToInt32(row["UserId"]),
                Name = row["Name"].ToString(),
                Description = row["Description"] == DBNull.Value ? null : row["Description"].ToString(),
                IsPublic = Convert.ToBoolean(row["IsPublic"]),
                CreatedAt = Convert.ToDateTime(row["CreatedAt"]),
                UpdatedAt = row["UpdatedAt"] == DBNull.Value ? (DateTime?)null : Convert.ToDateTime(row["UpdatedAt"]),
                ItemCount = Convert.ToInt32(row["ItemCount"]),
                ContentJson = row["ContentJson"] == DBNull.Value ? null : row["ContentJson"].ToString()
            };
        }
    }
}
