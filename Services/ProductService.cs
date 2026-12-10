using e_commerce.Exceptions;
using e_commerce.Infrastructure;
using e_commerce.Models.Data;
using e_commerce.Models.DTOs;
using e_commerce.Models.Entities;
using e_commerce.Models.Entities.Enums;
using Microsoft.EntityFrameworkCore;
namespace e_commerce.Services;

// Catalog management: products, variants, stock, clothing / fragrance details.
// Rules:
//   - every product keeps at least one variant (a "Default" one when it has no sizes / colours)
//   - a variant or product that was ordered cannot be deleted (order history): deactivate it instead
//   - a product is clothing OR fragrance, not both
//   - SKUs are unique; two variants of one product cannot have the same size + colour
public class ProductService : IProductService
{
    private readonly AppDbContext _db;
    private readonly IProductImageService _images;

    public ProductService(AppDbContext db, IProductImageService images)
    {
        _db = db;
        _images = images;
    }

    // ---------- Products ----------

    public async Task<Guid> CreateAsync(ProductCreateRequest r, bool canManageStock)
    {
        await ValidateProductAsync(r.Name, r.Price, r.BrandId, r.CategoryId, r.Gender);
        if (r.ClothingDetails is not null && r.FragranceDetails is not null)
            throw new ArgumentException("A product is either clothing or fragrance, not both.");

        // The details must match the category's product type
        var categoryType = await _db.Categories.Where(c => c.Id == r.CategoryId).Select(c => c.ProductType).FirstAsync();
        if (r.ClothingDetails is not null && categoryType == ProductType.Fragrance)
            throw new ArgumentException("This category is for fragrances: clothing details are not allowed.");
        if (r.FragranceDetails is not null && categoryType == ProductType.Clothing)
            throw new ArgumentException("This category is for clothing: fragrance details are not allowed.");

        var product = new Product
        {
            Name = r.Name.Trim(),
            Description = Clean(r.Description),
            Price = r.Price,
            BrandId = r.BrandId,
            CategoryId = r.CategoryId,
            Gender = r.Gender,
            IsActive = r.IsActive,
            CreatedAt = DateTime.UtcNow
        };

        foreach (var v in r.Variants ?? new List<VariantCreateRequest>())
            product.Variants.Add(await BuildVariantAsync(product, v, canManageStock));
        if (product.Variants.Count == 0)
            product.Variants.Add(new ProductVariant { Description = ProductVariant.DefaultDescription, Stock = 0 });

        if (r.ClothingDetails is not null)
            product.ClothingDetails = new ClothingDetails { Material = r.ClothingDetails.Material.Trim(), Fit = Clean(r.ClothingDetails.Fit) };
        if (r.FragranceDetails is not null)
            product.FragranceDetails = ToEntity(r.FragranceDetails);

        _db.Products.Add(product);
        await _db.SaveChangesAsync();
        return product.Id;
    }

    public async Task UpdateAsync(Guid productId, ProductUpdateRequest r)
    {
        var product = await FindProductAsync(productId);
        await ValidateProductAsync(r.Name, r.Price, r.BrandId, r.CategoryId, r.Gender);

        product.Name = r.Name.Trim();
        product.Description = Clean(r.Description);
        product.Price = r.Price;          // past orders keep the price they were placed at
        product.BrandId = r.BrandId;
        product.CategoryId = r.CategoryId;
        product.Gender = r.Gender;
        await _db.SaveChangesAsync();
    }

    public async Task SetActiveAsync(Guid productId, bool isActive)
    {
        var product = await FindProductAsync(productId);
        product.IsActive = isActive;
        await _db.SaveChangesAsync();
    }

    public async Task DeleteAsync(Guid productId)
    {
        var product = await FindProductAsync(productId);

        if (await _db.OrderItems.AnyAsync(oi => oi.ProductVariant.ProductId == productId))
            throw new BusinessRuleException("This product was ordered and cannot be deleted. Deactivate it instead.");

        // Image rows go with the product (cascade); their files are deleted from disk here
        var fileNames = await _db.ProductImages.Where(i => i.ProductId == productId).Select(i => i.FileName).ToListAsync();

        _db.Products.Remove(product);   // variants, details, images, cart and wishlist lines cascade
        await _db.SaveChangesAsync();

        foreach (var fileName in fileNames)
            await _images.DeleteFileAsync(fileName);
    }

    // ---------- Variants ----------

    public async Task<VariantDto> AddVariantAsync(Guid productId, VariantCreateRequest r, bool canManageStock)
    {
        var product = await _db.Products.Include(p => p.Variants).FirstOrDefaultAsync(p => p.Id == productId)
            ?? throw new NotFoundException("Product not found.");

        var variant = await BuildVariantAsync(product, r, canManageStock);

        // The automatic "Default" variant is replaced by the first real size / colour,
        // as long as it was never ordered and has no stock
        if (!string.IsNullOrWhiteSpace(variant.Size) || !string.IsNullOrWhiteSpace(variant.Color))
        {
            var placeholder = product.Variants.SingleOrDefault(v =>
                string.IsNullOrWhiteSpace(v.Size) && string.IsNullOrWhiteSpace(v.Color)
                && v.Description == ProductVariant.DefaultDescription && v.Stock == 0);
            if (placeholder is not null && product.Variants.Count == 1
                && !await _db.OrderItems.AnyAsync(oi => oi.ProductVariantId == placeholder.Id))
                _db.ProductVariants.Remove(placeholder);
        }

        product.Variants.Add(variant);
        await _db.SaveChangesAsync();
        return ToDto(variant);
    }

    public async Task<VariantDto> UpdateVariantAsync(Guid productId, Guid variantId, VariantUpdateRequest r)
    {
        var variant = await FindVariantAsync(productId, variantId);
        var size = Clean(r.Size);
        var color = Clean(r.Color);
        var description = Clean(r.Description);
        var sku = Clean(r.Sku);
        if (size is null && color is null && description is null)
            throw new ArgumentException("A variant needs a size, a colour or a description.");

        await EnsureNoDuplicateAsync(productId, size, color, variantId);
        await EnsureSkuFreeAsync(sku, variantId);

        variant.Size = size;
        variant.Color = color;
        variant.Description = description;
        variant.Sku = sku;
        variant.IsActive = r.IsActive;
        variant.Price = CheckPrice(r.Price);
        await _db.SaveChangesAsync();
        return ToDto(variant);
    }

    public async Task DeleteVariantAsync(Guid productId, Guid variantId)
    {
        var variant = await FindVariantAsync(productId, variantId);

        if (await _db.OrderItems.AnyAsync(oi => oi.ProductVariantId == variantId))
            throw new BusinessRuleException("This variant was ordered and cannot be deleted. Deactivate it instead.");
        if (await _db.ProductVariants.CountAsync(v => v.ProductId == productId) <= 1)
            throw new BusinessRuleException("A product must keep at least one variant.");

        _db.ProductVariants.Remove(variant);   // its cart lines cascade
        await _db.SaveChangesAsync();
    }

    public async Task<VariantDto> UpdateStockAsync(Guid productId, Guid variantId, StockUpdateRequest r)
    {
        if (r.Set.HasValue == r.Adjust.HasValue)
            throw new ArgumentException("Send exactly one of \"set\" or \"adjust\".");

        await FindVariantAsync(productId, variantId);

        if (r.Set.HasValue)
        {
            var value = r.Set.Value;
            await _db.ProductVariants.Where(v => v.Id == variantId)
                .ExecuteUpdateAsync(s => s.SetProperty(v => v.Stock, value));
        }
        else
        {
            // Atomic, and never below zero even if orders are placed at the same moment
            var delta = r.Adjust!.Value;
            var updated = await _db.ProductVariants
                .Where(v => v.Id == variantId && v.Stock + delta >= 0)
                .ExecuteUpdateAsync(s => s.SetProperty(v => v.Stock, v => v.Stock + delta));
            if (updated == 0)
                throw new BusinessRuleException("Stock cannot go below zero.");
        }

        var fresh = await _db.ProductVariants.AsNoTracking().FirstAsync(v => v.Id == variantId);
        return ToDto(fresh);
    }

    // ---------- Clothing / fragrance details ----------

    public async Task SetClothingDetailsAsync(Guid productId, ClothingDetailsDto d)
    {
        var product = await _db.Products.Include(p => p.ClothingDetails).Include(p => p.FragranceDetails)
            .FirstOrDefaultAsync(p => p.Id == productId) ?? throw new NotFoundException("Product not found.");
        if (product.FragranceDetails is not null)
            throw new BusinessRuleException("This product has fragrance details; a product is either clothing or fragrance.");

        if (product.ClothingDetails is null)
            product.ClothingDetails = new ClothingDetails { ProductId = productId, Material = d.Material.Trim(), Fit = Clean(d.Fit) };
        else
        {
            product.ClothingDetails.Material = d.Material.Trim();
            product.ClothingDetails.Fit = Clean(d.Fit);
        }
        await _db.SaveChangesAsync();
    }

    public async Task RemoveClothingDetailsAsync(Guid productId)
    {
        var details = await _db.ClothingDetails.FirstOrDefaultAsync(c => c.ProductId == productId)
            ?? throw new NotFoundException("This product has no clothing details.");
        _db.ClothingDetails.Remove(details);
        await _db.SaveChangesAsync();
    }

    public async Task SetFragranceDetailsAsync(Guid productId, FragranceDetailsDto d)
    {
        var product = await _db.Products.Include(p => p.ClothingDetails).Include(p => p.FragranceDetails)
            .FirstOrDefaultAsync(p => p.Id == productId) ?? throw new NotFoundException("Product not found.");
        if (product.ClothingDetails is not null)
            throw new BusinessRuleException("This product has clothing details; a product is either clothing or fragrance.");

        if (product.FragranceDetails is null)
        {
            var entity = ToEntity(d);
            entity.ProductId = productId;
            product.FragranceDetails = entity;
        }
        else
        {
            var f = product.FragranceDetails;
            f.FragranceFamily = CatalogLists.NormalizeFamilies(d.FragranceFamily);
            f.TopNotes = d.TopNotes.Trim();
            f.MiddleNotes = Clean(d.MiddleNotes);
            f.BaseNotes = Clean(d.BaseNotes);
            f.Concentration = Clean(d.Concentration);
            f.Season = d.Season.Trim();
        }
        await _db.SaveChangesAsync();
    }

    public async Task RemoveFragranceDetailsAsync(Guid productId)
    {
        var details = await _db.FragranceDetails.FirstOrDefaultAsync(f => f.ProductId == productId)
            ?? throw new NotFoundException("This product has no fragrance details.");
        _db.FragranceDetails.Remove(details);
        await _db.SaveChangesAsync();
    }

    // ---------- Helpers ----------

    private async Task ValidateProductAsync(string name, decimal price, Guid brandId, Guid categoryId, string gender)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Name is required.");
        if (price <= 0) throw new ArgumentException("Price must be positive.");
        if (!ProductGenders.All.Contains(gender))
            throw new ArgumentException($"Gender must be one of: {string.Join(", ", ProductGenders.All)}.");
        if (!await _db.Brands.AnyAsync(b => b.Id == brandId)) throw new ArgumentException("Brand not found.");
        if (!await _db.Categories.AnyAsync(c => c.Id == categoryId)) throw new ArgumentException("Category not found.");
    }

    private async Task<ProductVariant> BuildVariantAsync(Product product, VariantCreateRequest r, bool canManageStock)
    {
        var size = Clean(r.Size);
        var color = Clean(r.Color);
        var description = Clean(r.Description);
        var sku = Clean(r.Sku);
        if (size is null && color is null && description is null)
            throw new ArgumentException("A variant needs a size, a colour or a description.");
        if (r.InitialStock > 0 && !canManageStock)
            throw new ForbiddenException("Setting stock needs the Products.ManageStock permission.");

        // Duplicates among the variants already attached (including ones not saved yet)
        if (product.Variants.Any(v => size is not null || color is not null
                                      ? SameText(v.Size, size) && SameText(v.Color, color)
                                      : false))
            throw new BusinessRuleException($"This product already has a variant {size} / {color}.");
        if (sku is not null && product.Variants.Any(v => SameText(v.Sku, sku)))
            throw new BusinessRuleException($"SKU '{sku}' is used twice.");
        await EnsureSkuFreeAsync(sku, null);

        return new ProductVariant
        {
            Size = size,
            Color = color,
            Description = description,
            Sku = sku,
            Stock = r.InitialStock,
            IsActive = r.IsActive,
            Price = CheckPrice(r.Price)
        };
    }

    private async Task EnsureNoDuplicateAsync(Guid productId, string? size, string? color, Guid exceptVariantId)
    {
        if (size is null && color is null) return;
        var siblings = await _db.ProductVariants.AsNoTracking()
            .Where(v => v.ProductId == productId && v.Id != exceptVariantId).ToListAsync();
        if (siblings.Any(v => SameText(v.Size, size) && SameText(v.Color, color)))
            throw new BusinessRuleException($"This product already has a variant {size} / {color}.");
    }

    private async Task EnsureSkuFreeAsync(string? sku, Guid? exceptVariantId)
    {
        if (sku is null) return;
        if (await _db.ProductVariants.AnyAsync(v => v.Sku == sku && v.Id != exceptVariantId))
            throw new BusinessRuleException($"SKU '{sku}' is already used by another variant.");
    }

    private async Task<Product> FindProductAsync(Guid productId) =>
        await _db.Products.FirstOrDefaultAsync(p => p.Id == productId)
        ?? throw new NotFoundException("Product not found.");

    private async Task<ProductVariant> FindVariantAsync(Guid productId, Guid variantId) =>
        await _db.ProductVariants.FirstOrDefaultAsync(v => v.Id == variantId && v.ProductId == productId)
        ?? throw new NotFoundException("Variant not found for this product.");

    private static FragranceDetails ToEntity(FragranceDetailsDto d) => new()
    {
        FragranceFamily = CatalogLists.NormalizeFamilies(d.FragranceFamily),
        TopNotes = d.TopNotes.Trim(),
        MiddleNotes = Clean(d.MiddleNotes),
        BaseNotes = Clean(d.BaseNotes),
        Concentration = Clean(d.Concentration),
        Season = d.Season.Trim()
    };

    private static VariantDto ToDto(ProductVariant v) =>
        new(v.Id, v.Size, v.Color, v.Description, v.Label, v.Stock, v.Sku, v.IsActive, v.Price);

    // A variant's own price: empty = the product's price; otherwise above 0 with at most 2 decimals
    private static decimal? CheckPrice(decimal? price)
    {
        if (price is null) return null;
        if (price <= 0) throw new ArgumentException("A variant price must be above 0 (leave it empty to use the product's price).");
        if (decimal.Round(price.Value, 2) != price.Value) throw new ArgumentException("A price can have at most 2 decimals.");
        return price;
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static bool SameText(string? a, string? b) =>
        string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);
}
