using e_commerce.Models.Entities;
namespace e_commerce.Services;

public interface IWishListService
{
    Task<WhishList> GetWishListAsync(Guid userId);
    Task<WhishList> AddProductAsync(Guid userId, Guid productId);
    Task<bool> RemoveProductAsync(Guid userId, Guid productId);
    Task<bool> ContainsAsync(Guid userId, Guid productId);
    // Ids of the products in the user's wishlist (empty when there is none yet; creates nothing)
    Task<HashSet<Guid>> GetProductIdsAsync(Guid userId);
}