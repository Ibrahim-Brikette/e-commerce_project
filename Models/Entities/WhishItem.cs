namespace e_commerce.Models.Entities
{
    public class WhishItem
    {
        public Guid Id { get; set; }
        public Guid WhishListId { get; set; }
        public Guid ProductId { get; set; }
        public DateTime AddedAt { get; set; }

        //Navigation Properties
        public Product Product { get; set; }
    }
}
