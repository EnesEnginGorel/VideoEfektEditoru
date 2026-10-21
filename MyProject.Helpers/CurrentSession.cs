namespace MyProject.Helpers
{
    /// <summary>
    /// Oturumu merkezi yöneten statik sınıf.
    /// Kılavuz Madde 13 ile birebir uyumludur.
    /// </summary>
    public static class CurrentSession
    {
        public static int? UserId { get; private set; }
        public static string Email { get; private set; } = string.Empty;
        public static string FirstName { get; private set; } = string.Empty;
        public static string LastName { get; private set; } = string.Empty;
        public static string RoleName { get; private set; } = string.Empty;

        public static string FullName => $"{FirstName} {LastName}".Trim();
        public static bool IsAuthenticated => UserId.HasValue;
        public static bool IsAdmin => IsAuthenticated && RoleName == "Admin";

        public static void Start(int userId, string email, string firstName, string lastName, string roleName)
        {
            UserId = userId;
            Email = email;
            FirstName = firstName;
            LastName = lastName;
            RoleName = roleName;
        }

        public static void Clear()
        {
            UserId = null;
            Email = string.Empty;
            FirstName = string.Empty;
            LastName = string.Empty;
            RoleName = string.Empty;
        }
    }
}
