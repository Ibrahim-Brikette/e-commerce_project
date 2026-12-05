namespace e_commerce.Models.Entities
{
    public class RefreshToken
    {
        public Guid Id { get; set; }
        public String TokenHash { get; set; } = string.Empty;
        public DateTime ExpiresAt { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public bool IsRevoked { get; set; }

        public Guid UserId { get; set; }
        public User User { get; set; } = null!;
    }
    
}
