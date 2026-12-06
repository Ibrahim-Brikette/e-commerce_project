using System.ComponentModel.DataAnnotations;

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
public class ProductSearchQuery
{
    public string? Search { get; set; }                 // name, description or brand (case-insensitive)
    public List<Guid>? BrandIds { get; set; }
    public List<Guid>? CategoryIds { get; set; }
    public List<string>? Genders { get; set; }           // Men, Women, Unisex, Kids
    [Range(0, double.MaxValue)] public decimal? MinPrice { get; set; }
    [Range(0, double.MaxValue)] public decimal? MaxPrice { get; set; }
    public bool? InStock { get; set; }                   // true: at least one variant with stock
    public List<string>? Sizes { get; set; }
    public List<string>? Colors { get; set; }
    public string? Type { get; set; }                    // clothing | fragrance
    public string? FragranceFamily { get; set; }
    public string? Concentration { get; set; }
    public string? Season { get; set; }
    public string? Material { get; set; }
    public string? Fit { get; set; }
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
    DateTime CreatedAt);

// ---------- Product details (GET /api/products/{id}) ----------

public record ProductImageDto(Guid Id, string Url, string? AltText, int SortOrder, bool IsMain);
public record VariantDto(Guid Id, string? Size, string? Color, string? Description, string Label, int Stock, string? Sku, bool IsActive);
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
    FragranceDetailsDto? FragranceDetails);

// ---------- Brands and categories ----------

public record BrandDto(Guid Id, string Name, int ProductCount);
public record CategoryDto(Guid Id, string Name, string? Description, int ProductCount);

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
    List<FilterOptionDto> SortOptions);
