using e_commerce.Models.Entities;
using e_commerce.Repositories;
namespace e_commerce.Services;

public class WishListService : IWishListService
{
    private readonly IWishListRepository _wishLists;
    private readonly IRepository<WhishItem> _items;
    private readonly IRepository<Product> _products;

    public WishListService(IWishListRepository wishLists, IRepository<WhishItem> items,
        IRepository<Product> products)
    {
        _wishLists = wishLists;
        _items = items;
        _products = products;
    }
    public async Task<WhishList> GetWishListAsync(Guid userId)
    {
        var list = await _wishLists.GetByUserIdAsync(userId);
        if (list is not null) return list;

        list = new WhishList { UserId = userId, CreatedAt = DateTime.UtcNow };
        await _wishLists.AddAsync(list);
        await _wishLists.SaveAsync();
        return list;
    }

    public async Task<WhishList> AddProductAsync(Guid userId, Guid productId)
    {
        if (await _products.GetByIdAsync(productId) is null)
            throw new ArgumentException("Product not found.");

        var list = await GetWishListAsync(userId);

        // already in the list: nothing to do
        if (list.Products.Any(i => i.ProductId == productId)) return list;

        await _items.AddAsync(new WhishItem
        {
            WhishListId = list.Id,
            ProductId = productId,
            AddedAt = DateTime.UtcNow
        });
        await _wishLists.SaveAsync();

        return (await _wishLists.GetByUserIdAsync(userId))!;
    }

    public async Task<bool> RemoveProductAsync(Guid userId, Guid productId)
    {
        var list = await _wishLists.GetByUserIdAsync(userId);
        var item = list?.Products.FirstOrDefault(i => i.ProductId == productId);
        if (item is null) return false;

        _items.Delete(item);
        await _wishLists.SaveAsync();
        return true;
    }

    public async Task<bool> ContainsAsync(Guid userId, Guid productId)
    {
        var list = await _wishLists.GetByUserIdAsync(userId);
        return list?.Products.Any(i => i.ProductId == productId) ?? false;
    }

    public async Task<HashSet<Guid>> GetProductIdsAsync(Guid userId)
    {
        var list = await _wishLists.GetByUserIdAsync(userId);
        return list is null ? new HashSet<Guid>() : list.Products.Select(i => i.ProductId).ToHashSet();
    }
}
