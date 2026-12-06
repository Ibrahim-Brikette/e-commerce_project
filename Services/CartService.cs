using e_commerce.Exceptions;
using e_commerce.Models.Entities;
using e_commerce.Repositories;
using Microsoft.EntityFrameworkCore;
using e_commerce.Models.Data;
namespace e_commerce.Services;

// Cart lines point to a variant (the exact size / colour). Stock is checked when adding and
// changing quantities, but only reserved (reduced) when the order is placed.
public class CartService : ICartService
{
    private readonly ICartRepository _carts;
    private readonly IRepository<CartItem> _items;
    private readonly AppDbContext _db;

    public CartService(ICartRepository carts, IRepository<CartItem> items, AppDbContext db)
    {
        _carts = carts;
        _items = items;
        _db = db;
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

    public async Task<Cart> AddItemAsync(Guid userId, Guid productVariantId, int quantity)
    {
        if (quantity <= 0) throw new ArgumentException("Quantity must be positive.");

        var variant = await LoadBuyableVariantAsync(productVariantId);

        var cart = await GetCartAsync(userId);
        var existing = cart.CartItems.FirstOrDefault(i => i.ProductVariantId == productVariantId);
        var newQuantity = (existing?.Quantity ?? 0) + quantity;
        EnsureInStock(variant, newQuantity);

        if (existing is not null)
        {
            existing.Quantity = newQuantity;
        }
        else
        {
            await _items.AddAsync(new CartItem
            {
                CartId = cart.Id,
                ProductVariantId = productVariantId,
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
        {
            _items.Delete(item);
        }
        else
        {
            var variant = await LoadBuyableVariantAsync(item.ProductVariantId);
            EnsureInStock(variant, quantity);
            item.Quantity = quantity;
        }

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

    // The variant must exist and both it and its product must be on sale
    private async Task<ProductVariant> LoadBuyableVariantAsync(Guid productVariantId)
    {
        var variant = await _db.ProductVariants
            .Include(v => v.Product)
            .FirstOrDefaultAsync(v => v.Id == productVariantId);

        if (variant is null)
            throw new NotFoundException("Product variant not found.");
        if (!variant.IsActive || !variant.Product.IsActive)
            throw new BusinessRuleException("This product is not available.");

        return variant;
    }

    private static void EnsureInStock(ProductVariant variant, int wantedQuantity)
    {
        if (wantedQuantity > variant.Stock)
            throw new BusinessRuleException(variant.Stock == 0
                ? $"{variant.Product.Name} ({variant.Label}) is out of stock."
                : $"Only {variant.Stock} left of {variant.Product.Name} ({variant.Label}).");
    }
}
