using e_commerce.Exceptions;
using e_commerce.Infrastructure;
using e_commerce.Models.DTOs;
using e_commerce.Models.DTOs.Auth;
using e_commerce.Models.Entities;
using e_commerce.Models.Entities.Enums;
using e_commerce.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace e_commerce.Controllers;

/// <summary>
/// Orders (login required). Customers place, list, view and cancel their own orders.
/// Staff use the same endpoints with permissions, not a role:
///   Orders.ViewAll       see everyone's orders (scope=all) and open any order
///   Orders.UpdateStatus  change an order's status, cancel any order
///   Orders.UpdatePayment change an order's payment status
/// The order id is also the order number shown to the customer.
/// </summary>
[Route("api/orders")]
public class OrdersController : UserApiController
{
    private readonly IOrderService _orders;
    public OrdersController(IOrderService orders) => _orders = orders;

    /// <summary>
    /// POST /api/orders: place an order from my cart. Body: { "addressId": 1 } (one of my addresses).
    /// In one transaction: stock is reduced, the shipping address, product names and prices are copied, the cart is emptied.
    /// 409 when the cart is empty or a product does not have enough stock. Returns 201 with the order.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> Create(CreateOrderRequest req)
    {
        var created = await _orders.CreateFromCartAsync(UserId, req.AddressId);
        var order = await _orders.GetOrderAsync(UserId, created.Id);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, Map(order!));
    }

    /// <summary>
    /// GET /api/orders: orders with filters, sorting and paging.
    /// scope=mine (default): my orders. scope=all: everyone's, needs Orders.ViewAll.
    /// Filters: statuses, paymentStatuses (repeat the key for several), from, to (dates), minTotal, maxTotal, productId,
    /// and with scope=all also customer (part of email or name) and userId.
    /// sort: newest (default) | oldest | total_desc | total_asc. page, pageSize (max 100).
    /// Example: /api/orders?scope=all&amp;statuses=Pending&amp;statuses=Confirmed&amp;from=2026-12-01&amp;sort=total_desc
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<PagedResult<OrderListItemDto>>> Search([FromQuery] OrderSearchQuery query)
    {
        var all = string.Equals(query.Scope, "all", StringComparison.OrdinalIgnoreCase);
        if (!all && !string.IsNullOrWhiteSpace(query.Scope) && !string.Equals(query.Scope, "mine", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("scope must be 'mine' or 'all'.");
        if (all && !User.HasPermission(Permissions.Orders.ViewAll))
            throw new ForbiddenException("Seeing all orders needs the Orders.ViewAll permission.");

        return await _orders.SearchAsync(query, UserId, all);
    }

    /// <summary>GET /api/orders/filter-options: values for the order filter dropdowns (statuses, payment statuses, sorts) and whether I may use scope=all.</summary>
    [HttpGet("filter-options")]
    public OrderFilterOptionsDto FilterOptions() => new(
        Enum.GetValues<OrderStatus>().Select(s => new FilterOptionDto(s.ToString(), s.ToString(), 0)).ToList(),
        Enum.GetValues<PaymentStatus>().Select(s => new FilterOptionDto(s.ToString(), s.ToString(), 0)).ToList(),
        new List<FilterOptionDto>
        {
            new(OrderSorts.Newest, "Newest first", 0),
            new(OrderSorts.Oldest, "Oldest first", 0),
            new(OrderSorts.TotalDesc, "Total: high to low", 0),
            new(OrderSorts.TotalAsc, "Total: low to high", 0)
        },
        User.HasPermission(Permissions.Orders.ViewAll));

    /// <summary>GET /api/orders/{id}: one order with its lines and shipping address. Mine, or any order with Orders.ViewAll. 404 otherwise.</summary>
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<OrderDto>> GetById(Guid id)
    {
        var order = User.HasPermission(Permissions.Orders.ViewAll)
            ? await _orders.GetOrderForAdminAsync(id)
            : await _orders.GetOrderAsync(UserId, id);
        return order is null ? NotFound() : Map(order);
    }

    /// <summary>
    /// POST /api/orders/{id}/cancel: cancel an order that is not shipped yet (Pending or Confirmed); its stock goes back.
    /// My own orders, or any order with Orders.UpdateStatus. 409 if already shipped.
    /// </summary>
    [HttpPost("{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id)
    {
        if (await _orders.CancelAsync(UserId, id)) return NoContent();
        if (User.HasPermission(Permissions.Orders.UpdateStatus) && await _orders.UpdateStatusAsync(id, OrderStatus.Cancelled))
            return NoContent();
        return NotFound();
    }

    /// <summary>
    /// PUT /api/orders/{id}/status: move an order forward. Body: { "status": "Confirmed" }. Permission: Orders.UpdateStatus.
    /// Allowed: Pending to Confirmed to Shipped to Delivered, and Pending/Confirmed to Cancelled (stock goes back). 409 otherwise.
    /// </summary>
    [HttpPut("{id:guid}/status")]
    [Authorize(Policy = Permissions.Orders.UpdateStatus)]
    public async Task<IActionResult> UpdateStatus(Guid id, UpdateOrderStatusRequest req) =>
        await _orders.UpdateStatusAsync(id, req.Status) ? NoContent() : NotFound();

    /// <summary>
    /// PUT /api/orders/{id}/payment-status: record a payment change. Body: { "paymentStatus": "Paid" }. Permission: Orders.UpdatePayment.
    /// Values: Pending, Processing, Paid, Failed, Refunded, Cancelled. A cancelled order cannot become Paid or Processing.
    /// </summary>
    [HttpPut("{id:guid}/payment-status")]
    [Authorize(Policy = Permissions.Orders.UpdatePayment)]
    public async Task<IActionResult> UpdatePaymentStatus(Guid id, UpdatePaymentStatusRequest req) =>
        await _orders.UpdatePaymentStatusAsync(id, req.PaymentStatus) ? NoContent() : NotFound();

    private static OrderDto Map(Order o) => new(
        o.Id, o.OrderDate, o.Status, o.PaymentStatus, o.TotalAmount,
        new ShippingAddressDto(o.ShippingStreet, o.ShippingCity, o.ShippingPostalCode, o.ShippingCountry),
        o.OrderItems.Select(i => new OrderItemDto(
            i.ProductVariantId, i.ProductVariant?.ProductId, i.ProductName, i.VariantLabel,
            i.Quantity, i.UnitPrice, i.SubTotal)).ToList());
}
