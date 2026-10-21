using System;
using System.Collections.Generic;
using System.Data;
using MyProject.Entities;

namespace MyProject.DAL
{
    public class RoleRepository
    {
        public List<Role> GetRoles()
        {
            var list = new List<Role>();
            string query = "SELECT RoleId, RoleName FROM Roles ORDER BY RoleId";
            var dt = DbConnectionFactory.ExecuteQuery(query);
            foreach (DataRow row in dt.Rows)
            {
                list.Add(new Role
                {
                    RoleId = Convert.ToInt32(row["RoleId"]),
                    RoleName = row["RoleName"].ToString()
                });
            }
            return list;
        }
    }
}
