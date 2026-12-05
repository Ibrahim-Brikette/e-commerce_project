namespace e_commerce.Models.Entities;

public enum ActionTokenPurpose
{
    EmailVerification = 1,
    PasswordReset = 2,
    RestoreLockout6 = 3,
    RestoreLockout8 = 4
}

public class UserActionToken
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;

    public string TokenHash { get; set; } = string.Empty;
    public ActionTokenPurpose Purpose { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public bool IsUsed { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}