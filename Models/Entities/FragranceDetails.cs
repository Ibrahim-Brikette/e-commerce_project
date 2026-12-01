namespace e_commerce.Models.Entities
{
    public class FragranceDetails
    {
        public Guid Id { get; set; }
        public Guid ProductId { get; set; }
        public string FragranceFamily { get; set; }
        public string TopNotes { get; set; }
        public string? MiddleNotes { get; set; }
        public string? BaseNotes { get; set; }
        public string? Concentration { get; set; }
        public string Season { get; set; }
        
        //Navigation Properties
        public Product? Product { get; set; }
    }
}
