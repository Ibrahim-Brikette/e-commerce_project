namespace e_commerce.Models.Entities
{
    public class Category
    {
        public Guid Id { get; set; }
        public string Name { get; set; }
        public string? Description { get; set; }

        //Navigation Properties
        public ICollection<Product> Products { get; set; } = new List<Product>();
    }
}
