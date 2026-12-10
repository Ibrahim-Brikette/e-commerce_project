using e_commerce.Exceptions;
using e_commerce.Models.Data;
using e_commerce.Models.DTOs;
using e_commerce.Models.Entities;
using e_commerce.Models.Entities.Enums;
using e_commerce.Repositories;
using Microsoft.EntityFrameworkCore;
namespace e_commerce.Services;

public class OrderService : IOrderService
{
    private readonly IOrderRepository _orders;
    private readonly ICartRepository _carts;
    private readonly IRepository<CartItem> _cartItems;
    private readonly IRepository<Adress> _addresses;
    private readonly AppDbContext _db;
    private readonly IStockNotifier _notifier;

    public OrderService(IOrderRepository orders, ICartRepository carts,
        IRepository<CartItem> cartItems, IRepository<Adress> addresses, AppDbContext db, IStockNotifier notifier)
    {
        _orders = orders;
        _carts = carts;
        _cartItems = cartItems;
        _addresses = addresses;
        _db = db;
        _notifier = notifier;
    }

    // Places an order from the cart in ONE database transaction:
    //   1. reduce the stock of every variant (fails if one does not have enough, counting the units
    //      other customers hold at checkout: see StockHoldService)
    //   2. create the order with a copy of the shipping address and of each product's name / variant / price
    //   3. empty the cart
    // If anything fails, nothing is saved and no stock is taken.
    // paymentMethod: Cash (paid on delivery) or Stripe (the customer then pays on Stripe's page, see PaymentService).
    public async Task<Order> CreateFromCartAsync(Guid userId, int addressId, PaymentMethod paymentMethod = PaymentMethod.Cash)
    {
        var cart = await _carts.GetByUserIdAsync(userId);
        if (cart is null || cart.CartItems.Count == 0)
            throw new BusinessRuleException("Your cart is empty.");

        var address = await _addresses.GetByIdAsync(addressId);
        if (address is null || address.UserId != userId)
            throw new NotFoundException("Address not found.");

        await using var transaction = await _db.Database.BeginTransactionAsync();

        var order = new Order
        {
            UserId = userId,
            AdressId = address.Id,
            ShippingStreet = address.Street,
            ShippingCity = address.City,
            ShippingPostalCode = address.PostalCode,
            ShippingCountry = address.Country,
            OrderDate = DateTime.UtcNow,
            Status = OrderStatus.Pending,
            PaymentStatus = PaymentStatus.Pending,
            PaymentMethod = paymentMethod
        };

        // Variants are always locked in the same order (by id), like StockHoldService, so two orders never block each other forever
        foreach (var item in cart.CartItems.OrderBy(i => i.ProductVariantId))
        {
            var variant = item.ProductVariant
                ?? throw new BusinessRuleException("A product in your cart no longer exists.");
            var product = variant.Product;
            if (!variant.IsActive || !product.IsActive)
                throw new BusinessRuleException($"{product.Name} ({variant.Label}) is no longer available.");

            // The variant's row is locked, then: "take N units only if at least N are left once other customers'
            // holds are counted". Two customers buying the last unit at the same time cannot both succeed.
            var quantity = item.Quantity;
            var stock = await OrderStock.LockAsync(_db, variant.Id) ?? 0;
            var heldByOthers = await OrderStock.HeldByOthersAsync(_db, variant.Id, userId);
            if (stock >= quantity && stock - heldByOthers < quantity)
                throw new BusinessRuleException($"Another customer is completing the purchase of {product.Name} ({variant.Label}). "
                    + $"If they don't buy it, it will be available again within {StockHoldService.HoldMinutes} minutes.");
            var updated = await _db.ProductVariants
                .Where(v => v.Id == variant.Id && v.Stock - heldByOthers >= quantity)
                .ExecuteUpdateAsync(s => s.SetProperty(v => v.Stock, v => v.Stock - quantity));
            if (updated == 0)
                throw new BusinessRuleException($"Not enough stock for {product.Name} ({variant.Label}).");

            // Price and names are copied now, so later changes don't alter this order
            order.OrderItems.Add(new OrderItem
            {
                ProductVariantId = variant.Id,
                ProductName = product.Name,
                VariantLabel = variant.Label,
                Quantity = quantity,
                UnitPrice = variant.Price ?? product.Price,   // a variant can have its own price
                SubTotal = (variant.Price ?? product.Price) * quantity
            });
        }

        order.TotalAmount = order.OrderItems.Sum(i => i.SubTotal);
        await _orders.AddAsync(order);

        foreach (var item in cart.CartItems.ToList())
            _cartItems.Delete(item);
        cart.UpdatedAt = DateTime.UtcNow;

        // My checkout holds end: the units are now taken for good by the order
        await _db.StockHolds.Where(h => h.UserId == userId).ExecuteDeleteAsync();

        await _orders.SaveAsync();
        await transaction.CommitAsync();
        await _notifier.NotifyAsync(order.OrderItems.Select(i => i.ProductVariantId));
        return order;
    }

    public async Task<Order?> GetOrderAsync(Guid userId, Guid orderId)
    {
        var order = await _orders.GetWithItemsAsync(orderId);
        return order is not null && order.UserId == userId ? order : null;
    }

    public Task<List<Order>> GetUserOrdersAsync(Guid userId) => _orders.GetByUserAsync(userId);

    // Customer cancelling their own order: allowed only before shipping. Stock goes back.
    // A card order that is already paid needs a refund, so the customer must ask the shop (staff can cancel it).
    public async Task<bool> CancelAsync(Guid userId, Guid orderId)
    {
        var order = await _orders.GetWithItemsAsync(orderId);
        if (order is null || order.UserId != userId) return false;

        if (order.Status is not (OrderStatus.Pending or OrderStatus.Confirmed))
            throw new BusinessRuleException("Only pending or confirmed orders can be cancelled.");
        if (order.PaymentMethod == PaymentMethod.Stripe && order.PaymentStatus is PaymentStatus.Paid or PaymentStatus.Processing)
            throw new BusinessRuleException("This order is already paid by card. Please contact the shop to cancel it and get a refund.");

        await using var transaction = await _db.Database.BeginTransactionAsync();
        MarkCancelled(order);
        await OrderStock.RestockAsync(_db, order);
        await _orders.SaveAsync();
        await transaction.CommitAsync();
        await _notifier.NotifyAsync(order.OrderItems.Select(i => i.ProductVariantId));   // back in stock, live
        return true;
    }

    // Orders list with filters, sorting and paging. searchAll=false limits it to the caller's own orders.
    public async Task<PagedResult<OrderListItemDto>> SearchAsync(OrderSearchQuery q, Guid currentUserId, bool searchAll)
    {
        var sort = string.IsNullOrWhiteSpace(q.Sort) ? OrderSorts.Newest : q.Sort.Trim().ToLowerInvariant();
        if (!OrderSorts.All.Contains(sort))
            throw new ArgumentException($"Unknown sort '{q.Sort}'. Use one of: {string.Join(", ", OrderSorts.All)}.");
        if (q.From.HasValue && q.To.HasValue && q.From > q.To)
            throw new ArgumentException("'from' cannot be after 'to'.");

        IQueryable<Order> orders = _db.Orders.AsNoTracking();

        if (!searchAll)
            orders = orders.Where(o => o.UserId == currentUserId);
        else
        {
            if (q.UserId.HasValue)
                orders = orders.Where(o => o.UserId == q.UserId.Value);
            if (!string.IsNullOrWhiteSpace(q.Customer))
            {
                var pattern = "%" + q.Customer.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
                orders = orders.Where(o => o.User != null &&
                    (EF.Functions.ILike(o.User.Email!, pattern, "\\") || EF.Functions.ILike(o.User.FullName, pattern, "\\")));
            }
        }

        if (q.Statuses is { Count: > 0 })
            orders = orders.Where(o => q.Statuses.Contains(o.Status));
        if (q.PaymentStatuses is { Count: > 0 })
            orders = orders.Where(o => q.PaymentStatuses.Contains(o.PaymentStatus));
        if (q.PaymentMethods is { Count: > 0 })
            orders = orders.Where(o => q.PaymentMethods.Contains(o.PaymentMethod));
        if (q.From.HasValue)
        {
            var from = DateTime.SpecifyKind(q.From.Value, DateTimeKind.Utc);
            orders = orders.Where(o => o.OrderDate >= from);
        }
        if (q.To.HasValue)
        {
            var to = DateTime.SpecifyKind(q.To.Value, DateTimeKind.Utc);
            orders = orders.Where(o => o.OrderDate <= to);
        }
        if (q.MinTotal.HasValue)
            orders = orders.Where(o => o.TotalAmount >= q.MinTotal.Value);
        if (q.MaxTotal.HasValue)
            orders = orders.Where(o => o.TotalAmount <= q.MaxTotal.Value);
        if (q.ProductId.HasValue)
            orders = orders.Where(o => o.OrderItems.Any(i => i.ProductVariant.ProductId == q.ProductId.Value));

        var totalCount = await orders.CountAsync();

        orders = sort switch
        {
            OrderSorts.Oldest => orders.OrderBy(o => o.OrderDate),
            OrderSorts.TotalDesc => orders.OrderByDescending(o => o.TotalAmount).ThenByDescending(o => o.OrderDate),
            OrderSorts.TotalAsc => orders.OrderBy(o => o.TotalAmount).ThenByDescending(o => o.OrderDate),
            _ => orders.OrderByDescending(o => o.OrderDate)
        };

        var page = Math.Max(1, q.Page);
        var pageSize = Math.Clamp(q.PageSize, 1, 100);
        var items = await orders
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(o => new OrderListItemDto(
                o.Id, o.OrderDate, o.Status, o.PaymentStatus, o.PaymentMethod, o.TotalAmount,
                o.OrderItems.Sum(i => i.Quantity),
                o.UserId,
                searchAll && o.User != null ? o.User.Email : null,
                searchAll && o.User != null ? o.User.FullName : null,
                o.ShippingCity))
            .ToListAsync();

        return new PagedResult<OrderListItemDto>(items, page, pageSize, totalCount);
    }

    public Task<Order?> GetOrderForAdminAsync(Guid orderId) => _orders.GetWithItemsAsync(orderId);

    public async Task<bool> UpdateStatusAsync(Guid orderId, OrderStatus newStatus)
    {
        var order = await _orders.GetWithItemsAsync(orderId);
        if (order is null) return false;

        if (!IsValidTransition(order.Status, newStatus))
            throw new BusinessRuleException($"Cannot change status from {order.Status} to {newStatus}.");

        await using var transaction = await _db.Database.BeginTransactionAsync();
        if (newStatus == OrderStatus.Cancelled)
        {
            // A paid card order keeps PaymentStatus = Paid: refund it in the Stripe Dashboard, then set Refunded
            MarkCancelled(order);
            await OrderStock.RestockAsync(_db, order);
        }
        else
        {
            order.Status = newStatus;
        }
        await _orders.SaveAsync();
        await transaction.CommitAsync();
        if (newStatus == OrderStatus.Cancelled)
            await _notifier.NotifyAsync(order.OrderItems.Select(i => i.ProductVariantId));   // back in stock, live
        return true;
    }

    public async Task<bool> UpdatePaymentStatusAsync(Guid orderId, PaymentStatus newStatus)
    {
        var order = await _orders.GetByIdAsync(orderId);
        if (order is null) return false;

        if (order.Status == OrderStatus.Cancelled && newStatus is PaymentStatus.Paid or PaymentStatus.Processing)
            throw new BusinessRuleException("A cancelled order cannot be marked as paid or processing.");

        // Card payments are recorded by Stripe only. Staff may still mark one Refunded
        // (after refunding it in the Stripe Dashboard) or Failed.
        if (order.PaymentMethod == PaymentMethod.Stripe && newStatus is not (PaymentStatus.Refunded or PaymentStatus.Failed))
            throw new BusinessRuleException("Card payments are updated by Stripe. Staff can only mark a card payment Refunded or Failed.");

        order.PaymentStatus = newStatus;
        if (newStatus == PaymentStatus.Paid)
            order.PaidAt ??= DateTime.UtcNow;
        await _orders.SaveAsync();
        return true;
    }

    // Cancels the order; a payment that never happened is cancelled too (stock is restocked by the caller)
    private static void MarkCancelled(Order order)
    {
        order.Status = OrderStatus.Cancelled;
        if (order.PaymentStatus == PaymentStatus.Pending)
            order.PaymentStatus = PaymentStatus.Cancelled;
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
