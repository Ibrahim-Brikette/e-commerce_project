namespace e_commerce.Models.Entities
{
    // What the customer actually buys: one size / colour of a product.
    // A product without sizes or colours has a single "Default" variant.
    public class ProductVariant
    {
        public const string DefaultDescription = "Default";

        public Guid Id { get; set; }
        public Guid ProductId { get; set; }
        public string? Size { get; set; }
        public string? Color { get; set; }
        public string? Description { get; set; }

        // Optional own price (e.g. a 100 ml bottle costs more than 30 ml). Null = the product's price.
        public decimal? Price { get; set; }

        // Units available. Reduced when an order is placed, put back when it is cancelled.
        public int Stock { get; set; }

        // Optional stock-keeping code (unique when set)
        public string? Sku { get; set; }

        // A variant that was ordered cannot be deleted (order history); deactivate it instead
        public bool IsActive { get; set; } = true;

        //Navigation Properties
        public Product Product { get; set; } = null!;
        public ICollection<CartItem> CartItems { get; set; } = new List<CartItem>();
        public ICollection<OrderItem> OrderItems { get; set; } = new List<OrderItem>();

        // The price the customer pays for this variant: its own price, or the product's price
        public decimal EffectivePrice => Price ?? Product.Price;

        // "M / Blue", "M", "Blue" or "Default". Not stored: computed from the columns.
        public string Label =>
            (Size, Color) switch
            {
                (not null and not "", not null and not "") => $"{Size} / {Color}",
                (not null and not "", _) => Size!,
                (_, not null and not "") => Color!,
                _ => string.IsNullOrWhiteSpace(Description) ? DefaultDescription : Description!
            };
    }
}
