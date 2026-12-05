using Microsoft.AspNetCore.Identity;

namespace e_commerce.Models.Entities
{
    public class User : IdentityUser<Guid>
    {
        // E-commerce properties
        public string FullName { get; set; } = string.Empty;
        public string FirstName { get; set; } = string.Empty;
        public string LastName { get; set; } = string.Empty;

        public ICollection<Order> Orders { get; set; } = new List<Order>();
        public Cart? Cart { get; set; }

        public WhishList? WishList { get; set; }
        public ICollection<Adress> Reviews { get; set; } = new List<Adress>();
        public bool IsPermanentlyBlocked { get; set; }
        public DateTime? RestoreDeadlineUtc { get; set; }

        public ICollection<RefreshToken> RefreshTokens { get; set; } = new List<RefreshToken>();
        public ICollection<UserActionToken> ActionTokens { get; set; } = new List<UserActionToken>();
    }
}
