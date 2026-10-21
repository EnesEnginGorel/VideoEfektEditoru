using System;

namespace MyProject.Entities
{
    public class PasswordResetToken
    {
        public long TokenId { get; set; }
        public int UserId { get; set; }
        public string TokenHash { get; set; } = string.Empty;
        public DateTime ExpiresAt { get; set; }
        public DateTime? UsedAt { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.Now;

        public bool IsUsed => UsedAt.HasValue;
        public bool IsExpired => DateTime.Now > ExpiresAt;
        public bool IsValid => !IsUsed && !IsExpired;
    }
}
