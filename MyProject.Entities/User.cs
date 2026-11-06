using System;

namespace MyProject.Entities
{
    public class User
    {
        public int UserId { get; set; }
        public string Email { get; set; } = string.Empty;
        public string FirstName { get; set; } = string.Empty;
        public string LastName { get; set; } = string.Empty;
        public DateTime? BirthDate { get; set; }
        public string PasswordHash { get; set; } = string.Empty;
        public string PasswordSalt { get; set; }
        public int? PasswordIterations { get; set; }
        /// <summary>NULL = eski kayıt = PBKDF2-HMAC-SHA256.</summary>
        public string PasswordAlgorithm { get; set; }
        public int RoleId { get; set; }
        public string RoleName { get; set; } = string.Empty;
        public bool IsActive { get; set; } = true;
        public bool MustChangePassword { get; set; } = true;
        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public int? CreatedBy { get; set; }

        /// <summary>Art arda hatalı giriş sayısı (yönerge §4.4).</summary>
        public int FailedLoginCount { get; set; }
        public DateTime? LockoutEndAt { get; set; }
        /// <summary>Sorgu anında (veritabanı saatiyle) hesap kilitli mi.</summary>
        public bool IsLockedNow { get; set; }

        public string FullName => $"{FirstName} {LastName}".Trim();

        public override string ToString() => $"{FullName} ({Email})";
    }
}
