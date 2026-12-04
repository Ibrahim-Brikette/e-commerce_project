using e_commerce.Models.Entities;
namespace e_commerce.Services;

public interface IProductService
{
    Task<List<Product>> GetAllAsync();
    Task<Product?> GetDetailsAsync(Guid id);
    Task<List<Product>> GetByCategoryAsync(Guid categoryId);
    Task<List<Product>> GetByBrandAsync(Guid brandId);
    Task<Product> CreateAsync(Product product);
    Task<bool> UpdateAsync(Product product);
    Task<bool> DeleteAsync(Guid id);

    Task<ProductVariant> AddVariantAsync(Guid productId, ProductVariant variant);
    Task<bool> RemoveVariantAsync(Guid variantId);
    Task<bool> SetClothingDetailsAsync(Guid productId, ClothingDetails details);
    Task<bool> SetFragranceDetailsAsync(Guid productId, FragranceDetails details);
}