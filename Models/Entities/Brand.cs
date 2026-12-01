namespace e_commerce.Models.Entities
{
    public class Brand
    {
        public Guid Id { get; set; }
        public string Name { get; set; }

        //Navigation Properties
        public ICollection<Product> Products { get; set; } = new List<Product>();
    }
}
