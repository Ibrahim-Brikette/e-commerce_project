using e_commerce.Exceptions;
using e_commerce.Models.Data;
using e_commerce.Models.DTOs;
using e_commerce.Models.Entities;
using e_commerce.Models.Entities.Enums;
using System.Linq.Expressions;
using System.Text.RegularExpressions;
using e_commerce.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace e_commerce.Services;

// Read side of the catalog: search with filters, sorting and paging, dropdown options, product details,
// brand and category lists. Used by the API controllers now and by the Razor page controllers later.
public interface ICatalogService
{
    Task<PagedResult<ProductListItemDto>> SearchAsync(ProductSearchQuery query, bool canSeeInactive);
    Task<ProductFilterOptionsDto> GetFilterOptionsAsync();
    // The shop's filter panel for the current search, with counts that follow the other filters
    Task<ShopFacetsDto> GetFacetsAsync(ProductSearchQuery query);
    Task<ProductDetailsDto?> GetDetailsAsync(Guid productId, bool canSeeInactive);
    Task<List<BrandDto>> GetBrandsAsync();
    Task<BrandDto?> GetBrandAsync(Guid id);
    Task<List<CategoryDto>> GetCategoriesAsync();
    Task<CategoryDto?> GetCategoryAsync(Guid id);
    // The /Manage product table: hidden products included, with stock totals
    Task<PagedResult<ManageProductRowDto>> SearchForManagementAsync(ManageProductQuery query);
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
        Validate(q);

        var sort = string.IsNullOrWhiteSpace(q.Sort) ? ProductSorts.Newest : q.Sort.Trim().ToLowerInvariant();
        if (!ProductSorts.All.Contains(sort))
            throw new ArgumentException($"Unknown sort '{q.Sort}'. Use one of: {string.Join(", ", ProductSorts.All)}.");

        IQueryable<Product> products = _db.Products.AsNoTracking();
        if (!q.IncludeInactive)
            products = products.Where(p => p.IsActive);
        products = ApplyFilters(products, q);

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
            SecondImageFileName = p.Images
                .OrderByDescending(i => i.IsMain).ThenBy(i => i.SortOrder)
                .Select(i => i.FileName).Skip(1).FirstOrDefault(),
            MinPrice = p.Variants.Where(v => v.IsActive).Min(v => (decimal?)(v.Price ?? p.Price)),
            MaxPrice = p.Variants.Where(v => v.IsActive).Max(v => (decimal?)(v.Price ?? p.Price)),
            ProductType = p.Category!.ProductType,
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
                r.InStock, r.IsActive, r.UnitsSold, r.CreatedAt,
                r.MinPrice, r.MaxPrice,
                r.SecondImageFileName is null ? null : ProductImageUrls.For(r.SecondImageFileName),
                r.ProductType)).ToList(),
            page, pageSize, totalCount);
    }

    // ---------------------------------------------------------------- filters (search + facets)

    // The filter groups of the shop panel. Facet counts apply every filter EXCEPT the group being counted.
    private enum FilterGroup
    {
        None, Category, Gender, Brand, Price, Stock, NewIn, Size, Color, Fit, Material,
        Family, Concentration, Season, Notes
    }

    private static void Validate(ProductSearchQuery q)
    {
        if (q.MinPrice.HasValue && q.MaxPrice.HasValue && q.MinPrice > q.MaxPrice)
            throw new ArgumentException("minPrice cannot be greater than maxPrice.");
        if (!string.IsNullOrWhiteSpace(q.Type) && q.Type.Trim().ToLowerInvariant() is not ("clothing" or "fragrance"))
            throw new ArgumentException("type must be 'clothing' or 'fragrance'.");
    }

    private static IQueryable<Product> ApplyFilters(IQueryable<Product> products, ProductSearchQuery q, FilterGroup skip = FilterGroup.None)
    {
        // Text search on name, description and brand name (case-insensitive, % and _ taken literally)
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var pattern = "%" + EscapeLike(q.Search.Trim()) + "%";
            products = products.Where(p =>
                EF.Functions.ILike(p.Name, pattern, "\\") ||
                (p.Description != null && EF.Functions.ILike(p.Description, pattern, "\\")) ||
                EF.Functions.ILike(p.Brand.Name, pattern, "\\"));
        }

        if (q.Ids is { Count: > 0 })
            products = products.Where(p => q.Ids.Contains(p.Id));
        if (skip != FilterGroup.Brand && q.BrandIds is { Count: > 0 })
            products = products.Where(p => q.BrandIds.Contains(p.BrandId));
        if (skip != FilterGroup.Category && q.CategoryIds is { Count: > 0 })
            products = products.Where(p => q.CategoryIds.Contains(p.CategoryId));
        if (skip != FilterGroup.Gender && q.Genders is { Count: > 0 })
            products = products.Where(p => q.Genders.Contains(p.Gender));

        // Price: what the customer pays, i.e. a variant's own price, else the product price.
        // A product matches when at least one of its variants on sale is in the range.
        if (skip != FilterGroup.Price && (q.MinPrice.HasValue || q.MaxPrice.HasValue))
        {
            var min = q.MinPrice ?? 0m;
            var max = q.MaxPrice ?? decimal.MaxValue;
            products = products.Where(p =>
                p.Variants.Any(v => v.IsActive && (v.Price ?? p.Price) >= min && (v.Price ?? p.Price) <= max)
                || (!p.Variants.Any(v => v.IsActive) && p.Price >= min && p.Price <= max));
        }

        if (skip != FilterGroup.Stock)
        {
            if (q.InStock == true)
                products = products.Where(p => p.Variants.Any(v => v.IsActive && v.Stock > 0));
            else if (q.InStock == false)
                products = products.Where(p => !p.Variants.Any(v => v.IsActive && v.Stock > 0));
        }

        if (skip != FilterGroup.NewIn && q.NewIn == true)
        {
            var since = DateTime.UtcNow.AddDays(-CatalogLists.NewForDays);
            products = products.Where(p => p.CreatedAt >= since);
        }

        if (skip != FilterGroup.Size && q.Sizes is { Count: > 0 })
            products = products.Where(p => p.Variants.Any(v => v.IsActive && v.Size != null && q.Sizes.Contains(v.Size)));
        if (skip != FilterGroup.Color && q.Colors is { Count: > 0 })
            products = products.Where(p => p.Variants.Any(v => v.IsActive && v.Color != null && q.Colors.Contains(v.Color)));

        if (!string.IsNullOrWhiteSpace(q.Type))
        {
            products = q.Type.Trim().ToLowerInvariant() == "clothing"
                ? products.Where(p => p.ClothingDetails != null)
                : products.Where(p => p.FragranceDetails != null);
        }

        // Detail filters: case-insensitive; several values of one filter = any of them
        // Families are a comma-separated list too ("Woody, Floral"): match one whole item, like seasons
        if (skip != FilterGroup.Family && ListItemPattern(q.FragranceFamily) is { } familyPattern)
            products = products.Where(p => p.FragranceDetails != null
                                           && Regex.IsMatch(p.FragranceDetails.FragranceFamily, familyPattern, RegexOptions.IgnoreCase));
        if (skip != FilterGroup.Concentration && Lower(q.Concentration) is { } concentrations)
            products = products.Where(p => p.FragranceDetails != null && p.FragranceDetails.Concentration != null
                                           && concentrations.Contains(p.FragranceDetails.Concentration.ToLower()));
        // Materials are blends ("6% viscose / 57% polyester / 37% cotton"): match one whole fibre, with or without its percentage
        if (skip != FilterGroup.Material && MaterialPattern(q.Material) is { } materialPattern)
            products = products.Where(p => p.ClothingDetails != null
                                           && Regex.IsMatch(p.ClothingDetails.Material, materialPattern, RegexOptions.IgnoreCase));
        if (skip != FilterGroup.Fit && Lower(q.Fit) is { } fits)
            products = products.Where(p => p.ClothingDetails != null && p.ClothingDetails.Fit != null
                                           && fits.Contains(p.ClothingDetails.Fit.ToLower()));

        // Seasons and notes are saved as comma-separated text ("Autumn, Winter", "Jasmine, Iris & Rose"):
        // match a whole item of the list with a PostgreSQL regular expression (~*), so "Rose" does not match "Rosewood"
        if (skip != FilterGroup.Season && ListItemPattern(q.Season) is { } seasonPattern)
            products = products.Where(p => p.FragranceDetails != null
                                           && Regex.IsMatch(p.FragranceDetails.Season, seasonPattern, RegexOptions.IgnoreCase));
        if (skip != FilterGroup.Notes && ListItemPattern(q.Notes) is { } notesPattern)
            products = products.Where(p => p.FragranceDetails != null
                && Regex.IsMatch(p.FragranceDetails.TopNotes + "," + (p.FragranceDetails.MiddleNotes ?? "") + "," + (p.FragranceDetails.BaseNotes ?? ""),
                                 notesPattern, RegexOptions.IgnoreCase));

        return products;
    }

    // ["Woody", " floral "] -> ["woody", "floral"]; null when the filter is not used
    private static List<string>? Lower(List<string>? values)
    {
        var list = values?.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v.Trim().ToLowerInvariant()).Distinct().ToList();
        return list is { Count: > 0 } ? list : null;
    }

    // ["Oud", "Pink pepper"] -> (^|,)\s*(Oud|Pink\ pepper)\s*(,|$)  : one whole item of a comma-separated list.
    // Every character that is not a letter or digit is escaped, so user input can never change the expression.
    private static string? ListItemPattern(List<string>? values)
    {
        var items = values?.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v.Trim()).Distinct().Take(20).ToList();
        if (items is not { Count: > 0 }) return null;
        static string Escape(string value) =>
            string.Concat(value.Select(c => char.IsLetterOrDigit(c) ? c.ToString() : "\\" + c));
        return @"(^|,)\s*(" + string.Join("|", items.Select(Escape)) + @")\s*(,|$)";
    }

    // ["Cotton", "Viscose"] -> (^|[/+,])\s*(\d+([.,]\d+)?\s*%\s*)?(Cotton|Viscose)(\s*\d+([.,]\d+)?\s*%)?\s*([/+,]|$)
    // one whole fibre of a blend: "Cotton" matches "37% cotton" and "cotton 37%", not "Organic cotton".
    // Every character that is not a letter or digit is escaped, so user input can never change the expression.
    private static string? MaterialPattern(List<string>? values)
    {
        var items = values?.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v.Trim()).Distinct().Take(20).ToList();
        if (items is not { Count: > 0 }) return null;
        static string Escape(string value) =>
            string.Concat(value.Select(c => char.IsLetterOrDigit(c) ? c.ToString() : "\\" + c));
        const string percent = @"[0-9]+([.,][0-9]+)?\s*%";
        return @"(^|[/+,])\s*(" + percent + @"\s*)?(" + string.Join("|", items.Select(Escape)) + @")(\s*" + percent + @")?\s*([/+,]|$)";
    }

    // ---------------------------------------------------------------- facets (shop filter panel)

    public async Task<ShopFacetsDto> GetFacetsAsync(ProductSearchQuery q)
    {
        Validate(q);
        var active = _db.Products.AsNoTracking().Where(p => p.IsActive);
        IQueryable<Product> Except(FilterGroup group) => ApplyFilters(active, q, group);

        var result = ApplyFilters(active, q);
        var clothingCount = await result.CountAsync(p => p.ClothingDetails != null);
        var fragranceCount = await result.CountAsync(p => p.FragranceDetails != null);

        var categories = await Except(FilterGroup.Category)
            .GroupBy(p => new { p.CategoryId, p.Category!.Name })
            .Select(g => new { g.Key.CategoryId, g.Key.Name, Count = g.Count() })
            .ToListAsync();
        var genders = await Except(FilterGroup.Gender)
            .GroupBy(p => p.Gender).Select(g => new { g.Key, Count = g.Count() }).ToListAsync();
        var brands = await Except(FilterGroup.Brand)
            .GroupBy(p => new { p.BrandId, p.Brand.Name })
            .Select(g => new { g.Key.BrandId, g.Key.Name, Count = g.Count() })
            .ToListAsync();

        var prices = Except(FilterGroup.Price)
            .SelectMany(p => p.Variants.Where(v => v.IsActive).Select(v => v.Price ?? p.Price));
        var priceRange = new PriceRangeDto(await prices.Select(x => (decimal?)x).MinAsync(), await prices.Select(x => (decimal?)x).MaxAsync());

        var inStockCount = await Except(FilterGroup.Stock).CountAsync(p => p.Variants.Any(v => v.IsActive && v.Stock > 0));
        var since = DateTime.UtcNow.AddDays(-CatalogLists.NewForDays);
        var newInCount = await Except(FilterGroup.NewIn).CountAsync(p => p.CreatedAt >= since);

        // Sizes: a perfume's sizes are bottle sizes, any other product's are clothing sizes
        var sizes = await Except(FilterGroup.Size)
            .SelectMany(p => p.Variants.Where(v => v.IsActive && v.Size != null && v.Size != "")
                .Select(v => new { v.Size, p.Id, Bottle = p.FragranceDetails != null }))
            .Distinct()
            .GroupBy(x => new { x.Size, x.Bottle })
            .Select(g => new { g.Key.Size, g.Key.Bottle, Count = g.Count() })
            .ToListAsync();
        List<FilterOptionDto> SizeOptions(bool bottle) => sizes.Where(x => x.Bottle == bottle)
            .OrderBy(x => CatalogLists.SizeRank(x.Size)).ThenBy(x => x.Size)
            .Select(x => new FilterOptionDto(x.Size!, x.Size!, x.Count)).ToList();

        var colors = await Except(FilterGroup.Color)
            .SelectMany(p => p.Variants.Where(v => v.IsActive && v.Color != null && v.Color != "").Select(v => new { v.Color, p.Id }))
            .Distinct()
            .GroupBy(x => x.Color!)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToListAsync();

        async Task<List<FilterOptionDto>> CountText(FilterGroup group, Expression<Func<Product, string?>> field)
        {
            var values = await Except(group).Select(field).Where(v => v != null && v != "").ToListAsync();
            return Options(values!);
        }
        var fits = await CountText(FilterGroup.Fit, p => p.ClothingDetails != null ? p.ClothingDetails.Fit : null);
        // Materials: split each blend into fibres, count each fibre once per product
        var materialTexts = await Except(FilterGroup.Material)
            .Where(p => p.ClothingDetails != null).Select(p => p.ClothingDetails!.Material).ToListAsync();
        var materials = Options(materialTexts.SelectMany(t => CatalogLists.SplitMaterial(t)));
        // Families: split the comma-separated text, count each family once per product
        var familyTexts = await Except(FilterGroup.Family)
            .Where(p => p.FragranceDetails != null).Select(p => p.FragranceDetails!.FragranceFamily).ToListAsync();
        var families = Options(familyTexts.SelectMany(t => CatalogLists.SplitList(t).Distinct(StringComparer.OrdinalIgnoreCase)));
        var concentrations = await CountText(FilterGroup.Concentration, p => p.FragranceDetails != null ? p.FragranceDetails.Concentration : null);

        // Seasons and notes: split the comma-separated text, count each item once per product
        var seasonTexts = await Except(FilterGroup.Season)
            .Where(p => p.FragranceDetails != null).Select(p => p.FragranceDetails!.Season).ToListAsync();
        var seasons = Options(seasonTexts.SelectMany(t => CatalogLists.SplitList(t).Distinct(StringComparer.OrdinalIgnoreCase)))
            .OrderBy(o => SeasonRank(o.Value)).ToList();
        var noteTexts = await Except(FilterGroup.Notes)
            .Where(p => p.FragranceDetails != null)
            .Select(p => p.FragranceDetails!.TopNotes + "," + (p.FragranceDetails.MiddleNotes ?? "") + "," + (p.FragranceDetails.BaseNotes ?? ""))
            .ToListAsync();
        var notes = Options(noteTexts.SelectMany(t => CatalogLists.SplitList(t).Distinct(StringComparer.OrdinalIgnoreCase)))
            .OrderByDescending(o => o.Count).ThenBy(o => o.Label).ToList();

        return new ShopFacetsDto(
            clothingCount, fragranceCount,
            categories.OrderBy(c => c.Name).Select(c => new FilterOptionDto(c.CategoryId.ToString(), c.Name, c.Count)).ToList(),
            ProductGenders.All.Select(g => new FilterOptionDto(g, g, genders.FirstOrDefault(x => x.Key == g)?.Count ?? 0)).ToList(),
            brands.OrderBy(b => b.Name).Select(b => new FilterOptionDto(b.BrandId.ToString(), b.Name, b.Count)).ToList(),
            priceRange, inStockCount, newInCount,
            SizeOptions(bottle: false),
            colors.OrderBy(c => c.Key).Select(c => new FilterOptionDto(c.Key, c.Key, c.Count)).ToList(),
            fits, materials, families, concentrations, seasons,
            SizeOptions(bottle: true),
            notes);
    }

    // Spring, Summer, Autumn, Winter, then anything else
    private static int SeasonRank(string season)
    {
        var i = Array.FindIndex(CatalogLists.Seasons, s => s.Equals(season, StringComparison.OrdinalIgnoreCase));
        return i < 0 ? 99 : i;
    }

    // Counts values case-insensitively ("woody" and "Woody" are one option, shown with the most used spelling)
    private static List<FilterOptionDto> Options(IEnumerable<string> values) =>
        values.Select(v => v.Trim()).Where(v => v.Length > 0)
            .GroupBy(v => v, StringComparer.OrdinalIgnoreCase)
            .Select(g => new FilterOptionDto(
                g.GroupBy(x => x).OrderByDescending(x => x.Count()).First().Key,
                g.GroupBy(x => x).OrderByDescending(x => x.Count()).First().Key,
                g.Count()))
            .OrderBy(o => o.Label, StringComparer.OrdinalIgnoreCase)
            .ToList();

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

        var families = Options((await fragrances.Select(f => f.FragranceFamily).ToListAsync())
            .SelectMany(t => CatalogLists.SplitList(t).Distinct(StringComparer.OrdinalIgnoreCase)));
        var concentrations = await fragrances.Where(f => f.Concentration != null && f.Concentration != "")
            .GroupBy(f => f.Concentration!)
            .OrderBy(g => g.Key)
            .Select(g => new FilterOptionDto(g.Key, g.Key, g.Count())).ToListAsync();
        // Seasons and notes are comma-separated text: one option per item
        var seasons = Options((await fragrances.Select(f => f.Season).ToListAsync())
                .SelectMany(t => CatalogLists.SplitList(t).Distinct(StringComparer.OrdinalIgnoreCase)))
            .OrderBy(o => SeasonRank(o.Value)).ToList();
        var notes = Options((await fragrances.Select(f => f.TopNotes + "," + (f.MiddleNotes ?? "") + "," + (f.BaseNotes ?? "")).ToListAsync())
                .SelectMany(t => CatalogLists.SplitList(t).Distinct(StringComparer.OrdinalIgnoreCase)));
        // Materials are blends: one option per fibre
        var materials = Options((await clothing.Select(c => c.Material).ToListAsync())
            .SelectMany(t => CatalogLists.SplitMaterial(t)));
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
            families, concentrations, seasons, materials, fits, sortOptions, notes);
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
            .Select(v => new VariantDto(v.Id, v.Size, v.Color, v.Description, v.Label, v.Stock, v.Sku, v.IsActive, v.Price))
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
                p.FragranceDetails.BaseNotes, p.FragranceDetails.Concentration, p.FragranceDetails.Season),
            p.Category?.ProductType ?? ProductType.Other);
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
            .Select(c => new CategoryDto(c.Id, c.Name, c.Description, c.Products.Count(p => p.IsActive), c.ProductType))
            .ToListAsync();

    public Task<CategoryDto?> GetCategoryAsync(Guid id) =>
        _db.Categories.AsNoTracking().Where(c => c.Id == id)
            .Select(c => new CategoryDto(c.Id, c.Name, c.Description, c.Products.Count(p => p.IsActive), c.ProductType))
            .FirstOrDefaultAsync();

    public const int LowStockThreshold = 5;

    public async Task<PagedResult<ManageProductRowDto>> SearchForManagementAsync(ManageProductQuery q)
    {
        IQueryable<Product> products = _db.Products.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var pattern = "%" + EscapeLike(q.Search.Trim()) + "%";
            products = products.Where(p =>
                EF.Functions.ILike(p.Name, pattern, "\\") ||
                EF.Functions.ILike(p.Brand.Name, pattern, "\\") ||
                p.Variants.Any(v => v.Sku != null && EF.Functions.ILike(v.Sku, pattern, "\\")));
        }
        if (q.CategoryId.HasValue) products = products.Where(p => p.CategoryId == q.CategoryId);
        if (q.BrandId.HasValue) products = products.Where(p => p.BrandId == q.BrandId);
        products = q.Status?.Trim().ToLowerInvariant() switch
        {
            "visible" => products.Where(p => p.IsActive),
            "hidden" => products.Where(p => !p.IsActive),
            _ => products
        };
        if (q.LowStock)
            products = products.Where(p => p.Variants.Where(v => v.IsActive).Sum(v => v.Stock) <= LowStockThreshold);

        var totalCount = await products.CountAsync();

        var rows = products.Select(p => new
        {
            p.Id,
            p.Name,
            BrandName = p.Brand.Name,
            CategoryName = p.Category!.Name,
            p.Category.ProductType,
            p.Price,
            MinVariantPrice = p.Variants.Where(v => v.IsActive && v.Price != null).Min(v => v.Price),
            MaxVariantPrice = p.Variants.Where(v => v.IsActive && v.Price != null).Max(v => v.Price),
            TotalStock = p.Variants.Where(v => v.IsActive).Sum(v => (int?)v.Stock) ?? 0,
            VariantCount = p.Variants.Count(),
            MainImage = p.Images.OrderByDescending(i => i.IsMain).ThenBy(i => i.SortOrder)
                .Select(i => i.FileName).FirstOrDefault(),
            p.IsActive,
            p.CreatedAt
        });

        rows = q.Sort?.Trim().ToLowerInvariant() switch
        {
            "name" => rows.OrderBy(r => r.Name).ThenBy(r => r.Id),
            "price" => rows.OrderBy(r => r.Price).ThenBy(r => r.Name),
            "stock" => rows.OrderBy(r => r.TotalStock).ThenBy(r => r.Name),
            _ => rows.OrderByDescending(r => r.CreatedAt).ThenBy(r => r.Id)
        };

        var page = Math.Max(1, q.Page);
        var pageSize = Math.Clamp(q.PageSize, 1, 100);
        var items = await rows.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();

        return new PagedResult<ManageProductRowDto>(
            items.Select(r => new ManageProductRowDto(r.Id, r.Name, r.BrandName, r.CategoryName, r.ProductType, r.Price,
                r.MinVariantPrice, r.MaxVariantPrice, r.TotalStock, r.VariantCount,
                r.MainImage is null ? null : ProductImageUrls.For(r.MainImage), r.IsActive, r.CreatedAt)).ToList(),
            page, pageSize, totalCount);
    }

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
        public string? SecondImageFileName { get; init; }
        public decimal? MinPrice { get; init; }
        public decimal? MaxPrice { get; init; }
        public ProductType ProductType { get; init; }
        public bool InStock { get; init; }
        public bool IsActive { get; init; }
        public int UnitsSold { get; init; }
        public DateTime CreatedAt { get; init; }
    }
}
