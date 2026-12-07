using e_commerce.Exceptions;
using e_commerce.Infrastructure;
using e_commerce.Services;
using Microsoft.AspNetCore.Mvc;

namespace e_commerce.Controllers;

/// <summary>
/// The cart PAGE: /cart. Works without an account (cart kept in a protected cookie) and with one
/// (cart in the database, the same as /api/cart). Named "Basket" because the API already has a CartController.
/// All changes go through ShopCartService, which applies the same rules as CartService (on sale, enough stock).
/// </summary>
[AutoValidateAntiforgeryToken]
public class BasketController : Controller
{
    private readonly IShopCartService _cart;

    public BasketController(IShopCartService cart) => _cart = cart;

    /// <summary>GET /cart: lines, warnings (stock dropped, no longer sold), total, checkout button.</summary>
    [HttpGet("/cart")]
    public async Task<IActionResult> Index() => View(await _cart.GetAsync());

    /// <summary>POST /cart/add (variantId, quantity, returnUrl): from the product page. Goes back with "Added to cart".</summary>
    [HttpPost("/cart/add")]
    public async Task<IActionResult> Add(Guid variantId, int quantity = 1, string? returnUrl = null)
    {
        if (variantId == Guid.Empty)
            SiteFlash.Error(TempData, "Choose a size or option first.");
        else if (await TryAsync(() => _cart.AddAsync(variantId, Math.Max(1, quantity))))
            SiteFlash.Success(TempData, "Added to your cart.", Url.Action(nameof(Index)), "View cart");
        return Back(returnUrl);
    }

    /// <summary>POST /cart/update (variantId, quantity): changes a quantity (0 removes the line).</summary>
    [HttpPost("/cart/update")]
    public async Task<IActionResult> Update(Guid variantId, int quantity)
    {
        await TryAsync(() => _cart.UpdateAsync(variantId, Math.Max(0, quantity)));
        return RedirectToAction(nameof(Index));
    }

    /// <summary>POST /cart/remove (variantId): removes a line.</summary>
    [HttpPost("/cart/remove")]
    public async Task<IActionResult> Remove(Guid variantId)
    {
        await TryAsync(() => _cart.RemoveAsync(variantId));
        return RedirectToAction(nameof(Index));
    }

    // Rule errors (out of stock, not sold any more) become a red message instead of an error page
    private async Task<bool> TryAsync(Func<Task> action)
    {
        try
        {
            await action();
            return true;
        }
        catch (Exception ex) when (ex is BusinessRuleException or NotFoundException or ArgumentException)
        {
            SiteFlash.Error(TempData, ex.Message);
            return false;
        }
    }

    private IActionResult Back(string? returnUrl) =>
        !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction(nameof(Index));
}
