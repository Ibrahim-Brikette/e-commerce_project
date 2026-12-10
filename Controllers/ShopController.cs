using e_commerce.Infrastructure;
using e_commerce.Models.DTOs;
using e_commerce.Models.DTOs.Auth;
using e_commerce.Models.ViewModels.Shop;
using e_commerce.Services;
using Microsoft.AspNetCore.Mvc;

namespace e_commerce.Controllers;

/// <summary>
/// The shop PAGES (open to everyone): the product list with filters and the product page.
/// They call CatalogService directly, the same service as GET /api/products and GET /api/products/{id}.
/// </summary>
public class ShopController : Controller
{
    private const int PageSize = 24;

    private readonly ICatalogService _catalog;
    private readonly IWishListService _wishlist;

    private readonly IStockHoldService _holds;

    public ShopController(ICatalogService catalog, IWishListService wishlist, IStockHoldService holds)
    {
        _catalog = catalog;
        _wishlist = wishlist;
        _holds = holds;
    }

    /// <summary>
    /// GET /shop?search=&amp;categoryIds=&amp;genders=&amp;brandIds=&amp;minPrice=&amp;maxPrice=&amp;inStock=true&amp;newIn=true
    ///      &amp;sizes=&amp;colors=&amp;fit=&amp;material=&amp;fragranceFamily=&amp;concentration=&amp;season=&amp;notes=&amp;sort=&amp;page=
    /// Every filter is in the URL (list filters can be repeated), so a filtered page can be shared and Back works.
    /// </summary>
    [HttpGet("/shop")]
    public async Task<IActionResult> Index([FromQuery] ProductSearchQuery query)
    {
        query.PageSize = PageSize;
        query.IncludeInactive = false;   // the shop never shows hidden products
        var model = new ShopIndexViewModel { Query = query };

        try
        {
            model.Result = await _catalog.SearchAsync(query, canSeeInactive: false);
            model.Facets = await _catalog.GetFacetsAsync(query);
        }
        catch (ArgumentException ex)   // e.g. min price above max price, unknown sort
        {
            model.Error = ex.Message;
            // Still show the filter panel: count without the price and type filters that caused the error
            var (min, max, type) = (query.MinPrice, query.MaxPrice, query.Type);
            query.MinPrice = query.MaxPrice = null; query.Type = null;
            model.Facets = await _catalog.GetFacetsAsync(query);
            (query.MinPrice, query.MaxPrice, query.Type) = (min, max, type);
        }

        model.ActiveFilters = ActiveFiltersFor(model.Facets);
        model.Title = TitleFor(query, model.Facets);
        model.Wishlist = await WishlistAsync();
        return View(model);
    }

    // The query-string keys that are filters (sort and page are not)
    private static readonly string[] FilterKeys =
    {
        "search", "categoryIds", "genders", "brandIds", "minPrice", "maxPrice", "inStock", "newIn", "sizes", "colors",
        "fit", "material", "fragranceFamily", "concentration", "season", "notes", "type"
    };

    // One chip per filter value in the URL; its link is the same URL without that value (and back to page 1)
    private List<ActiveFilter> ActiveFiltersFor(ShopFacetsDto? facets)
    {
        var pairs = Request.Query
            .SelectMany(kv => kv.Value.Select(v => (Key: kv.Key, Value: v ?? string.Empty)))
            .Where(p => !string.IsNullOrWhiteSpace(p.Value) && !p.Key.Equals("page", StringComparison.OrdinalIgnoreCase))
            .ToList();

        string Name(List<FilterOptionDto>? options, string id) =>
            options?.FirstOrDefault(o => o.Value.Equals(id, StringComparison.OrdinalIgnoreCase))?.Label ?? id;

        string? LabelFor(string key, string value) => FilterKeys.FirstOrDefault(k => k.Equals(key, StringComparison.OrdinalIgnoreCase)) switch
        {
            "search" => $"Search: \"{value}\"",
            "categoryIds" => Name(facets?.Categories, value),
            "brandIds" => Name(facets?.Brands, value),
            "minPrice" => $"From {value} TND",
            "maxPrice" => $"Up to {value} TND",
            "inStock" => value.Equals("true", StringComparison.OrdinalIgnoreCase) ? "In stock" : null,
            "newIn" => value.Equals("true", StringComparison.OrdinalIgnoreCase) ? "New in" : null,
            "fit" => $"{value} fit",
            "notes" => $"Note: {value}",
            "type" => value.Equals("fragrance", StringComparison.OrdinalIgnoreCase) ? "Fragrances" : "Clothing",
            null => null,                          // sort, page, anything unknown: not a chip
            _ => value                             // genders, sizes, colors, material, family, concentration, season
        };

        var chips = new List<ActiveFilter>();
        for (var i = 0; i < pairs.Count; i++)
        {
            var label = LabelFor(pairs[i].Key, pairs[i].Value.Trim());
            if (label is null) continue;
            var rest = pairs.Where((_, j) => j != i)
                .Select(p => Uri.EscapeDataString(p.Key) + "=" + Uri.EscapeDataString(p.Value));
            var url = "/shop" + (pairs.Count > 1 ? "?" + string.Join("&", rest) : string.Empty);
            chips.Add(new ActiveFilter(label, url));
        }
        return chips;
    }

    /// <summary>
    /// GET /product/{id}/{name}: the product page. The name part is only for readability (a wrong one redirects).
    /// Hidden products: "not found" for customers; staff with Products.ViewInactive see them with a banner.
    /// </summary>
    [HttpGet("/product/{id:guid}/{slug?}")]
    public async Task<IActionResult> Product(Guid id, string? slug)
    {
        var canSeeInactive = User.HasPermission(Permissions.Products.ViewInactive);
        var product = await _catalog.GetDetailsAsync(id, canSeeInactive);
        if (product is null)
        {
            Response.StatusCode = StatusCodes.Status404NotFound;
            return View("ProductNotFound");
        }

        var expected = Slug.For(product.Name);
        if (slug != expected)
            return RedirectToActionPermanent(nameof(Product), new { id, slug = expected });

        // Related: other products of the same category
        var related = await _catalog.SearchAsync(new ProductSearchQuery
        {
            CategoryIds = new List<Guid> { product.Category.Id },
            Sort = ProductSorts.Popular,
            PageSize = 5
        }, canSeeInactive: false);

        var wishlist = await WishlistAsync();
        var variants = product.Variants.Where(v => v.IsActive)
            .OrderBy(v => CatalogLists.SizeRank(v.Size)).ThenBy(v => v.Size).ThenBy(v => v.Color).ToList();
        return View(new ProductPageViewModel
        {
            Product = product,
            Variants = variants,
            // Units other customers are buying right now (checkout holds): shown as "please wait", updated live
            Stock = await _holds.GetStatesAsync(variants.Select(v => v.Id), User.GetUserId()),
            Related = related.Items.Where(p => p.Id != product.Id).Take(4).ToList(),
            Wishlist = wishlist,
            InWishlist = wishlist.Contains(product.Id),
            IsPreview = !product.IsActive
        });
    }

    private async Task<HashSet<Guid>> WishlistAsync() =>
        User.GetUserId() is Guid userId ? await _wishlist.GetProductIdsAsync(userId) : new HashSet<Guid>();

    // "Women", "Perfumes", "Search: oud"...
    private static string TitleFor(ProductSearchQuery q, ShopFacetsDto? filters)
    {
        if (!string.IsNullOrWhiteSpace(q.Search)) return $"Results for \"{q.Search.Trim()}\"";
        if (q.CategoryIds is { Count: 1 })
        {
            var name = filters?.Categories.FirstOrDefault(c => c.Value == q.CategoryIds[0].ToString())?.Label;
            if (name is not null) return name;
        }
        if (q.Genders is { Count: 1 }) return q.Genders[0];
        if (q.FragranceFamily is { Count: 1 }) return q.FragranceFamily[0] + " fragrances";
        if (q.Notes is { Count: 1 }) return "Fragrances with " + q.Notes[0];
        if (q.NewIn == true) return "New in";
        return "Shop";
    }
}
