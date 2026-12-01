namespace e_commerce.Models.Entities
{
    public class UserRole
    {
        public Guid UserId { get; set; }
        public Guid RoleId { get; set; }

        //Navigation properties
        public User User { get; set; }
        public Role Role { get; set; }
    }
}
