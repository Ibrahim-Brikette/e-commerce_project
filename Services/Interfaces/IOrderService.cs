using e_commerce.Models.DTOs;
using e_commerce.Models.Entities;
using e_commerce.Models.Entities.Enums;
namespace e_commerce.Services;

public interface IOrderService
{
    Task<Order> CreateFromCartAsync(Guid userId, int addressId, PaymentMethod paymentMethod = PaymentMethod.Cash);
    Task<Order?> GetOrderAsync(Guid userId, Guid orderId);
    Task<List<Order>> GetUserOrdersAsync(Guid userId);
    Task<bool> CancelAsync(Guid userId, Guid orderId);

    // scope "mine" = the caller's orders; "all" = everyone's (caller must have Orders.ViewAll, checked by the controller)
    Task<PagedResult<OrderListItemDto>> SearchAsync(OrderSearchQuery query, Guid currentUserId, bool searchAll);

    // admin side
    Task<Order?> GetOrderForAdminAsync(Guid orderId);
    Task<bool> UpdateStatusAsync(Guid orderId, OrderStatus newStatus);
    Task<bool> UpdatePaymentStatusAsync(Guid orderId, PaymentStatus newStatus);
}