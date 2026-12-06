using e_commerce.Exceptions;
using e_commerce.Models.Data;
using e_commerce.Models.DTOs;
using e_commerce.Models.Entities;
using e_commerce.Models.Entities.Enums;
using Microsoft.EntityFrameworkCore;

namespace e_commerce.Services;

// Read side of the catalog: search with filters, sorting and paging, dropdown options, product details,
// brand and category lists. Used by the API controllers now and by the Razor page controllers later.
public interface ICatalogService
{
    Task<PagedResult<ProductListItemDto>> SearchAsync(ProductSearchQuery query, bool canSeeInactive);
    Task<ProductFilterOptionsDto> GetFilterOptionsAsync();
    Task<ProductDetailsDto?> GetDetailsAsync(Guid productId, bool canSeeInactive);
    Task<List<BrandDto>> GetBrandsAsync();
    Task<BrandDto?> GetBrandAsync(Guid id);
    Task<List<CategoryDto>> GetCategoriesAsync();
    Task<CategoryDto?> GetCategoryAsync(Guid id);
}

public class CatalogService : ICatalogService
{
    private const int MaxPageSize = 48;
    private readonly AppDbContext _db;

    public CatalogService(AppDbContext db) => _db = db;

    public async Task<PagedResult<ProductListItemDto>> SearchAsync(ProductSearchQuery q, bool canSeeInactive)
    {
        if (q.IncludeInactive && !canSeeInactive)
            throw new ForbiddenException("Seeing inactive products needs the Products.ViewInactive permission.");
        if (q.MinPrice.HasValue && q.MaxPrice.HasValue && q.MinPrice > q.MaxPrice)
            throw new ArgumentException("minPrice cannot be greater than maxPrice.");

        var sort = string.IsNullOrWhiteSpace(q.Sort) ? ProductSorts.Newest : q.Sort.Trim().ToLowerInvariant();
        if (!ProductSorts.All.Contains(sort))
            throw new ArgumentException($"Unknown sort '{q.Sort}'. Use one of: {string.Join(", ", ProductSorts.All)}.");

        IQueryable<Product> products = _db.Products.AsNoTracking();

        if (!q.IncludeInactive)
            products = products.Where(p => p.IsActive);

        // Text search on name, description and brand name (case-insensitive, % and _ taken literally)
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var pattern = "%" + EscapeLike(q.Search.Trim()) + "%";
            products = products.Where(p =>
                EF.Functions.ILike(p.Name, pattern, "\\") ||
                (p.Description != null && EF.Functions.ILike(p.Description, pattern, "\\")) ||
                EF.Functions.ILike(p.Brand.Name, pattern, "\\"));
        }

        if (q.BrandIds is { Count: > 0 })
            products = products.Where(p => q.BrandIds.Contains(p.BrandId));
        if (q.CategoryIds is { Count: > 0 })
            products = products.Where(p => q.CategoryIds.Contains(p.CategoryId));
        if (q.Genders is { Count: > 0 })
            products = products.Where(p => q.Genders.Contains(p.Gender));
        if (q.MinPrice.HasValue)
            products = products.Where(p => p.Price >= q.MinPrice.Value);
        if (q.MaxPrice.HasValue)
            products = products.Where(p => p.Price <= q.MaxPrice.Value);

        if (q.InStock == true)
            products = products.Where(p => p.Variants.Any(v => v.IsActive && v.Stock > 0));
        else if (q.InStock == false)
            products = products.Where(p => !p.Variants.Any(v => v.IsActive && v.Stock > 0));

        if (q.Sizes is { Count: > 0 })
            products = products.Where(p => p.Variants.Any(v => v.IsActive && v.Size != null && q.Sizes.Contains(v.Size)));
        if (q.Colors is { Count: > 0 })
            products = products.Where(p => p.Variants.Any(v => v.IsActive && v.Color != null && q.Colors.Contains(v.Color)));

        if (!string.IsNullOrWhiteSpace(q.Type))
        {
            products = q.Type.Trim().ToLowerInvariant() switch
            {
                "clothing" => products.Where(p => p.ClothingDetails != null),
                "fragrance" => products.Where(p => p.FragranceDetails != null),
                _ => throw new ArgumentException("type must be 'clothing' or 'fragrance'.")
            };
        }

        // Detail filters: exact value, case-insensitive
        if (!string.IsNullOrWhiteSpace(q.FragranceFamily))
        {
            var v = q.FragranceFamily.Trim().ToLower();
            products = products.Where(p => p.FragranceDetails != null && p.FragranceDetails.FragranceFamily.ToLower() == v);
        }
        if (!string.IsNullOrWhiteSpace(q.Concentration))
        {
            var v = q.Concentration.Trim().ToLower();
            products = products.Where(p => p.FragranceDetails != null && p.FragranceDetails.Concentration != null
                                           && p.FragranceDetails.Concentration.ToLower() == v);
        }
        if (!string.IsNullOrWhiteSpace(q.Season))
        {
            var v = q.Season.Trim().ToLower();
            products = products.Where(p => p.FragranceDetails != null && p.FragranceDetails.Season.ToLower() == v);
        }
        if (!string.IsNullOrWhiteSpace(q.Material))
        {
            var v = q.Material.Trim().ToLower();
            products = products.Where(p => p.ClothingDetails != null && p.ClothingDetails.Material.ToLower() == v);
        }
        if (!string.IsNullOrWhiteSpace(q.Fit))
        {
            var v = q.Fit.Trim().ToLower();
            products = products.Where(p => p.ClothingDetails != null && p.ClothingDetails.Fit != null
                                           && p.ClothingDetails.Fit.ToLower() == v);
        }

        var totalCount = await products.CountAsync();

        // One row per product with everything the list needs, computed by the database
        var rows = products.Select(p => new ProductRow
        {
            Id = p.Id,
            Name = p.Name,
            Price = p.Price,
            Gender = p.Gender,
            BrandId = p.BrandId,
            BrandName = p.Brand.Name,
            CategoryId = p.CategoryId,
            CategoryName = p.Category!.Name,
            MainImageFileName = p.Images
                .OrderByDescending(i => i.IsMain).ThenBy(i => i.SortOrder)
                .Select(i => i.FileName).FirstOrDefault(),
            InStock = p.Variants.Any(v => v.IsActive && v.Stock > 0),
            IsActive = p.IsActive,
            UnitsSold = p.Variants.SelectMany(v => v.OrderItems)
                .Where(oi => oi.Order.Status != OrderStatus.Cancelled)
                .Sum(oi => (int?)oi.Quantity) ?? 0,
            CreatedAt = p.CreatedAt
        });

        rows = sort switch
        {
            ProductSorts.PriceAsc => rows.OrderBy(r => r.Price).ThenBy(r => r.Name),
            ProductSorts.PriceDesc => rows.OrderByDescending(r => r.Price).ThenBy(r => r.Name),
            ProductSorts.Name => rows.OrderBy(r => r.Name).ThenBy(r => r.Id),
            ProductSorts.Popular => rows.OrderByDescending(r => r.UnitsSold).ThenByDescending(r => r.CreatedAt),
            _ => rows.OrderByDescending(r => r.CreatedAt).ThenBy(r => r.Id)
        };

        var page = Math.Max(1, q.Page);
        var pageSize = Math.Clamp(q.PageSize, 1, MaxPageSize);
        var items = await rows.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();

        return new PagedResult<ProductListItemDto>(
            items.Select(r => new ProductListItemDto(
                r.Id, r.Name, r.Price, r.Gender, r.BrandId, r.BrandName, r.CategoryId, r.CategoryName,
                r.MainImageFileName is null ? null : ProductImageUrls.For(r.MainImageFileName),
                r.InStock, r.IsActive, r.UnitsSold, r.CreatedAt)).ToList(),
            page, pageSize, totalCount);
    }

    // Values for the shop's filter dropdowns, each with how many active products match
    public async Task<ProductFilterOptionsDto> GetFilterOptionsAsync()
    {
        var activeProducts = _db.Products.AsNoTracking().Where(p => p.IsActive);
        var activeVariants = _db.ProductVariants.AsNoTracking().Where(v => v.IsActive && v.Product.IsActive);

        var brands = await _db.Brands.AsNoTracking()
            .OrderBy(b => b.Name)
            .Select(b => new FilterOptionDto(b.Id.ToString(), b.Name, b.Products.Count(p => p.IsActive)))
            .ToListAsync();

        var categories = await _db.Categories.AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new FilterOptionDto(c.Id.ToString(), c.Name, c.Products.Count(p => p.IsActive)))
            .ToListAsync();

        var genderCounts = await activeProducts
            .GroupBy(p => p.Gender)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count);
        var genders = ProductGenders.All
            .Select(g => new FilterOptionDto(g, g, genderCounts.GetValueOrDefault(g)))
            .ToList();

        var sizes = await activeVariants
            .Where(v => v.Size != null && v.Size != "")
            .GroupBy(v => v.Size!)
            .OrderBy(g => g.Key)
            .Select(g => new FilterOptionDto(g.Key, g.Key, g.Select(v => v.ProductId).Distinct().Count()))
            .ToListAsync();

        var colors = await activeVariants
            .Where(v => v.Color != null && v.Color != "")
            .GroupBy(v => v.Color!)
            .OrderBy(g => g.Key)
            .Select(g => new FilterOptionDto(g.Key, g.Key, g.Select(v => v.ProductId).Distinct().Count()))
            .ToListAsync();

        var priceRange = new PriceRangeDto(
            await activeProducts.Select(p => (decimal?)p.Price).MinAsync(),
            await activeProducts.Select(p => (decimal?)p.Price).MaxAsync());

        var types = new List<FilterOptionDto>
        {
            new("clothing", "Clothing", await activeProducts.CountAsync(p => p.ClothingDetails != null)),
            new("fragrance", "Fragrance", await activeProducts.CountAsync(p => p.FragranceDetails != null))
        };

        var fragrances = _db.FragranceDetails.AsNoTracking().Where(f => f.Product!.IsActive);
        var clothing = _db.ClothingDetails.AsNoTracking().Where(c => c.Product!.IsActive);

        var families = await fragrances.GroupBy(f => f.FragranceFamily)
            .OrderBy(g => g.Key)
            .Select(g => new FilterOptionDto(g.Key, g.Key, g.Count())).ToListAsync();
        var concentrations = await fragrances.Where(f => f.Concentration != null && f.Concentration != "")
            .GroupBy(f => f.Concentration!)
            .OrderBy(g => g.Key)
            .Select(g => new FilterOptionDto(g.Key, g.Key, g.Count())).ToListAsync();
        var seasons = await fragrances.GroupBy(f => f.Season)
            .OrderBy(g => g.Key)
            .Select(g => new FilterOptionDto(g.Key, g.Key, g.Count())).ToListAsync();
        var materials = await clothing.GroupBy(c => c.Material)
            .OrderBy(g => g.Key)
            .Select(g => new FilterOptionDto(g.Key, g.Key, g.Count())).ToListAsync();
        var fits = await clothing.Where(c => c.Fit != null && c.Fit != "")
            .GroupBy(c => c.Fit!)
            .OrderBy(g => g.Key)
            .Select(g => new FilterOptionDto(g.Key, g.Key, g.Count())).ToListAsync();

        var sortOptions = new List<FilterOptionDto>
        {
            new(ProductSorts.Newest, "Newest", 0),
            new(ProductSorts.Popular, "Most popular", 0),
            new(ProductSorts.PriceAsc, "Price: low to high", 0),
            new(ProductSorts.PriceDesc, "Price: high to low", 0),
            new(ProductSorts.Name, "Name (A-Z)", 0)
        };

        return new ProductFilterOptionsDto(brands, categories, genders, sizes, colors, priceRange, types,
            families, concentrations, seasons, materials, fits, sortOptions);
    }

    public async Task<ProductDetailsDto?> GetDetailsAsync(Guid productId, bool canSeeInactive)
    {
        var p = await _db.Products.AsNoTracking()
            .Include(x => x.Brand)
            .Include(x => x.Category)
            .Include(x => x.Images)
            .Include(x => x.Variants)
            .Include(x => x.ClothingDetails)
            .Include(x => x.FragranceDetails)
            .AsSplitQuery()
            .FirstOrDefaultAsync(x => x.Id == productId);

        // An inactive product looks like it does not exist, except for staff who may see it
        if (p is null || (!p.IsActive && !canSeeInactive))
            return null;

        var unitsSold = await _db.OrderItems
            .Where(oi => oi.ProductVariant.ProductId == productId && oi.Order.Status != OrderStatus.Cancelled)
            .SumAsync(oi => (int?)oi.Quantity) ?? 0;

        var variants = p.Variants
            .Where(v => canSeeInactive || v.IsActive)
            .OrderBy(v => v.Size).ThenBy(v => v.Color)
            .Select(v => new VariantDto(v.Id, v.Size, v.Color, v.Description, v.Label, v.Stock, v.Sku, v.IsActive))
            .ToList();

        return new ProductDetailsDto(
            p.Id, p.Name, p.Description, p.Price, p.Gender, p.IsActive, p.CreatedAt,
            new NamedRefDto(p.Brand.Id, p.Brand.Name),
            new NamedRefDto(p.CategoryId, p.Category?.Name ?? string.Empty),
            p.Variants.Any(v => v.IsActive && v.Stock > 0),
            unitsSold,
            p.Images.OrderByDescending(i => i.IsMain).ThenBy(i => i.SortOrder)
                .Select(i => new ProductImageDto(i.Id, ProductImageUrls.For(i.FileName), i.AltText, i.SortOrder, i.IsMain))
                .ToList(),
            variants,
            p.ClothingDetails is null ? null : new ClothingDetailsDto(p.ClothingDetails.Material, p.ClothingDetails.Fit),
            p.FragranceDetails is null ? null : new FragranceDetailsDto(
                p.FragranceDetails.FragranceFamily, p.FragranceDetails.TopNotes, p.FragranceDetails.MiddleNotes,
                p.FragranceDetails.BaseNotes, p.FragranceDetails.Concentration, p.FragranceDetails.Season));
    }

    public Task<List<BrandDto>> GetBrandsAsync() =>
        _db.Brands.AsNoTracking().OrderBy(b => b.Name)
            .Select(b => new BrandDto(b.Id, b.Name, b.Products.Count(p => p.IsActive)))
            .ToListAsync();

    public Task<BrandDto?> GetBrandAsync(Guid id) =>
        _db.Brands.AsNoTracking().Where(b => b.Id == id)
            .Select(b => new BrandDto(b.Id, b.Name, b.Products.Count(p => p.IsActive)))
            .FirstOrDefaultAsync();

    public Task<List<CategoryDto>> GetCategoriesAsync() =>
        _db.Categories.AsNoTracking().OrderBy(c => c.Name)
            .Select(c => new CategoryDto(c.Id, c.Name, c.Description, c.Products.Count(p => p.IsActive)))
            .ToListAsync();

    public Task<CategoryDto?> GetCategoryAsync(Guid id) =>
        _db.Categories.AsNoTracking().Where(c => c.Id == id)
            .Select(c => new CategoryDto(c.Id, c.Name, c.Description, c.Products.Count(p => p.IsActive)))
            .FirstOrDefaultAsync();

    // In a LIKE pattern, \ % and _ have special meaning: escape them so they are searched literally
    private static string EscapeLike(string text) =>
        text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

    private sealed class ProductRow
    {
        public Guid Id { get; init; }
        public string Name { get; init; } = string.Empty;
        public decimal Price { get; init; }
        public string Gender { get; init; } = string.Empty;
        public Guid BrandId { get; init; }
        public string BrandName { get; init; } = string.Empty;
        public Guid CategoryId { get; init; }
        public string CategoryName { get; init; } = string.Empty;
        public string? MainImageFileName { get; init; }
        public bool InStock { get; init; }
        public bool IsActive { get; init; }
        public int UnitsSold { get; init; }
        public DateTime CreatedAt { get; init; }
    }
}
