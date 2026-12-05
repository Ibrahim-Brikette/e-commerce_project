using e_commerce.Models.DTOs;
using e_commerce.Models.Entities;
using e_commerce.Services;
using Microsoft.AspNetCore.Mvc;
namespace e_commerce.Controllers;

[Route("api/wishlist")]
public class WishListController : UserApiController
{
	private readonly IWishListService _wishList;
	public WishListController(IWishListService wishList) => _wishList = wishList;

	[HttpGet]
	public async Task<ActionResult<WishListDto>> Get() => Map(await _wishList.GetWishListAsync(UserId));

	[HttpPost]
	public async Task<ActionResult<WishListDto>> Add(AddWishItemRequest req)
	{
		try { return Map(await _wishList.AddProductAsync(UserId, req.ProductId)); }
		catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
	}

	[HttpDelete("{productId:guid}")]
	public async Task<IActionResult> Remove(Guid productId) =>
		await _wishList.RemoveProductAsync(UserId, productId) ? NoContent() : NotFound();

	private static WishListDto Map(WhishList w) => new(
		w.Id, w.CreatedAt,
		w.Products.Select(i => new WishItemDto(
			i.ProductId, i.Product?.Name, i.Product?.Price, i.AddedAt)).ToList());
}