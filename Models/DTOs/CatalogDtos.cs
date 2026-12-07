using System.ComponentModel.DataAnnotations;
using e_commerce.Models.Entities.Enums;

namespace e_commerce.Models.DTOs;

// Where product photos are served from. Files live in wwwroot/uploads/products/,
// the database stores only the file name, and the URL is built here.
public static class ProductImageUrls
{
    public const string FolderInWwwroot = "uploads/products";
    public static string For(string fileName) => $"/{FolderInWwwroot}/{fileName}";
}

// ---------- Catalog search (GET /api/products) ----------

// Every property is an optional query-string filter, e.g.
// /api/products?search=oud&genders=Men&genders=Unisex&minPrice=50&sort=popular&page=2
// A list filter can be repeated: a product matches if it has ANY of the values (fragranceFamily=Woody&fragranceFamily=Floral).
// Different filters are combined: a product must match ALL of them.
public class ProductSearchQuery
{
    public string? Search { get; set; }                 // name, description or brand (case-insensitive)
    public List<Guid>? Ids { get; set; }                 // only these products (used by the wishlist page)
    public List<Guid>? BrandIds { get; set; }
    public List<Guid>? CategoryIds { get; set; }
    public List<string>? Genders { get; set; }           // Men, Women, Unisex, Kids
    [Range(0, double.MaxValue)] public decimal? MinPrice { get; set; }
    [Range(0, double.MaxValue)] public decimal? MaxPrice { get; set; }
    // Price filters use the price a customer would pay: a variant's own price, else the product price
    public bool? InStock { get; set; }                   // true: at least one variant with stock
    public bool? NewIn { get; set; }                     // true: added in the last CatalogLists.NewForDays days
    public List<string>? Sizes { get; set; }
    public List<string>? Colors { get; set; }
    public string? Type { get; set; }                    // clothing | fragrance
    // Detail filters (case-insensitive). One value still works: ?season=Winter
    public List<string>? FragranceFamily { get; set; }
    public List<string>? Concentration { get; set; }
    public List<string>? Season { get; set; }            // matches a perfume whose seasons include it ("Autumn, Winter")
    public List<string>? Notes { get; set; }             // a note in the top, heart or base notes, e.g. Oud
    public List<string>? Material { get; set; }
    public List<string>? Fit { get; set; }
    public bool IncludeInactive { get; set; }            // needs Permissions.Products.ViewInactive
    public string? Sort { get; set; }                    // newest (default) | price_asc | price_desc | name | popular
    [Range(1, int.MaxValue)] public int Page { get; set; } = 1;
    [Range(1, 48)] public int PageSize { get; set; } = 12;
}

public static class ProductSorts
{
    public const string Newest = "newest";
    public const string PriceAsc = "price_asc";
    public const string PriceDesc = "price_desc";
    public const string Name = "name";
    public const string Popular = "popular";   // units sold, cancelled orders excluded

    public static readonly string[] All = { Newest, PriceAsc, PriceDesc, Name, Popular };
}

public record ProductListItemDto(
    Guid Id,
    string Name,
    decimal Price,
    string Gender,
    Guid BrandId,
    string BrandName,
    Guid CategoryId,
    string CategoryName,
    string? MainImageUrl,
    bool InStock,
    bool IsActive,
    int UnitsSold,
    DateTime CreatedAt,
    // Lowest / highest price a customer can pay (variants may have their own price): "from 99.000 TND"
    decimal? MinPrice = null,
    decimal? MaxPrice = null,
    // Second photo, shown when the pointer is over the product card
    string? SecondImageUrl = null,
    ProductType ProductType = ProductType.Other);

// ---------- Product details (GET /api/products/{id}) ----------

public record ProductImageDto(Guid Id, string Url, string? AltText, int SortOrder, bool IsMain);
// Price: the variant's own price, or null when it uses the product's price
public record VariantDto(Guid Id, string? Size, string? Color, string? Description, string Label, int Stock, string? Sku, bool IsActive, decimal? Price = null);
public record ClothingDetailsDto([Required, MaxLength(200)] string Material, [MaxLength(100)] string? Fit);
public record FragranceDetailsDto(
    [Required, MaxLength(100)] string FragranceFamily,
    [Required, MaxLength(300)] string TopNotes,
    [MaxLength(300)] string? MiddleNotes,
    [MaxLength(300)] string? BaseNotes,
    [MaxLength(50)] string? Concentration,
    [Required, MaxLength(50)] string Season);
public record NamedRefDto(Guid Id, string Name);

public record ProductDetailsDto(
    Guid Id,
    string Name,
    string? Description,
    decimal Price,
    string Gender,
    bool IsActive,
    DateTime CreatedAt,
    NamedRefDto Brand,
    NamedRefDto Category,
    bool InStock,
    int UnitsSold,
    List<ProductImageDto> Images,
    List<VariantDto> Variants,
    ClothingDetailsDto? ClothingDetails,
    FragranceDetailsDto? FragranceDetails,
    ProductType ProductType = ProductType.Other);   // from the category: decides how variants are chosen

// ---------- Brands and categories ----------

public record BrandDto(Guid Id, string Name, int ProductCount);
public record CategoryDto(Guid Id, string Name, string? Description, int ProductCount, ProductType ProductType = ProductType.Other);

// ---------- Filter options (GET /api/products/filter-options) ----------

// A dropdown entry: the value to send back as a filter, what to show, and how many active products match
public record FilterOptionDto(string Value, string Label, int Count);
public record PriceRangeDto(decimal? Min, decimal? Max);
public record ProductFilterOptionsDto(
    List<FilterOptionDto> Brands,
    List<FilterOptionDto> Categories,
    List<FilterOptionDto> Genders,
    List<FilterOptionDto> Sizes,
    List<FilterOptionDto> Colors,
    PriceRangeDto PriceRange,
    List<FilterOptionDto> Types,
    List<FilterOptionDto> FragranceFamilies,
    List<FilterOptionDto> Concentrations,
    List<FilterOptionDto> Seasons,
    List<FilterOptionDto> Materials,
    List<FilterOptionDto> Fits,
    List<FilterOptionDto> SortOptions,
    List<FilterOptionDto>? Notes = null);

// ---------- Shop facets (GET /api/products/facets?<same filters as the search>) ----------

// The filter panel for the CURRENT search. Each count says how many products you would get if you added that
// option, keeping all the other filters (the option's own group is ignored, so options of one group can be combined).
public record ShopFacetsDto(
    int ClothingCount,                       // products of the current result that are clothes / perfumes:
    int FragranceCount,                      // the page shows those filter sections only when useful
    List<FilterOptionDto> Categories,
    List<FilterOptionDto> Genders,
    List<FilterOptionDto> Brands,
    PriceRangeDto PriceRange,
    int InStockCount,
    int NewInCount,
    List<FilterOptionDto> ClothingSizes,
    List<FilterOptionDto> Colors,
    List<FilterOptionDto> Fits,
    List<FilterOptionDto> Materials,
    List<FilterOptionDto> FragranceFamilies,
    List<FilterOptionDto> Concentrations,
    List<FilterOptionDto> Seasons,
    List<FilterOptionDto> BottleSizes,
    List<FilterOptionDto> Notes);
