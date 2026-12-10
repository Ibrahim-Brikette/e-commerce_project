using e_commerce.Hubs;
using e_commerce.Models.Data;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace e_commerce.Services;

// Tells the browsers watching some variants (product page, checkout) that their stock or holds changed.
// The message carries totals only, never who holds what. A failure here never breaks an order: it is only logged.
public interface IStockNotifier
{
    Task NotifyAsync(IEnumerable<Guid> variantIds);
}

// What the browsers receive (event "stock"): the page subtracts its own hold, if any, from "held"
public record StockMessage(Guid VariantId, int Stock, int Held, string? HeldUntil);

public class StockNotifier : IStockNotifier
{
    private readonly AppDbContext _db;
    private readonly IHubContext<StockHub> _hub;
    private readonly ILogger<StockNotifier> _logger;

    public StockNotifier(AppDbContext db, IHubContext<StockHub> hub, ILogger<StockNotifier> logger)
    {
        _db = db;
        _hub = hub;
        _logger = logger;
    }

    public async Task NotifyAsync(IEnumerable<Guid> variantIds)
    {
        var ids = variantIds.Distinct().ToList();
        if (ids.Count == 0) return;
        try
        {
            var now = DateTime.UtcNow;
            var stocks = await _db.ProductVariants.AsNoTracking().Where(v => ids.Contains(v.Id))
                .Select(v => new { v.Id, v.Stock }).ToListAsync();
            var holds = await _db.StockHolds.AsNoTracking().Where(h => ids.Contains(h.ProductVariantId) && h.ExpiresAt > now)
                .Select(h => new { h.ProductVariantId, h.Quantity, h.ExpiresAt }).ToListAsync();

            foreach (var s in stocks)
            {
                var held = holds.Where(h => h.ProductVariantId == s.Id).ToList();
                var message = new StockMessage(s.Id, s.Stock, held.Sum(h => h.Quantity),
                    StockHoldService.Iso(held.Count > 0 ? held.Max(h => h.ExpiresAt) : (DateTime?)null));
                await _hub.Clients.Group(StockHub.GroupFor(s.Id)).SendAsync("stock", message);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not send the live stock update");
        }
    }
}
