namespace e_commerce.Models.Entities
{
    public class RefreshToken
    {
        public Guid Id { get; set; }
        public String TokenHash { get; set; } = string.Empty;
        public DateTime ExpiresAt { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public bool IsRevoked { get; set; }
        public DateTime? RevokedAtUtc { get; set; }

        // Set when this token is rotated: points to the token that replaced it.
        // A revoked token that has a replacement and is used again = token reuse (possible theft).
        public string? ReplacedByTokenHash { get; set; }

        public Guid UserId { get; set; }
        public User User { get; set; } = null!;
    }
    
}
