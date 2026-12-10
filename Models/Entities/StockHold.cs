namespace e_commerce.Models.Entities
{
    // A short reservation of stock for one customer who is on the checkout page.
    // While it lasts, other customers cannot buy those units: "available" = Stock - holds of other customers.
    // It ends when the order is placed (the stock is then taken for good), when it expires (5 minutes),
    // or when the customer's cart no longer contains the item.
    public class StockHold
    {
        public Guid Id { get; set; }
        public Guid ProductVariantId { get; set; }
        public Guid UserId { get; set; }
        public int Quantity { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime ExpiresAt { get; set; }

        public ProductVariant ProductVariant { get; set; } = null!;
    }
}
