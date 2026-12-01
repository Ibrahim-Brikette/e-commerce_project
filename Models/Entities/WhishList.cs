namespace e_commerce.Models.Entities
{
    public class WhishList
    {
        public Guid Id { get; set; }
        public Guid UserId { get; set; }
        public DateTime CreatedAt { get; set; }

        //Navigation Properties
        public User User { get; set; }
        public ICollection<WhishItem> Products { get; set; } = new List<WhishItem>();
    }
}
