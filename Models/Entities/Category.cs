using e_commerce.Models.Entities.Enums;

namespace e_commerce.Models.Entities
{
    public class Category
    {
        public Guid Id { get; set; }
        public string Name { get; set; }
        public string? Description { get; set; }
        // Decides the product form and variants for every product of this category (see ProductType)
        public ProductType ProductType { get; set; } = ProductType.Other;

        //Navigation Properties
        public ICollection<Product> Products { get; set; } = new List<Product>();
    }
}
