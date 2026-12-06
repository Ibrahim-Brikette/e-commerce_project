using e_commerce.Models.DTOs;
using e_commerce.Models.Entities;
using e_commerce.Services;
using Microsoft.AspNetCore.Mvc;
namespace e_commerce.Controllers;

[Route("api/wishlist")]
/// <summary>
/// The logged-in user's wishlist (login required). It holds products, not sizes or colours.
/// </summary>
public class WishListController : UserApiController
{
	private readonly IWishListService _wishList;
	public WishListController(IWishListService wishList) => _wishList = wishList;

	/// <summary>
	/// GET /api/wishlist: my wishlist (created empty on first use).
	/// </summary>
	[HttpGet]
	public async Task<ActionResult<WishListDto>> Get() => Map(await _wishList.GetWishListAsync(UserId));

	/// <summary>
	/// POST /api/wishlist: add a product. Body: { "productId": "..." }. Adding it twice changes nothing.
	/// </summary>
	[HttpPost]
	public async Task<ActionResult<WishListDto>> Add(AddWishItemRequest req)
	{
		// An unknown product (ArgumentException) becomes a 400 JSON error through ApiExceptionHandler
		return Map(await _wishList.AddProductAsync(UserId, req.ProductId));
	}

	/// <summary>
	/// DELETE /api/wishlist/{productId}: remove a product from my wishlist.
	/// </summary>
	[HttpDelete("{productId:guid}")]
	public async Task<IActionResult> Remove(Guid productId) =>
		await _wishList.RemoveProductAsync(UserId, productId) ? NoContent() : NotFound();

	private static WishListDto Map(WhishList w) => new(
		w.Id, w.CreatedAt,
		w.Products.Select(i => new WishItemDto(
			i.ProductId, i.Product?.Name, i.Product?.Price, i.AddedAt)).ToList());
}