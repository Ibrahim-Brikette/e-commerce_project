using e_commerce.Models.Entities.Enums;
namespace e_commerce.Models.Entities
{
    public class Order
    {
        // Also used as the order number shown to the customer
        public Guid Id { get; set; }
        public Guid UserId { get; set; }

        // The address chosen at checkout. Optional: if the customer later deletes that address,
        // the order keeps its shipping snapshot below.
        public int? AdressId { get; set; }

        // Shipping address copied when the order is placed (editing the address later changes nothing here)
        public string? ShippingStreet { get; set; }
        public string ShippingCity { get; set; } = string.Empty;
        public string ShippingPostalCode { get; set; } = string.Empty;
        public string ShippingCountry { get; set; } = string.Empty;

        public DateTime OrderDate { get; set; }
        public decimal TotalAmount { get; set; }

        //order.Status.ToString() == "Pending"
        public OrderStatus Status { get; set; } = OrderStatus.Pending;
        public PaymentStatus PaymentStatus { get; set; } = PaymentStatus.Pending;

        //Navigation Properties
        public User? User { get; set; }
        public Adress? Adress { get; set; }
        public ICollection<OrderItem> OrderItems { get; set; } = new List<OrderItem>();
    }
}
