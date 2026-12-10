using e_commerce.Models.Data;
using e_commerce.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace e_commerce.Services;

// Shared by OrderService (cancel) and PaymentService (unpaid card order expired or failed)
internal static class OrderStock
{
    // Locks one variant's row until the transaction ends (PostgreSQL SELECT ... FOR UPDATE) and returns its stock.
    // Another checkout or order for the same variant waits here until this transaction commits: that is the "semaphore".
    // null: the variant does not exist.
    public static async Task<int?> LockAsync(AppDbContext db, Guid variantId)
    {
        var rows = await db.Database
            .SqlQuery<int>($"SELECT \"Stock\" AS \"Value\" FROM \"ProductVariants\" WHERE \"Id\" = {variantId} FOR UPDATE")
            .ToListAsync();
        return rows.Count == 0 ? null : rows[0];
    }

    // Units of this variant that OTHER customers are holding at checkout right now (see StockHoldService)
    public static Task<int> HeldByOthersAsync(AppDbContext db, Guid variantId, Guid userId)
    {
        var now = DateTime.UtcNow;
        return db.StockHolds
            .Where(h => h.ProductVariantId == variantId && h.UserId != userId && h.ExpiresAt > now)
            .SumAsync(h => h.Quantity);
    }

    // Puts the ordered quantities back into stock. Call it inside the same transaction that cancels the order.
    public static async Task RestockAsync(AppDbContext db, Order order)
    {
        foreach (var item in order.OrderItems)
        {
            var quantity = item.Quantity;
            await db.ProductVariants
                .Where(v => v.Id == item.ProductVariantId)
                .ExecuteUpdateAsync(s => s.SetProperty(v => v.Stock, v => v.Stock + quantity));
        }
    }
}
