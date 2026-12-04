using e_commerce.Models.Entities;
using e_commerce.Repositories;
namespace e_commerce.Services;

public class ProductService : IProductService
{
    private readonly IProductRepository _products;
    private readonly IRepository<Brand> _brands;
    private readonly IRepository<Category> _categories;
    private readonly IRepository<OrderItem> _orderItems;
    private readonly IRepository<ProductVariant> _variants;
    private readonly IRepository<ClothingDetails> _clothing;
    private readonly IRepository<FragranceDetails> _fragrance;

    public ProductService(IProductRepository products, IRepository<Brand> brands,
        IRepository<Category> categories, IRepository<OrderItem> orderItems,
        IRepository<ProductVariant> variants, IRepository<ClothingDetails> clothing,
        IRepository<FragranceDetails> fragrance)
    {
        _products = products;
        _brands = brands;
        _categories = categories;
        _orderItems = orderItems;
        _variants = variants;
        _clothing = clothing;
        _fragrance = fragrance;
    }

    public Task<List<Product>> GetAllAsync() => _products.GetAllAsync();
    public Task<Product?> GetDetailsAsync(Guid id) => _products.GetWithDetailsAsync(id);
    public Task<List<Product>> GetByCategoryAsync(Guid id) => _products.GetByCategoryAsync(id);
    public Task<List<Product>> GetByBrandAsync(Guid id) => _products.GetByBrandAsync(id);

    public async Task<Product> CreateAsync(Product product)
    {
        await Validate(product);
        await _products.AddAsync(product);
        await _products.SaveAsync();
        return product;
    }
    public async Task<bool> UpdateAsync(Product product)
    {
        var existing = await _products.GetByIdAsync(product.Id);
        if (existing is null) return false;
        await Validate(product);

        existing.Name = product.Name;
        existing.Description = product.Description;
        existing.Price = product.Price;
        existing.BrandId = product.BrandId;
        existing.CategoryId = product.CategoryId;
        existing.Gender = product.Gender;
        existing.ImageUrl = product.ImageUrl;

        await _products.SaveAsync();
        return true;
    }

    public async Task<bool> DeleteAsync(Guid id)
    {
        var product = await _products.GetByIdAsync(id);
        if (product is null) return false;

        if ((await _orderItems.FindAsync(oi => oi.ProductId == id)).Any())
            throw new InvalidOperationException("Product is part of an order and cannot be deleted.");

        _products.Delete(product);
        await _products.SaveAsync();
        return true;
    }

    // ---------- Variants ----------

    public async Task<ProductVariant> AddVariantAsync(Guid productId, ProductVariant variant)
    {
        if (await _products.GetByIdAsync(productId) is null)
            throw new ArgumentException("Product not found.");
        if (string.IsNullOrWhiteSpace(variant.Size) && string.IsNullOrWhiteSpace(variant.Color))
            throw new ArgumentException("A variant needs a size or a color.");

        variant.ProductId = productId;
        await _variants.AddAsync(variant);
        await _variants.SaveAsync();
        return variant;
    }

    public async Task<bool> RemoveVariantAsync(Guid variantId)
    {
        var v = await _variants.GetByIdAsync(variantId);
        if (v is null) return false;
        _variants.Delete(v);
        await _variants.SaveAsync();
        return true;
    }

    // ---------- Clothing / Fragrance details ----------

    public async Task<bool> SetClothingDetailsAsync(Guid productId, ClothingDetails details)
    {
        if (await _products.GetByIdAsync(productId) is null) return false;
        if (string.IsNullOrWhiteSpace(details.Material))
            throw new ArgumentException("Material is required.");

        var existing = (await _clothing.FindAsync(c => c.ProductId == productId)).FirstOrDefault();
        if (existing is null)
        {
            details.ProductId = productId;
            await _clothing.AddAsync(details);
        }
        else
        {
            existing.Material = details.Material;
            existing.Fit = details.Fit;
            _clothing.Update(existing);
        }
        await _clothing.SaveAsync();
        return true;
    }

    public async Task<bool> SetFragranceDetailsAsync(Guid productId, FragranceDetails details)
    {
        if (await _products.GetByIdAsync(productId) is null) return false;
        if (string.IsNullOrWhiteSpace(details.FragranceFamily) ||
            string.IsNullOrWhiteSpace(details.TopNotes) ||
            string.IsNullOrWhiteSpace(details.Season))
            throw new ArgumentException("Family, top notes and season are required.");

        var existing = (await _fragrance.FindAsync(f => f.ProductId == productId)).FirstOrDefault();
        if (existing is null)
        {
            details.ProductId = productId;
            await _fragrance.AddAsync(details);
        }
        else
        {
            existing.FragranceFamily = details.FragranceFamily;
            existing.TopNotes = details.TopNotes;
            existing.MiddleNotes = details.MiddleNotes;
            existing.BaseNotes = details.BaseNotes;
            existing.Concentration = details.Concentration;
            existing.Season = details.Season;
            _fragrance.Update(existing);
        }
        await _fragrance.SaveAsync();
        return true;
    }

    // ---------- Validation ----------

    private async Task Validate(Product p)
    {
        if (string.IsNullOrWhiteSpace(p.Name)) throw new ArgumentException("Name is required.");
        if (p.Price <= 0) throw new ArgumentException("Price must be positive.");
        if (await _brands.GetByIdAsync(p.BrandId) is null) throw new ArgumentException("Brand not found.");
        if (await _categories.GetByIdAsync(p.CategoryId) is null) throw new ArgumentException("Category not found.");
    }
}