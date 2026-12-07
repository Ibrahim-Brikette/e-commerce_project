using e_commerce.Models.DTOs;
using e_commerce.Models.Entities.Enums;

namespace e_commerce.Models.ViewModels.Orders;

// One line of an order as the pages show it (name, variant and price are the copies saved with the order)
public record OrderLineView(
    Guid? ProductId,          // null when the product was deleted since: the line is then not a link
    string ProductName,
    string VariantLabel,
    string? ImageUrl,
    decimal UnitPrice,
    int Quantity,
    decimal SubTotal)
{
    public bool ShowVariant => !string.IsNullOrWhiteSpace(VariantLabel) && VariantLabel != "Default";
}

// One order, for the confirmation page, "My orders" and /Manage/Orders
public class OrderView
{
    public Guid Id { get; init; }
    public string Number => OrderNumber.For(Id);
    public DateTime OrderDate { get; init; }
    public OrderStatus Status { get; init; }
    public PaymentStatus PaymentStatus { get; init; }
    public PaymentMethod PaymentMethod { get; init; }
    public DateTime? PaidAt { get; init; }
    public decimal Total { get; init; }
    public ShippingAddressDto Address { get; init; } = new(null, "", "", "");
    public List<OrderLineView> Lines { get; init; } = new();
    public int ItemCount => Lines.Sum(l => l.Quantity);

    // Who placed it (filled for /Manage only)
    public Guid UserId { get; init; }
    public string? CustomerName { get; init; }
    public string? CustomerEmail { get; init; }
    public string? CustomerPhone { get; init; }

    // Same rules as OrderService.CancelAsync: before shipping, and not when a card payment went through
    public bool CustomerCanCancel =>
        Status is OrderStatus.Pending or OrderStatus.Confirmed
        && !(PaymentMethod == PaymentMethod.Stripe && PaymentStatus is PaymentStatus.Paid or PaymentStatus.Processing);

    // A card order still waiting for its payment: the customer can open Stripe's page (again)
    public bool CanPayOnline =>
        PaymentMethod == PaymentMethod.Stripe && Status == OrderStatus.Pending && PaymentStatus == PaymentStatus.Pending;
}

// "#3F9C2A1B": the first 8 characters of the order id, easy to read out on the phone.
// The full id is still what links and the API use.
public static class OrderNumber
{
    public static string For(Guid id) => "#" + id.ToString("N")[..8].ToUpperInvariant();
}

// Words and colours for statuses, the same on every page
public static class OrderText
{
    public static string Status(OrderStatus s) => s switch
    {
        OrderStatus.Pending => "Pending",
        OrderStatus.Confirmed => "Confirmed",
        OrderStatus.Shipped => "Shipped",
        OrderStatus.Delivered => "Delivered",
        OrderStatus.Cancelled => "Cancelled",
        _ => s.ToString()
    };

    public static string Payment(PaymentStatus s) => s switch
    {
        PaymentStatus.Pending => "Not paid",
        PaymentStatus.Processing => "Processing",
        PaymentStatus.Paid => "Paid",
        PaymentStatus.Failed => "Failed",
        PaymentStatus.Refunded => "Refunded",
        PaymentStatus.Cancelled => "Cancelled",
        _ => s.ToString()
    };

    public static string Method(PaymentMethod m) => m == PaymentMethod.Stripe ? "Card" : "Cash on delivery";

    // CSS class of the little coloured label: status-ok (green), status-wait (amber), status-bad (red), status-info (grey)
    public static string StatusClass(OrderStatus s) => s switch
    {
        OrderStatus.Delivered => "status-ok",
        OrderStatus.Confirmed or OrderStatus.Shipped => "status-info",
        OrderStatus.Cancelled => "status-bad",
        _ => "status-wait"
    };

    public static string PaymentClass(PaymentStatus s) => s switch
    {
        PaymentStatus.Paid => "status-ok",
        PaymentStatus.Failed or PaymentStatus.Cancelled => "status-bad",
        PaymentStatus.Refunded => "status-info",
        _ => "status-wait"
    };

    // One sentence telling the customer where the order stands
    public static string ForCustomer(OrderView o) => (o.Status, o.PaymentMethod, o.PaymentStatus) switch
    {
        (OrderStatus.Cancelled, _, PaymentStatus.Refunded) => "This order was cancelled and refunded.",
        (OrderStatus.Cancelled, _, _) => "This order was cancelled.",
        (OrderStatus.Delivered, _, _) => "Delivered. Enjoy!",
        (OrderStatus.Shipped, PaymentMethod.Cash, _) => "On its way. Pay the courier on delivery.",
        (OrderStatus.Shipped, _, _) => "On its way.",
        (_, PaymentMethod.Stripe, PaymentStatus.Pending) => "Waiting for your card payment. The products are kept for you until the payment page expires.",
        (_, PaymentMethod.Stripe, PaymentStatus.Processing) => "Your payment is being processed.",
        (_, PaymentMethod.Stripe, PaymentStatus.Paid) => "Paid by card. We are preparing your order.",
        (_, PaymentMethod.Cash, _) => "We are preparing your order. You pay in cash on delivery.",
        _ => "We received your order."
    };
}
