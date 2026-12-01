namespace e_commerce.Models.Entities
{
    public class ClothingDetails
    {
        public Guid Id { get; set; }
        public Guid ProductId { get; set; }
        public string Material { get; set; }
        public string? Fit { get; set; }
      
        //Navigation Properties
        public Product? Product { get; set; }
    }
}
