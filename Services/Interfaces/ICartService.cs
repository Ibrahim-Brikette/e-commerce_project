using e_commerce.Models.Entities;
namespace e_commerce.Services;

public interface ICartService
{
    Task<Cart> GetCartAsync(Guid userId);
    Task<Cart> AddItemAsync(Guid userId, Guid productVariantId, int quantity);
    Task<bool> UpdateQuantityAsync(Guid userId, Guid cartItemId, int quantity);
    Task<bool> RemoveItemAsync(Guid userId, Guid cartItemId);
    Task ClearAsync(Guid userId);
}
