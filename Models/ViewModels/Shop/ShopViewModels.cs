using e_commerce.Models.DTOs;

namespace e_commerce.Models.ViewModels.Shop;

// One product card (shop grid, home page, "you may also like", wishlist)
public record ProductCardViewModel(ProductListItemDto Product, bool InWishlist, bool ShowRemoveFromWishlist = false);

public class HomeViewModel
{
    public List<ProductListItemDto> NewArrivals { get; set; } = new();
    public List<ProductListItemDto> Popular { get; set; } = new();
    public List<CategoryDto> Categories { get; set; } = new();
    public HashSet<Guid> Wishlist { get; set; } = new();
}

public class ShopIndexViewModel
{
    public ProductSearchQuery Query { get; set; } = new();
    public PagedResult<ProductListItemDto> Result { get; set; } = new(new List<ProductListItemDto>(), 1, 24, 0);
    public ShopFacetsDto? Facets { get; set; }               // the filter panel, counts follow the current filters
    public List<ActiveFilter> ActiveFilters { get; set; } = new();   // chips above the results, each with a ✕
    public HashSet<Guid> Wishlist { get; set; } = new();
    public string? Error { get; set; }          // e.g. "min price is above max price"
    public string Title { get; set; } = "Shop";

    public bool HasFilters => ActiveFilters.Count > 0;

    // Show the clothing / fragrance sections when the results contain such products, or one of their filters is used
    public bool ShowClothing => (Facets?.ClothingCount ?? 0) > 0
        || Query.Fit is { Count: > 0 } || Query.Material is { Count: > 0 };
    public bool ShowFragrance => (Facets?.FragranceCount ?? 0) > 0
        || Query.FragranceFamily is { Count: > 0 } || Query.Concentration is { Count: > 0 }
        || Query.Season is { Count: > 0 } || Query.Notes is { Count: > 0 };
}

// One chip above the results: "Woody ✕" -> the same page without that filter value
public record ActiveFilter(string Label, string RemoveUrl);

public class ProductPageViewModel
{
    public ProductDetailsDto Product { get; set; } = null!;
    public List<VariantDto> Variants { get; set; } = new();       // on sale, in a natural size order
    public Dictionary<Guid, e_commerce.Services.StockState> Stock { get; set; } = new();   // with other customers' checkout holds
    public List<ProductListItemDto> Related { get; set; } = new();
    public HashSet<Guid> Wishlist { get; set; } = new();
    public bool InWishlist { get; set; }
    public bool IsPreview { get; set; }                           // hidden product seen by staff

    public decimal MinPrice => Variants.Count == 0 ? Product.Price : Variants.Min(v => v.Price ?? Product.Price);
    public decimal MaxPrice => Variants.Count == 0 ? Product.Price : Variants.Max(v => v.Price ?? Product.Price);
}
