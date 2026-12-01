using Microsoft.AspNetCore.Identity;

namespace e_commerce.Models.Entities
{
    public class User : IdentityUser<Guid>
    {
        // E-commerce properties
        public string FirstName { get; set; } = string.Empty;
        public string LastName { get; set; } = string.Empty;

        public ICollection<Order> Orders { get; set; } = new List<Order>();
        public Cart? Cart { get; set; }

        public WhishList? WishList { get; set; }
        public ICollection<Adress> Reviews { get; set; } = new List<Adress>();
    }
}
