namespace e_commerce.Models.DTOs;

// requests
public record AddCartItemRequest(Guid ProductId, int Quantity);
public record UpdateQuantityRequest(int Quantity);
public record CreateOrderRequest(int AddressId);
public record AddWishItemRequest(Guid ProductId);
public record AddressRequest(string? Street, string City, string PostalCode, string Country, bool IsDefault);
public record OrderSummaryDto(Guid Id, DateTime OrderDate, string Status, string PaymentStatus, decimal TotalAmount);
public record WishItemDto(Guid ProductId, string? ProductName, decimal? ProductPrice, DateTime AddedAt);
public record WishListDto(Guid Id, DateTime CreatedAt, List<WishItemDto> Items);

// responses
public record CartItemDto(Guid Id, Guid ProductId, string? ProductName, decimal UnitPrice, int Quantity, decimal LineTotal);
public record CartDto(Guid Id, DateTime UpdatedAt, List<CartItemDto> Items, decimal Total);

public record OrderItemDto(Guid ProductId, string? ProductName, int Quantity, decimal UnitPrice, decimal? SubTotal);
public record OrderDto(Guid Id, DateTime OrderDate, string Status, string PaymentStatus,
                       decimal TotalAmount, int AddressId, List<OrderItemDto> Items);

public record AddressDto(int Id, string? Street, string City, string PostalCode, string Country, bool IsDefault);
public record ProductDto(Guid Id, string Name, string? Description, decimal Price,
                         string? ImageUrl, string Gender, string? Brand, string? Category);