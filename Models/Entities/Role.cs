using Microsoft.AspNetCore.Identity;

namespace e_commerce.Models.Entities
{
    public class Role : IdentityRole<Guid>
    {
        public string Name { get; set; } 
    }
}
