using e_commerce.Services;
using Microsoft.AspNetCore.Mvc;

namespace e_commerce.ViewComponents;

// The cart icon of the header with the number of items, on every page:
// @await Component.InvokeAsync("CartCount") in _Layout.cshtml
public class CartCountViewComponent : ViewComponent
{
    private readonly IShopCartService _cart;
    public CartCountViewComponent(IShopCartService cart) => _cart = cart;

    public async Task<IViewComponentResult> InvokeAsync() => View(await _cart.CountAsync());
}
