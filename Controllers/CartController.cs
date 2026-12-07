using e_commerce.Models.DTOs;
using e_commerce.Models.Entities;
using e_commerce.Services;
using Microsoft.AspNetCore.Mvc;
namespace e_commerce.Controllers;

/// <summary>
/// The logged-in user's cart (login required). Lines point to a variant (exact size / colour).
/// Stock is checked when adding or changing quantities and only taken when the order is placed.
/// Errors (not found, out of stock...) become JSON error responses through ApiExceptionHandler.
/// </summary>
[Route("api/cart")]
public class CartController : UserApiController
{
    private readonly ICartService _cart;
    public CartController(ICartService cart) => _cart = cart;

    /// <summary>
    /// GET /api/cart: my cart (created empty on first use), with each line's variant, price, line total and available stock.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<CartDto>> Get() => Map(await _cart.GetCartAsync(UserId));

    /// <summary>
    /// POST /api/cart/items: add a variant (exact size/colour) to my cart. Body: { "productVariantId": "...", "quantity": 2 }.
    /// Adding the same variant again increases its quantity. 409 when there is not enough stock or the product is not on sale.
    /// </summary>
    [HttpPost("items")]
    public async Task<ActionResult<CartDto>> AddItem(AddCartItemRequest req) =>
        Map(await _cart.AddItemAsync(UserId, req.ProductVariantId, req.Quantity));

    /// <summary>
    /// PUT /api/cart/items/{itemId}: change a line's quantity. Body: { "quantity": 3 } (0 removes the line). 409 if above the stock.
    /// </summary>
    [HttpPut("items/{itemId:guid}")]
    public async Task<IActionResult> UpdateQuantity(Guid itemId, UpdateQuantityRequest req) =>
        await _cart.UpdateQuantityAsync(UserId, itemId, req.Quantity) ? NoContent() : NotFound();

    /// <summary>
    /// DELETE /api/cart/items/{itemId}: remove a line.
    /// </summary>
    [HttpDelete("items/{itemId:guid}")]
    public async Task<IActionResult> RemoveItem(Guid itemId) =>
        await _cart.RemoveItemAsync(UserId, itemId) ? NoContent() : NotFound();

    /// <summary>
    /// DELETE /api/cart: empty my cart.
    /// </summary>
    [HttpDelete]
    public async Task<IActionResult> Clear()
    {
        await _cart.ClearAsync(UserId);
        return NoContent();
    }

    private static CartDto Map(Cart c)
    {
        var items = c.CartItems
            .Where(i => i.ProductVariant is not null)
            .Select(i =>
            {
                var v = i.ProductVariant!;
                return new CartItemDto(
                    i.Id, v.ProductId, v.Id, v.Product.Name, v.Label,
                    v.Price ?? v.Product.Price, i.Quantity, (v.Price ?? v.Product.Price) * i.Quantity, v.Stock);
            })
            .ToList();

        return new CartDto(c.Id, c.UpdatedAt, items, items.Sum(i => i.Quantity), items.Sum(i => i.LineTotal));
    }
}
