using e_commerce.Models.DTOs;
namespace e_commerce.Services;

// Catalog management (write side). Reading the catalog is ICatalogService.
// Permission checks happen in the controller; canManageStock tells the service whether the caller
// may set stock while creating variants.
public interface IProductService
{
    Task<Guid> CreateAsync(ProductCreateRequest request, bool canManageStock);
    Task UpdateAsync(Guid productId, ProductUpdateRequest request);
    Task SetActiveAsync(Guid productId, bool isActive);
    Task DeleteAsync(Guid productId);

    Task<VariantDto> AddVariantAsync(Guid productId, VariantCreateRequest request, bool canManageStock);
    Task<VariantDto> UpdateVariantAsync(Guid productId, Guid variantId, VariantUpdateRequest request);
    Task DeleteVariantAsync(Guid productId, Guid variantId);
    Task<VariantDto> UpdateStockAsync(Guid productId, Guid variantId, StockUpdateRequest request);

    Task SetClothingDetailsAsync(Guid productId, ClothingDetailsDto details);
    Task RemoveClothingDetailsAsync(Guid productId);
    Task SetFragranceDetailsAsync(Guid productId, FragranceDetailsDto details);
    Task RemoveFragranceDetailsAsync(Guid productId);
}
