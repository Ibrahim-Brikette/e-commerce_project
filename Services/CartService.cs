using e_commerce.Models.Entities;
using e_commerce.Repositories;
namespace e_commerce.Services;

public class CartService : ICartService
{
    private readonly ICartRepository _carts;
    private readonly IRepository<CartItem> _items;
    private readonly IRepository<Product> _products;

    public CartService(ICartRepository carts, IRepository<CartItem> items, IRepository<Product> products)
    {
        _carts = carts;
        _items = items;
        _products = products;
    }

    // Returns the user's cart, creating an empty one if none exists.
    public async Task<Cart> GetCartAsync(Guid userId)
    {
        var cart = await _carts.GetByUserIdAsync(userId);
        if (cart is not null) return cart;

        cart = new Cart
        {
            UserId = userId,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        await _carts.AddAsync(cart);
        await _carts.SaveAsync();
        return cart;
    }

    public async Task<Cart> AddItemAsync(Guid userId, Guid productId, int quantity)
    {
        if (quantity <= 0) throw new ArgumentException("Quantity must be positive.");
        if (await _products.GetByIdAsync(productId) is null)
            throw new ArgumentException("Product not found.");

        var cart = await GetCartAsync(userId);
        var existing = cart.CartItems.FirstOrDefault(i => i.ProductId == productId);

        if (existing is not null)
        {
            existing.Quantity += quantity;
        }
        else
        {
            await _items.AddAsync(new CartItem
            {
                CartId = cart.Id,
                ProductId = productId,
                Quantity = quantity
            });
        }

        cart.UpdatedAt = DateTime.UtcNow;
        await _carts.SaveAsync();
        return (await _carts.GetByUserIdAsync(userId))!;
    }

    public async Task<bool> UpdateQuantityAsync(Guid userId, Guid cartItemId, int quantity)
    {
        var cart = await _carts.GetByUserIdAsync(userId);
        var item = cart?.CartItems.FirstOrDefault(i => i.Id == cartItemId);
        if (cart is null || item is null) return false;

        if (quantity <= 0)
            _items.Delete(item);
        else
            item.Quantity = quantity;

        cart.UpdatedAt = DateTime.UtcNow;
        await _carts.SaveAsync();
        return true;
    }

    public async Task<bool> RemoveItemAsync(Guid userId, Guid cartItemId)
    {
        var cart = await _carts.GetByUserIdAsync(userId);
        var item = cart?.CartItems.FirstOrDefault(i => i.Id == cartItemId);
        if (cart is null || item is null) return false;

        _items.Delete(item);
        cart.UpdatedAt = DateTime.UtcNow;
        await _carts.SaveAsync();
        return true;
    }

    public async Task ClearAsync(Guid userId)
    {
        var cart = await _carts.GetByUserIdAsync(userId);
        if (cart is null) return;

        foreach (var item in cart.CartItems.ToList())
            _items.Delete(item);

        cart.UpdatedAt = DateTime.UtcNow;
        await _carts.SaveAsync();
    }
}