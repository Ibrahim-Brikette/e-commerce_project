using e_commerce.Infrastructure;
using e_commerce.Models;
using e_commerce.Models.DTOs;
using e_commerce.Models.ViewModels.Shop;
using e_commerce.Services;
using Microsoft.AspNetCore.Mvc;

namespace e_commerce.Controllers
{
    /// <summary>
    /// The home page (new arrivals, most popular, categories) and the information pages: /help, /terms, /privacy.
    /// Open to everyone. Reads the catalogue with CatalogService, like GET /api/products.
    /// </summary>
    public class HomeController : Controller
    {
        private readonly ICatalogService _catalog;
        private readonly IWishListService _wishlist;

        public HomeController(ICatalogService catalog, IWishListService wishlist)
        {
            _catalog = catalog;
            _wishlist = wishlist;
        }

        /// <summary>GET /: banner, 8 newest products, 8 best sellers, category tiles.</summary>
        public async Task<IActionResult> Index()
        {
            var newest = await _catalog.SearchAsync(new ProductSearchQuery { Sort = ProductSorts.Newest, PageSize = 8 }, false);
            var popular = await _catalog.SearchAsync(new ProductSearchQuery { Sort = ProductSorts.Popular, PageSize = 8 }, false);
            var categories = (await _catalog.GetCategoriesAsync()).Where(c => c.ProductCount > 0).ToList();

            return View(new HomeViewModel
            {
                NewArrivals = newest.Items.ToList(),
                // Only show "most popular" once something has been sold
                Popular = popular.Items.Any(p => p.UnitsSold > 0) ? popular.Items.ToList() : new List<ProductListItemDto>(),
                Categories = categories,
                Wishlist = User.GetUserId() is Guid userId ? await _wishlist.GetProductIdsAsync(userId) : new HashSet<Guid>()
            });
        }

        /// <summary>GET /help: delivery, payment, cancelling, returns, account questions.</summary>
        [HttpGet("/help")]
        public IActionResult Help() => View();

        /// <summary>GET /terms: terms of sale (linked from the register form and the checkout).</summary>
        [HttpGet("/terms")]
        public IActionResult Terms() => View();

        /// <summary>GET /privacy: what personal data is kept and why, cookies, payments.</summary>
        [HttpGet("/privacy")]
        public IActionResult Privacy() => View();

        // Old error page address: the friendly error pages are now ErrorController (/error/{code})
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error() => View("~/Views/Error/Show.cshtml", 500);
    }
}
