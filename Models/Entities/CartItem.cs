namespace e_commerce.Models.Entities
{
    public class CartItem
    {
        public Guid Id { get; set; }
        public Guid CartId { get; set; }

        // The exact size / colour chosen; the product is reached through the variant
        public Guid ProductVariantId { get; set; }
        public int Quantity { get; set; }

        //Navigation Properties
        public Cart Cart { get; set; } = null!;
        public ProductVariant? ProductVariant { get; set; }
    }
}
