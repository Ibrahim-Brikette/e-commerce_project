namespace e_commerce.Models.Entities;

public class Adress
{
    public int Id { get; set; }
    public Guid UserId { get; set; }
    public string? Street { get; set; }
    public string City { get; set; } = string.Empty;
    public string PostalCode { get; set; } = string.Empty;
    public string Country { get; set; } = string.Empty;
    public bool IsDefault { get; set; }

    public User? User { get; set; }
    public ICollection<Order> OrderItems { get; set; } = new List<Order>();
}