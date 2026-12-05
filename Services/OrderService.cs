using e_commerce.Models.Entities;
using e_commerce.Models.Entities.Enums;
using e_commerce.Repositories;
namespace e_commerce.Services;

public class OrderService : IOrderService
{
    private readonly IOrderRepository _orders;
    private readonly ICartRepository _carts;
    private readonly IRepository<CartItem> _cartItems;
    private readonly IRepository<Adress> _addresses;

    public OrderService(IOrderRepository orders, ICartRepository carts,
        IRepository<CartItem> cartItems, IRepository<Adress> addresses)
    {
        _orders = orders;
        _carts = carts;
        _cartItems = cartItems;
        _addresses = addresses;
    }

    public async Task<Order> CreateFromCartAsync(Guid userId, int addressId)
    {
        var cart = await _carts.GetByUserIdAsync(userId);
        if (cart is null || cart.CartItems.Count == 0)
            throw new InvalidOperationException("Your cart is empty.");

        var address = await _addresses.GetByIdAsync(addressId);
        if (address is null || address.UserId != userId)
            throw new ArgumentException("Address not found.");

        var order = new Order
        {
            UserId = userId,
            AdressId = addressId,
            OrderDate = DateTime.UtcNow,
            Status = OrderStatus.Pending,
            PaymentStatus = PaymentStatus.Pending
        };

        foreach (var item in cart.CartItems)
        {
            if (item.Product is null)
                throw new InvalidOperationException("A product in your cart no longer exists.");

            // price is copied now, so later price changes don't alter old orders
            order.OrderItems.Add(new OrderItem
            {
                ProductId = item.ProductId,
                Quantity = item.Quantity,
                UnitPrice = item.Product.Price,
                SubTotal = item.Product.Price * item.Quantity
            });
        }

        order.TotalAmount = order.OrderItems.Sum(i => i.SubTotal ?? 0);

        await _orders.AddAsync(order);

        // empty the cart in the same save: order and cart clearing succeed or fail together
        foreach (var item in cart.CartItems.ToList())
            _cartItems.Delete(item);
        cart.UpdatedAt = DateTime.UtcNow;

        await _orders.SaveAsync();
        return order;
    }

    public async Task<Order?> GetOrderAsync(Guid userId, Guid orderId)
    {
        var order = await _orders.GetWithItemsAsync(orderId);
        return order is not null && order.UserId == userId ? order : null;
    }

    public Task<List<Order>> GetUserOrdersAsync(Guid userId) => _orders.GetByUserAsync(userId);

    public async Task<bool> CancelAsync(Guid userId, Guid orderId)
    {
        var order = await _orders.GetByIdAsync(orderId);
        if (order is null || order.UserId != userId) return false;

        if (order.Status is not (OrderStatus.Pending or OrderStatus.Confirmed))
            throw new InvalidOperationException("Only pending or confirmed orders can be cancelled.");

        order.Status = OrderStatus.Cancelled;
        await _orders.SaveAsync();
        return true;
    }

    public Task<Order?> GetOrderForAdminAsync(Guid orderId) => _orders.GetWithItemsAsync(orderId);

    public async Task<bool> UpdateStatusAsync(Guid orderId, OrderStatus newStatus)
    {
        var order = await _orders.GetByIdAsync(orderId);
        if (order is null) return false;

        if (!IsValidTransition(order.Status, newStatus))
            throw new InvalidOperationException($"Cannot change status from {order.Status} to {newStatus}.");

        order.Status = newStatus;
        await _orders.SaveAsync();
        return true;
    }

    public async Task<bool> UpdatePaymentStatusAsync(Guid orderId, PaymentStatus newStatus)
    {
        var order = await _orders.GetByIdAsync(orderId);
        if (order is null) return false;

        order.PaymentStatus = newStatus;
        await _orders.SaveAsync();
        return true;
    }

    // Pending -> Confirmed -> Shipped -> Delivered, and Cancelled only before shipping
    private static bool IsValidTransition(OrderStatus from, OrderStatus to) => (from, to) switch
    {
        (OrderStatus.Pending, OrderStatus.Confirmed) => true,
        (OrderStatus.Confirmed, OrderStatus.Shipped) => true,
        (OrderStatus.Shipped, OrderStatus.Delivered) => true,
        (OrderStatus.Pending, OrderStatus.Cancelled) => true,
        (OrderStatus.Confirmed, OrderStatus.Cancelled) => true,
        _ => false
    };
}