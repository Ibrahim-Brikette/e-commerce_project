using e_commerce.Models.Data;
using e_commerce.Models.DTOs;
using e_commerce.Models.Entities;
using e_commerce.Models.ViewModels.Orders;
using Microsoft.EntityFrameworkCore;

namespace e_commerce.Services;

// Turns orders into what the pages show: the saved lines, plus the current photo of each product.
// Read-only. Who may see which order is decided by the controllers (IOrderService for the owner checks).
public interface IOrderViewService
{
    // One order, any owner (the caller has already checked the right to see it). Null if it does not exist.
    Task<OrderView?> GetAsync(Guid orderId, bool withCustomer = false);

    // The orders of one customer, newest first, with their lines
    Task<List<OrderView>> GetForUserAsync(Guid userId);
}

public class OrderViewService : IOrderViewService
{
    private readonly AppDbContext _db;
    public OrderViewService(AppDbContext db) => _db = db;

    public async Task<OrderView?> GetAsync(Guid orderId, bool withCustomer = false)
    {
        var order = await _db.Orders.AsNoTracking()
            .Include(o => o.OrderItems)
            .Include(o => o.User)
            .FirstOrDefaultAsync(o => o.Id == orderId);
        if (order is null) return null;

        var photos = await PhotosAsync(order.OrderItems.Select(i => i.ProductVariantId));
        return Map(order, photos, withCustomer);
    }

    public async Task<List<OrderView>> GetForUserAsync(Guid userId)
    {
        var orders = await _db.Orders.AsNoTracking()
            .Include(o => o.OrderItems)
            .Where(o => o.UserId == userId)
            .OrderByDescending(o => o.OrderDate)
            .Take(200)
            .ToListAsync();

        var photos = await PhotosAsync(orders.SelectMany(o => o.OrderItems).Select(i => i.ProductVariantId));
        return orders.Select(o => Map(o, photos, withCustomer: false)).ToList();
    }

    // variant id -> (product id, main photo URL). Variants deleted since the order are simply missing.
    private async Task<Dictionary<Guid, (Guid ProductId, string? Image)>> PhotosAsync(IEnumerable<Guid> variantIds)
    {
        var ids = variantIds.Distinct().ToList();
        if (ids.Count == 0) return new();

        var rows = await _db.ProductVariants.AsNoTracking()
            .Where(v => ids.Contains(v.Id))
            .Select(v => new
            {
                v.Id,
                v.ProductId,
                File = v.Product.Images.OrderByDescending(i => i.IsMain).ThenBy(i => i.SortOrder)
                    .Select(i => i.FileName).FirstOrDefault()
            })
            .ToListAsync();
        return rows.ToDictionary(r => r.Id, r => (r.ProductId, r.File is null ? null : ProductImageUrls.For(r.File)));
    }

    private static OrderView Map(Order o, Dictionary<Guid, (Guid ProductId, string? Image)> photos, bool withCustomer) => new()
    {
        Id = o.Id,
        OrderDate = o.OrderDate,
        Status = o.Status,
        PaymentStatus = o.PaymentStatus,
        PaymentMethod = o.PaymentMethod,
        PaidAt = o.PaidAt,
        Total = o.TotalAmount,
        Address = new ShippingAddressDto(o.ShippingStreet, o.ShippingCity, o.ShippingPostalCode, o.ShippingCountry),
        Lines = o.OrderItems.OrderBy(i => i.ProductName).Select(i =>
        {
            var found = photos.TryGetValue(i.ProductVariantId, out var p);
            return new OrderLineView(found ? p.ProductId : null, i.ProductName, i.VariantLabel,
                found ? p.Image : null, i.UnitPrice, i.Quantity, i.SubTotal);
        }).ToList(),
        UserId = o.UserId,
        // FullName is always filled (accounts made by an admin have no first/last name)
        CustomerName = withCustomer && o.User is not null
            ? (string.IsNullOrWhiteSpace(o.User.FullName) ? $"{o.User.FirstName} {o.User.LastName}".Trim() : o.User.FullName)
            : null,
        CustomerEmail = withCustomer ? o.User?.Email : null,
        CustomerPhone = withCustomer ? o.User?.PhoneNumber : null
    };
}
