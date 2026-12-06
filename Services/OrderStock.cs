using e_commerce.Models.Data;
using e_commerce.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace e_commerce.Services;

// Shared by OrderService (cancel) and PaymentService (unpaid card order expired or failed)
internal static class OrderStock
{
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
