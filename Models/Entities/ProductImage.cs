namespace e_commerce.Models.Entities
{
    // A product photo. The file itself is stored in wwwroot/uploads/products/{FileName};
    // the database keeps only its name, and the URL is built in code.
    public class ProductImage
    {
        public Guid Id { get; set; }
        public Guid ProductId { get; set; }

        // Random unique name given by the server, e.g. "3f9c2b1e....webp"
        public string FileName { get; set; } = string.Empty;
        public string? AltText { get; set; }
        public int SortOrder { get; set; }

        // The photo shown in product lists (one per product)
        public bool IsMain { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public Product Product { get; set; } = null!;
    }
}
