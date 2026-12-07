using System.Diagnostics;
using e_commerce.Infrastructure;
using e_commerce.Models;
using e_commerce.Models.DTOs;
using e_commerce.Models.ViewModels.Shop;
using e_commerce.Services;
using Microsoft.AspNetCore.Mvc;

namespace e_commerce.Controllers
{
    /// <summary>
    /// The home page (new arrivals, most popular, categories), the privacy page and the error page.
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

        public IActionResult Privacy() => View();

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}
