namespace e_commerce.Models.Entities
{
    public class Adress
    {
        public int Id { get; set; }
        public string? Street { get; set; }
        public string City { get; set; }
        public string PostalCode { get; set; }
        public string Country { get; set; }
        private bool IsDefault { get; set; }

        //Navigation Properties
        public ICollection<Order> OrderItems { get; set; } = new List<Order>();
    }
}
