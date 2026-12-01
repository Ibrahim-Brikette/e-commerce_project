namespace e_commerce.Models.Entities
{
    public class Product
    {
        public Guid Id { get; set; }

        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }

        public decimal Price { get; set; }

        public Guid BrandId { get; set; }
        public Brand Brand { get; set; }

        public string Gender { get; set; }

        public string? ImageUrl { get; set; }

        public Guid  CategoryId { get; set; }
        public Category? Category { get; set; } = null!;

        // One-to-many
        public ICollection<ProductVariant> Variants { get; set; } = new List<ProductVariant>();
        public ICollection<OrderItem> OrderItems { get; set; } = new List<OrderItem>();
        public ICollection<CartItem> CartItems { get; set; } = new List<CartItem>();
        public ICollection<WhishItem> WhishItems { get; set; } = new List<WhishItem>();

        // One-to-one
        public ClothingDetails? ClothingDetails { get; set; }
        public FragranceDetails? FragranceDetails { get; set; }
    }
}