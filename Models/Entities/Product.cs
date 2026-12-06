namespace e_commerce.Models.Entities
{
    public class Product
    {
        public Guid Id { get; set; }

        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }

        // One price per product; variants (size / colour) share it
        public decimal Price { get; set; }

        public Guid BrandId { get; set; }
        public Brand Brand { get; set; } = null!;

        // One of ProductGenders.All: Men, Women, Unisex, Kids
        public string Gender { get; set; } = ProductGenders.Unisex;

        // Inactive products are hidden from the shop and cannot be added to a cart
        public bool IsActive { get; set; } = true;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public Guid CategoryId { get; set; }
        public Category? Category { get; set; }

        // One-to-many. Every product has at least one variant ("Default" when it has no sizes/colours);
        // stock, cart lines and order lines all live on variants.
        public ICollection<ProductVariant> Variants { get; set; } = new List<ProductVariant>();
        public ICollection<ProductImage> Images { get; set; } = new List<ProductImage>();
        public ICollection<WhishItem> WhishItems { get; set; } = new List<WhishItem>();

        // One-to-one
        public ClothingDetails? ClothingDetails { get; set; }
        public FragranceDetails? FragranceDetails { get; set; }
    }

    // Allowed values for Product.Gender
    public static class ProductGenders
    {
        public const string Men = "Men";
        public const string Women = "Women";
        public const string Unisex = "Unisex";
        public const string Kids = "Kids";

        public static readonly string[] All = { Men, Women, Unisex, Kids };
    }
}
