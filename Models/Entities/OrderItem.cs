namespace e_commerce.Models.Entities
{
    public class OrderItem
    {
        public Guid Id { get; set; }
        public Guid OrderId { get; set; }

        // The exact size / colour bought
        public Guid ProductVariantId { get; set; }

        // Snapshot taken when the order is placed, so renaming a product or changing
        // its price later never rewrites an old order
        public string ProductName { get; set; } = string.Empty;
        public string VariantLabel { get; set; } = string.Empty;
        public int Quantity { get; set; }
        public decimal UnitPrice { get; set; }
        public decimal SubTotal { get; set; }

        //Navigation Properties
        //The ! tells the C# compiler that you intentionally accept the initial null state.
        public Order Order { get; set; } = null!;
        public ProductVariant ProductVariant { get; set; } = null!;
    }
}
