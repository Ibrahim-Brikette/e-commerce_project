using System.ComponentModel.DataAnnotations;
using e_commerce.Models.Entities.Enums;

namespace e_commerce.Models.DTOs;

// Request and response shapes for the permission-protected management endpoints (Phase 4)

// ---------- Products ----------

// POST /api/products. Variants are optional: without them a "Default" variant is created.
// A product is clothing OR fragrance (or neither), not both.
public record ProductCreateRequest(
    [Required, MaxLength(200)] string Name,
    [MaxLength(4000)] string? Description,
    [Range(0.01, 1_000_000)] decimal Price,
    [Required] Guid BrandId,
    [Required] Guid CategoryId,
    [Required] string Gender,
    bool IsActive = true,
    List<VariantCreateRequest>? Variants = null,
    ClothingDetailsDto? ClothingDetails = null,
    FragranceDetailsDto? FragranceDetails = null);

// PUT /api/products/{id}
public record ProductUpdateRequest(
    [Required, MaxLength(200)] string Name,
    [MaxLength(4000)] string? Description,
    [Range(0.01, 1_000_000)] decimal Price,
    [Required] Guid BrandId,
    [Required] Guid CategoryId,
    [Required] string Gender);

// ---------- Product list of the /Manage pages (hidden products included) ----------

public class ManageProductQuery
{
    public string? Search { get; set; }        // name, brand or SKU
    public Guid? CategoryId { get; set; }
    public Guid? BrandId { get; set; }
    public string? Status { get; set; }        // all (default) | visible | hidden
    public bool LowStock { get; set; }         // total stock of active variants is 5 or less
    public string? Sort { get; set; }          // newest (default) | name | price | stock
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

public record ManageProductRowDto(
    Guid Id,
    string Name,
    string BrandName,
    string CategoryName,
    ProductType ProductType,
    decimal Price,
    decimal? MinVariantPrice,      // lowest own price of an active variant, if any
    decimal? MaxVariantPrice,
    int TotalStock,                // stock of the active variants
    int VariantCount,
    string? MainImageUrl,
    bool IsActive,
    DateTime CreatedAt);

// PUT /api/products/{id}/active
public record SetActiveRequest(bool IsActive);

// ---------- Variants and stock ----------

// A variant needs at least a size, a colour or a description.
// InitialStock above 0 needs the Products.ManageStock permission.
public record VariantCreateRequest(
    [MaxLength(20)] string? Size,
    [MaxLength(50)] string? Color,
    [MaxLength(200)] string? Description,
    [MaxLength(64)] string? Sku,
    [Range(0, 1_000_000)] int InitialStock = 0,
    bool IsActive = true,
    [Range(0.01, 1_000_000)] decimal? Price = null);   // own price; null = the product's price

public record VariantUpdateRequest(
    [MaxLength(20)] string? Size,
    [MaxLength(50)] string? Color,
    [MaxLength(200)] string? Description,
    [MaxLength(64)] string? Sku,
    bool IsActive = true,
    [Range(0.01, 1_000_000)] decimal? Price = null);   // own price; null = the product's price

// Exactly one of the two: "set" replaces the stock, "adjust" adds (positive) or removes (negative) units
public record StockUpdateRequest([Range(0, 1_000_000)] int? Set, [Range(-1_000_000, 1_000_000)] int? Adjust);

// ---------- Images ----------

// PUT /api/products/{id}/images/order: every image id of the product, in the wanted order
public record ImageOrderRequest([Required, MinLength(1)] List<Guid> ImageIds);
public record ImageAltTextRequest([MaxLength(300)] string? AltText);

// ---------- Brands and categories ----------

public record BrandRequest([Required, MaxLength(100)] string Name);
// ProductType: Other (default), Clothing or Fragrance
public record CategoryRequest([Required, MaxLength(100)] string Name, [MaxLength(500)] string? Description,
    ProductType ProductType = ProductType.Other);

// ---------- Orders ----------

// GET /api/orders query string. scope=mine (default) or scope=all (needs Permissions.Orders.ViewAll).
// Lists repeat the key: ?statuses=Pending&statuses=Confirmed
public class OrderSearchQuery
{
    public string? Scope { get; set; }                       // mine | all
    public List<OrderStatus>? Statuses { get; set; }
    public List<PaymentStatus>? PaymentStatuses { get; set; }
    public List<PaymentMethod>? PaymentMethods { get; set; }   // Cash, Stripe
    public DateTime? From { get; set; }                      // order date >= from (UTC)
    public DateTime? To { get; set; }                        // order date <= to (UTC)
    [Range(0, double.MaxValue)] public decimal? MinTotal { get; set; }
    [Range(0, double.MaxValue)] public decimal? MaxTotal { get; set; }
    public string? Customer { get; set; }                    // part of the customer's email or name (scope=all)
    public Guid? UserId { get; set; }                        // one customer (scope=all)
    public Guid? ProductId { get; set; }                     // orders containing this product
    public string? Sort { get; set; }                        // newest (default) | oldest | total_desc | total_asc
    [Range(1, int.MaxValue)] public int Page { get; set; } = 1;
    [Range(1, 100)] public int PageSize { get; set; } = 20;
}

public static class OrderSorts
{
    public const string Newest = "newest";
    public const string Oldest = "oldest";
    public const string TotalDesc = "total_desc";
    public const string TotalAsc = "total_asc";
    public static readonly string[] All = { Newest, Oldest, TotalDesc, TotalAsc };
}

public record OrderListItemDto(
    Guid Id,
    DateTime OrderDate,
    OrderStatus Status,
    PaymentStatus PaymentStatus,
    PaymentMethod PaymentMethod,
    decimal TotalAmount,
    int ItemCount,
    Guid CustomerId,
    string? CustomerEmail,
    string? CustomerName,
    string ShippingCity);

public record UpdateOrderStatusRequest([Required] OrderStatus Status);
public record UpdatePaymentStatusRequest([Required] PaymentStatus PaymentStatus);

public record OrderFilterOptionsDto(
    List<FilterOptionDto> Statuses,
    List<FilterOptionDto> PaymentStatuses,
    List<FilterOptionDto> PaymentMethods,
    List<FilterOptionDto> SortOptions,
    bool CanViewAll);
