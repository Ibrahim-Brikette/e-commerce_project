using e_commerce.Models.DTOs;
using e_commerce.Models.Entities;
using e_commerce.Services;
using Microsoft.AspNetCore.Mvc;
namespace e_commerce.Controllers;

[Route("api/cart")]
public class CartController : UserApiController
{
    private readonly ICartService _cart;
    public CartController(ICartService cart) => _cart = cart;

    [HttpGet]
    public async Task<ActionResult<CartDto>> Get() => Map(await _cart.GetCartAsync(UserId));

    [HttpPost("items")]
    public async Task<ActionResult<CartDto>> AddItem(AddCartItemRequest req)
    {
        try { return Map(await _cart.AddItemAsync(UserId, req.ProductId, req.Quantity)); }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpPut("items/{itemId:guid}")]
    public async Task<IActionResult> UpdateQuantity(Guid itemId, UpdateQuantityRequest req) =>
        await _cart.UpdateQuantityAsync(UserId, itemId, req.Quantity) ? NoContent() : NotFound();

    [HttpDelete("items/{itemId:guid}")]
    public async Task<IActionResult> RemoveItem(Guid itemId) =>
        await _cart.RemoveItemAsync(UserId, itemId) ? NoContent() : NotFound();

    [HttpDelete]
    public async Task<IActionResult> Clear()
    {
        await _cart.ClearAsync(UserId);
        return NoContent();
    }

    private static CartDto Map(Cart c)
    {
        var items = c.CartItems.Select(i => new CartItemDto(
            i.Id, i.ProductId, i.Product?.Name,
            i.Product?.Price ?? 0, i.Quantity,
            (i.Product?.Price ?? 0) * i.Quantity)).ToList();

        return new CartDto(c.Id, c.UpdatedAt, items, items.Sum(i => i.LineTotal));
    }
}