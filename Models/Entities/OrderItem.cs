namespace e_commerce.Models.Entities
{
    public class OrderItem
    {
        public Guid Id { get; set; }
        public Guid OrderId { get; set; }
        public Guid ProductId { get; set; }
        public int Quantity { get; set; }
        public decimal UnitPrice { get; set; }
        public decimal? SubTotal { get; set; }

        //Navigation Properties
        //The ! tells the C# compiler that you intentionally accept the initial null state.
        public Order Order { get; set; } = null!;
        public Product Product { get; set; } = null!;
    }
}
