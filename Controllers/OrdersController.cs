using e_commerce.Models.DTOs;
using e_commerce.Models.Entities;
using e_commerce.Services;
using Microsoft.AspNetCore.Mvc;
namespace e_commerce.Controllers;

[Route("api/orders")]
public class OrdersController : UserApiController
{
    private readonly IOrderService _orders;
    public OrdersController(IOrderService orders) => _orders = orders;

    [HttpPost]
    public async Task<IActionResult> Create(CreateOrderRequest req)
    {
        try
        {
            var created = await _orders.CreateFromCartAsync(UserId, req.AddressId);
            // reload so product names are included
            var order = await _orders.GetOrderAsync(UserId, created.Id);
            return CreatedAtAction(nameof(GetById), new { id = created.Id }, Map(order!));
        }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpGet]
    public async Task<ActionResult<List<OrderSummaryDto>>> List() =>
        (await _orders.GetUserOrdersAsync(UserId))
            .Select(o => new OrderSummaryDto(o.Id, o.OrderDate, o.Status.ToString(),
                                             o.PaymentStatus.ToString(), o.TotalAmount))
            .ToList();

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<OrderDto>> GetById(Guid id)
    {
        var order = await _orders.GetOrderAsync(UserId, id);
        return order is null ? NotFound() : Map(order);
    }

    [HttpPost("{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id)
    {
        try { return await _orders.CancelAsync(UserId, id) ? NoContent() : NotFound(); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    private static OrderDto Map(Order o) => new(
        o.Id, o.OrderDate, o.Status.ToString(), o.PaymentStatus.ToString(),
        o.TotalAmount, o.AdressId,
        o.OrderItems.Select(i => new OrderItemDto(
            i.ProductId, i.Product?.Name, i.Quantity, i.UnitPrice, i.SubTotal)).ToList());
}