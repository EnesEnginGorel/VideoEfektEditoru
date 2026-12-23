using System;
using System.Configuration;
using System.Data;
using System.Data.SqlClient;

namespace MyProject.DAL
{
    /// <summary>
    /// Kılavuz Madde 4 ve 14'e göre:
    /// SQL Injection korumalı parametrik sorguları ve çok adımlı işlemlerde
    /// Transaction yönetimini destekleyen ADO.NET bağlantı motoru.
    /// </summary>
    public static class DbConnectionFactory
    {
        private static readonly string DefaultConn =
            "Server=localhost;Database=SecureUserManagementDB;Integrated Security=True;TrustServerCertificate=True;";

        private static volatile string _active;

        /// <summary>
        /// G108: açılışta çalıştığı görülen bağlantı (App.config'dekinden başka sunucu olabilir). null = App.config'e dön.
        /// Çağrılmazsa bağlantı eskisi gibi App.config'den gelir.
        /// </summary>
        public static void UseConnection(string connectionString) { _active = connectionString; }

        /// <summary>Uygulamanın kullandığı bağlantı.</summary>
        public static string ConnectionString { get { return _active ?? ConfiguredConnectionString; } }

        /// <summary>App.config'deki bağlantı (yoksa varsayılan).</summary>
        public static string ConfiguredConnectionString
        {
            get
            {
                try
                {
                    var cs = ConfigurationManager.ConnectionStrings["DbConn"];
                    if (cs != null && !string.IsNullOrWhiteSpace(cs.ConnectionString))
                        return cs.ConnectionString;
                }
                catch { }
                return DefaultConn;
            }
        }

        public static SqlConnection CreateConnection() => new SqlConnection(ConnectionString);

        public static int ExecuteNonQuery(string query, SqlParameter[] parameters = null, SqlTransaction trans = null)
        {
            if (trans != null)
            {
                using (var cmd = new SqlCommand(query, trans.Connection, trans))
                {
                    if (parameters != null && parameters.Length > 0)
                        cmd.Parameters.AddRange(parameters);
                    return cmd.ExecuteNonQuery();
                }
            }
            else
            {
                using (var conn = CreateConnection())
                using (var cmd = new SqlCommand(query, conn))
                {
                    if (parameters != null && parameters.Length > 0)
                        cmd.Parameters.AddRange(parameters);
                    conn.Open();
                    return cmd.ExecuteNonQuery();
                }
            }
        }

        public static object ExecuteScalar(string query, SqlParameter[] parameters = null, SqlTransaction trans = null)
        {
            if (trans != null)
            {
                using (var cmd = new SqlCommand(query, trans.Connection, trans))
                {
                    if (parameters != null && parameters.Length > 0)
                        cmd.Parameters.AddRange(parameters);
                    return cmd.ExecuteScalar();
                }
            }
            else
            {
                using (var conn = CreateConnection())
                using (var cmd = new SqlCommand(query, conn))
                {
                    if (parameters != null && parameters.Length > 0)
                        cmd.Parameters.AddRange(parameters);
                    conn.Open();
                    return cmd.ExecuteScalar();
                }
            }
        }

        public static DataTable ExecuteQuery(string query, SqlParameter[] parameters = null, SqlTransaction trans = null)
        {
            if (trans != null)
            {
                using (var cmd = new SqlCommand(query, trans.Connection, trans))
                {
                    if (parameters != null && parameters.Length > 0)
                        cmd.Parameters.AddRange(parameters);
                    using (var da = new SqlDataAdapter(cmd))
                    {
                        var dt = new DataTable();
                        da.Fill(dt);
                        return dt;
                    }
                }
            }
            else
            {
                using (var conn = CreateConnection())
                using (var cmd = new SqlCommand(query, conn))
                {
                    if (parameters != null && parameters.Length > 0)
                        cmd.Parameters.AddRange(parameters);
                    using (var da = new SqlDataAdapter(cmd))
                    {
                        var dt = new DataTable();
                        da.Fill(dt);
                        return dt;
                    }
                }
            }
        }
    }
}
