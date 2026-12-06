using System.ComponentModel.DataAnnotations;
using e_commerce.Models.Entities.Enums;

namespace e_commerce.Models.DTOs;

// ---------- Requests ----------

// The variant is the exact size / colour (for products without sizes: their "Default" variant)
public record AddCartItemRequest([Required] Guid ProductVariantId, [Range(1, 99)] int Quantity);
public record UpdateQuantityRequest([Range(0, 99)] int Quantity); // 0 removes the line
// paymentMethod: "Cash" (default) or "Stripe" (card, pay on Stripe's page right after)
public record CreateOrderRequest([Required] int AddressId, PaymentMethod PaymentMethod = PaymentMethod.Cash);
public record AddWishItemRequest([Required] Guid ProductId);
public record AddressRequest(
    string? Street,
    [Required, MaxLength(100)] string City,
    [Required, MaxLength(20)] string PostalCode,
    [Required, MaxLength(100)] string Country,
    bool IsDefault);

// ---------- Responses ----------

public record CartItemDto(
    Guid Id,
    Guid ProductId,
    Guid ProductVariantId,
    string ProductName,
    string VariantLabel,
    decimal UnitPrice,
    int Quantity,
    decimal LineTotal,
    int AvailableStock);
public record CartDto(Guid Id, DateTime UpdatedAt, List<CartItemDto> Items, int ItemCount, decimal Total);

public record WishItemDto(Guid ProductId, string? ProductName, decimal? ProductPrice, DateTime AddedAt);
public record WishListDto(Guid Id, DateTime CreatedAt, List<WishItemDto> Items);

public record ShippingAddressDto(string? Street, string City, string PostalCode, string Country);
public record OrderItemDto(
    Guid ProductVariantId,
    Guid? ProductId,
    string ProductName,
    string VariantLabel,
    int Quantity,
    decimal UnitPrice,
    decimal SubTotal);
// Id is also the order number shown to the customer
public record OrderDto(
    Guid Id,
    DateTime OrderDate,
    OrderStatus Status,
    PaymentStatus PaymentStatus,
    PaymentMethod PaymentMethod,
    DateTime? PaidAt,
    decimal TotalAmount,
    ShippingAddressDto ShippingAddress,
    List<OrderItemDto> Items,
    // Only in the answer of POST /api/orders for a Stripe order: open it to pay. Null otherwise.
    string? CheckoutUrl = null);
public record OrderSummaryDto(Guid Id, DateTime OrderDate, OrderStatus Status, PaymentStatus PaymentStatus, PaymentMethod PaymentMethod, decimal TotalAmount);

public record AddressDto(int Id, string? Street, string City, string PostalCode, string Country, bool IsDefault);
