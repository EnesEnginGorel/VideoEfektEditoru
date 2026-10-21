namespace MyProject.Entities
{
    public class Role
    {
        public int RoleId { get; set; }
        public string RoleName { get; set; }

        public override string ToString() => RoleName;
    }
}
