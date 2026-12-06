using e_commerce.Models.Data;
using e_commerce.Models.Entities;
using Microsoft.EntityFrameworkCore;
namespace e_commerce.Repositories;

public interface IProductRepository : IRepository<Product>
{
    Task<Product?> GetWithDetailsAsync(Guid id);
    Task<List<Product>> GetByCategoryAsync(Guid categoryId);
    Task<List<Product>> GetByBrandAsync(Guid brandId);
}
public class ProductRepository : Repository<Product>, IProductRepository
{
    public ProductRepository(AppDbContext c) : base(c) { }

    public Task<Product?> GetWithDetailsAsync(Guid id) =>
        _set.Include(p => p.Brand).Include(p => p.Category).Include(p => p.Variants)
            .Include(p => p.Images)
            .Include(p => p.ClothingDetails).Include(p => p.FragranceDetails)
            .FirstOrDefaultAsync(p => p.Id == id);

    public Task<List<Product>> GetByCategoryAsync(Guid categoryId) =>
        _set.Where(p => p.CategoryId == categoryId).ToListAsync();

    public Task<List<Product>> GetByBrandAsync(Guid brandId) =>
        _set.Where(p => p.BrandId == brandId).ToListAsync();
}

public interface IOrderRepository : IRepository<Order>
{
    Task<Order?> GetWithItemsAsync(Guid id);
    Task<List<Order>> GetByUserAsync(Guid userId);
}
public class OrderRepository : Repository<Order>, IOrderRepository
{
    public OrderRepository(AppDbContext c) : base(c) { }

    public Task<Order?> GetWithItemsAsync(Guid id) =>
        _set.Include(o => o.OrderItems).ThenInclude(oi => oi.ProductVariant)
            .FirstOrDefaultAsync(o => o.Id == id);

    public Task<List<Order>> GetByUserAsync(Guid userId) =>
        _set.Where(o => o.UserId == userId).OrderByDescending(o => o.OrderDate).ToListAsync();
}

public interface ICartRepository : IRepository<Cart>
{
    Task<Cart?> GetByUserIdAsync(Guid userId);
}
public class CartRepository : Repository<Cart>, ICartRepository
{
    public CartRepository(AppDbContext c) : base(c) { }

    public Task<Cart?> GetByUserIdAsync(Guid userId) =>
        _set.Include(c => c.CartItems)
                .ThenInclude(ci => ci.ProductVariant!)
                .ThenInclude(v => v.Product)
            .FirstOrDefaultAsync(c => c.UserId == userId);
}

public interface IWishListRepository : IRepository<WhishList>
{
    Task<WhishList?> GetByUserIdAsync(Guid userId);
}
public class WishListRepository : Repository<WhishList>, IWishListRepository
{
    public WishListRepository(AppDbContext c) : base(c) { }

    public Task<WhishList?> GetByUserIdAsync(Guid userId) =>
        _set.Include(w => w.Products).ThenInclude(wi => wi.Product)
            .FirstOrDefaultAsync(w => w.UserId == userId);
}