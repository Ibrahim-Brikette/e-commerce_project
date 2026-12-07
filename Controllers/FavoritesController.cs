using e_commerce.Infrastructure;
using e_commerce.Models.DTOs;
using e_commerce.Models.ViewModels.Shop;
using e_commerce.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace e_commerce.Controllers;

/// <summary>
/// The wishlist PAGES (login required): /account/wishlist, and the ♡ buttons.
/// Named "Favorites" because the API already has a WishListController. Uses the same WishListService as /api/wishlist.
/// A visitor who clicks ♡ is sent to Login and comes back to /wishlist/add/{id}, which adds the product.
/// </summary>
[Authorize]
public class FavoritesController : Controller
{
    private readonly IWishListService _wishlist;
    private readonly ICatalogService _catalog;

    public FavoritesController(IWishListService wishlist, ICatalogService catalog)
    {
        _wishlist = wishlist;
        _catalog = catalog;
    }

    private Guid UserId => User.GetUserId() ?? throw new UnauthorizedAccessException();

    /// <summary>GET /account/wishlist: the saved products (only those still on sale are shown as cards).</summary>
    [HttpGet("/account/wishlist")]
    public async Task<IActionResult> Index()
    {
        var ids = await _wishlist.GetProductIdsAsync(UserId);
        var products = ids.Count == 0
            ? new List<ProductListItemDto>()
            : (await _catalog.SearchAsync(new ProductSearchQuery { Ids = ids.ToList(), Sort = ProductSorts.Name, PageSize = 48 }, false)).Items.ToList();
        return View(products.Select(p => new ProductCardViewModel(p, true, ShowRemoveFromWishlist: true)).ToList());
    }

    /// <summary>
    /// GET /wishlist/add/{productId}?returnUrl=: used after Login by a visitor who clicked ♡.
    /// Adds the product (nothing happens if it is already there) and goes back.
    /// </summary>
    [HttpGet("/wishlist/add/{productId:guid}")]
    public async Task<IActionResult> AddAfterLogin(Guid productId, string? returnUrl = null)
    {
        await AddAsync(productId);
        return Back(returnUrl);
    }

    /// <summary>POST /wishlist/toggle/{productId}?returnUrl=: ♡ adds the product, or removes it when it is already saved.</summary>
    [HttpPost("/wishlist/toggle/{productId:guid}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Toggle(Guid productId, string? returnUrl = null)
    {
        if (await _wishlist.ContainsAsync(UserId, productId))
        {
            await _wishlist.RemoveProductAsync(UserId, productId);
            SiteFlash.Success(TempData, "Removed from your wishlist.");
        }
        else
        {
            await AddAsync(productId);
        }
        return Back(returnUrl);
    }

    private async Task AddAsync(Guid productId)
    {
        try
        {
            await _wishlist.AddProductAsync(UserId, productId);
            SiteFlash.Success(TempData, "Saved to your wishlist.", "/account/wishlist", "View wishlist");
        }
        catch (ArgumentException ex)
        {
            SiteFlash.Error(TempData, ex.Message);
        }
    }

    private IActionResult Back(string? returnUrl) =>
        !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction(nameof(Index));
}
