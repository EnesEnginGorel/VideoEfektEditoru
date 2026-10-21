using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using MyProject.Entities;

namespace MyProject.DAL
{
    public class UserRepository
    {
        public User GetByEmail(string email)
        {
            if (string.IsNullOrWhiteSpace(email)) return null;

            string query = @"
                SELECT u.UserId, u.Email, u.FirstName, u.LastName, u.BirthDate,
                       u.PasswordHash, u.PasswordSalt, u.PasswordIterations,
                       u.RoleId, r.RoleName, u.IsActive, u.MustChangePassword,
                       u.CreatedAt, u.CreatedBy
                FROM Users u
                INNER JOIN Roles r ON u.RoleId = r.RoleId
                WHERE u.Email = @Email";

            var dt = DbConnectionFactory.ExecuteQuery(query, new[] {
                new SqlParameter("@Email", SqlDbType.NVarChar, 150) { Value = email.Trim() }
            });

            if (dt.Rows.Count == 0) return null;
            return MapUser(dt.Rows[0]);
        }

        public User GetById(int id)
        {
            string query = @"
                SELECT u.UserId, u.Email, u.FirstName, u.LastName, u.BirthDate,
                       u.PasswordHash, u.PasswordSalt, u.PasswordIterations,
                       u.RoleId, r.RoleName, u.IsActive, u.MustChangePassword,
                       u.CreatedAt, u.CreatedBy
                FROM Users u
                INNER JOIN Roles r ON u.RoleId = r.RoleId
                WHERE u.UserId = @UserId";

            var dt = DbConnectionFactory.ExecuteQuery(query, new[] {
                new SqlParameter("@UserId", SqlDbType.Int) { Value = id }
            });

            if (dt.Rows.Count == 0) return null;
            return MapUser(dt.Rows[0]);
        }

        public List<User> GetAll()
        {
            var list = new List<User>();
            string query = @"
                SELECT u.UserId, u.Email, u.FirstName, u.LastName, u.BirthDate,
                       u.PasswordHash, u.PasswordSalt, u.PasswordIterations,
                       u.RoleId, r.RoleName, u.IsActive, u.MustChangePassword,
                       u.CreatedAt, u.CreatedBy
                FROM Users u
                INNER JOIN Roles r ON u.RoleId = r.RoleId
                ORDER BY u.CreatedAt DESC";

            var dt = DbConnectionFactory.ExecuteQuery(query);
            foreach (DataRow row in dt.Rows)
            {
                list.Add(MapUser(row));
            }
            return list;
        }

        public int InsertUser(User user, SqlTransaction trans = null)
        {
            string query = @"
                INSERT INTO Users (Email, FirstName, LastName, BirthDate, PasswordHash, PasswordSalt, PasswordIterations, RoleId, IsActive, MustChangePassword, CreatedAt, CreatedBy)
                VALUES (@Email, @FirstName, @LastName, @BirthDate, @PasswordHash, @PasswordSalt, @PasswordIterations, @RoleId, @IsActive, @MustChangePassword, SYSDATETIME(), @CreatedBy);
                SELECT SCOPE_IDENTITY();";

            var parameters = new[] {
                new SqlParameter("@Email", SqlDbType.NVarChar, 150) { Value = user.Email.Trim() },
                new SqlParameter("@FirstName", SqlDbType.NVarChar, 60) { Value = user.FirstName.Trim() },
                new SqlParameter("@LastName", SqlDbType.NVarChar, 60) { Value = user.LastName.Trim() },
                new SqlParameter("@BirthDate", SqlDbType.Date) { Value = (object)user.BirthDate ?? DBNull.Value },
                new SqlParameter("@PasswordHash", SqlDbType.NVarChar, 500) { Value = user.PasswordHash },
                new SqlParameter("@PasswordSalt", SqlDbType.NVarChar, 500) { Value = (object)user.PasswordSalt ?? DBNull.Value },
                new SqlParameter("@PasswordIterations", SqlDbType.Int) { Value = (object)user.PasswordIterations ?? DBNull.Value },
                new SqlParameter("@RoleId", SqlDbType.Int) { Value = user.RoleId },
                new SqlParameter("@IsActive", SqlDbType.Bit) { Value = user.IsActive },
                new SqlParameter("@MustChangePassword", SqlDbType.Bit) { Value = user.MustChangePassword },
                new SqlParameter("@CreatedBy", SqlDbType.Int) { Value = (object)user.CreatedBy ?? DBNull.Value }
            };

            object result = DbConnectionFactory.ExecuteScalar(query, parameters, trans);
            return Convert.ToInt32(result);
        }

        public bool UpdatePassword(int userId, string hash, string salt, int iterations, bool mustChangePassword, SqlTransaction trans = null)
        {
            string query = @"
                UPDATE Users
                SET PasswordHash = @Hash,
                    PasswordSalt = @Salt,
                    PasswordIterations = @Iterations,
                    MustChangePassword = @MustChangePassword
                WHERE UserId = @UserId";

            var parameters = new[] {
                new SqlParameter("@UserId", SqlDbType.Int) { Value = userId },
                new SqlParameter("@Hash", SqlDbType.NVarChar, 500) { Value = hash },
                new SqlParameter("@Salt", SqlDbType.NVarChar, 500) { Value = salt },
                new SqlParameter("@Iterations", SqlDbType.Int) { Value = iterations },
                new SqlParameter("@MustChangePassword", SqlDbType.Bit) { Value = mustChangePassword }
            };

            int affected = DbConnectionFactory.ExecuteNonQuery(query, parameters, trans);
            return affected > 0;
        }

        public bool SetActive(int userId, bool isActive, SqlTransaction trans = null)
        {
            string query = "UPDATE Users SET IsActive = @IsActive WHERE UserId = @UserId";
            var parameters = new[] {
                new SqlParameter("@UserId", SqlDbType.Int) { Value = userId },
                new SqlParameter("@IsActive", SqlDbType.Bit) { Value = isActive }
            };

            return DbConnectionFactory.ExecuteNonQuery(query, parameters, trans) > 0;
        }

        public bool UpdateRole(int userId, int roleId, SqlTransaction trans = null)
        {
            string query = "UPDATE Users SET RoleId = @RoleId WHERE UserId = @UserId";
            var parameters = new[] {
                new SqlParameter("@UserId", SqlDbType.Int) { Value = userId },
                new SqlParameter("@RoleId", SqlDbType.Int) { Value = roleId }
            };

            return DbConnectionFactory.ExecuteNonQuery(query, parameters, trans) > 0;
        }

        private User MapUser(DataRow row)
        {
            return new User
            {
                UserId = Convert.ToInt32(row["UserId"]),
                Email = row["Email"].ToString(),
                FirstName = row["FirstName"].ToString(),
                LastName = row["LastName"].ToString(),
                BirthDate = row["BirthDate"] == DBNull.Value ? (DateTime?)null : Convert.ToDateTime(row["BirthDate"]),
                PasswordHash = row["PasswordHash"].ToString(),
                PasswordSalt = row["PasswordSalt"] == DBNull.Value ? null : row["PasswordSalt"].ToString(),
                PasswordIterations = row["PasswordIterations"] == DBNull.Value ? (int?)null : Convert.ToInt32(row["PasswordIterations"]),
                RoleId = Convert.ToInt32(row["RoleId"]),
                RoleName = row["RoleName"].ToString(),
                IsActive = Convert.ToBoolean(row["IsActive"]),
                MustChangePassword = Convert.ToBoolean(row["MustChangePassword"]),
                CreatedAt = Convert.ToDateTime(row["CreatedAt"]),
                CreatedBy = row["CreatedBy"] == DBNull.Value ? (int?)null : Convert.ToInt32(row["CreatedBy"])
            };
        }
    }
}
