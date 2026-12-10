using e_commerce.Models.Data;
using e_commerce.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace e_commerce.Services;

// The stock of one variant as one customer sees it.
//   Stock          units in the warehouse (orders already placed are taken off)
//   HeldByOthers   units other customers are checking out right now
//   HeldByMe       units this customer holds (0 for visitors)
//   OthersUntil    when the last hold of the other customers ends, at the latest
public record StockState(Guid VariantId, int Stock, int HeldByOthers, int HeldByMe, DateTime? OthersUntil, DateTime? MyUntil)
{
    public int Available => Math.Max(0, Stock - HeldByOthers);
    // In stock, but every unit is being bought by someone else: "please wait"
    public bool HeldByOtherCustomer => Stock > 0 && Available == 0;
}

// One line of the checkout after HoldCartAsync: reserved for me until MyUntil, or blocked by another customer
public record CheckoutHold(Guid VariantId, bool Reserved, DateTime? MyUntil, int Available, DateTime? OthersUntil);

public interface IStockHoldService
{
    // Called when a customer opens the checkout: holds each cart line for HoldMinutes if enough is available.
    Task<Dictionary<Guid, CheckoutHold>> HoldCartAsync(Guid userId, IReadOnlyList<(Guid VariantId, int Quantity)> lines);
    // How the stock looks to this customer (userId null = visitor), for the product page
    Task<Dictionary<Guid, StockState>> GetStatesAsync(IEnumerable<Guid> variantIds, Guid? userId);
    // Removes the holds that have expired; returns the variants that changed (to tell the people watching them)
    Task<List<Guid>> SweepExpiredAsync(CancellationToken cancellationToken = default);
}

public class StockHoldService : IStockHoldService
{
    public const int HoldMinutes = 5;

    // "2026-12-09T16:30:00.123Z": a UTC time every browser reads (the pages count down to it)
    public static string? Iso(DateTime? utc) => utc is null ? null
        : DateTime.SpecifyKind(utc.Value, DateTimeKind.Utc).ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture);

    private readonly AppDbContext _db;
    private readonly IStockNotifier _notifier;

    public StockHoldService(AppDbContext db, IStockNotifier notifier)
    {
        _db = db;
        _notifier = notifier;
    }

    // The "semaphore": the variant's row is locked (SELECT ... FOR UPDATE) while its holds are counted and changed,
    // so two customers opening the checkout at the same moment for the last unit cannot both get it.
    // Variants are locked in the same order (by id) every time, so two checkouts never wait for each other forever.
    public async Task<Dictionary<Guid, CheckoutHold>> HoldCartAsync(Guid userId, IReadOnlyList<(Guid VariantId, int Quantity)> lines)
    {
        var now = DateTime.UtcNow;
        var wanted = lines.GroupBy(l => l.VariantId).ToDictionary(g => g.Key, g => g.Sum(l => l.Quantity));
        var ids = wanted.Keys.OrderBy(id => id).ToList();
        var result = new Dictionary<Guid, CheckoutHold>();
        var changed = new HashSet<Guid>();

        await using var transaction = await _db.Database.BeginTransactionAsync();

        // My holds on products that left my cart are given back
        var dropped = await _db.StockHolds.Where(h => h.UserId == userId && !ids.Contains(h.ProductVariantId)).ToListAsync();
        foreach (var h in dropped) { changed.Add(h.ProductVariantId); _db.StockHolds.Remove(h); }

        foreach (var id in ids)
        {
            var stock = await OrderStock.LockAsync(_db, id);
            if (stock is null) continue;   // the variant was deleted: the cart page reports it

            var holds = await _db.StockHolds.Where(h => h.ProductVariantId == id).ToListAsync();
            var myRow = holds.FirstOrDefault(h => h.UserId == userId);   // mine, still running or expired
            foreach (var expired in holds.Where(h => h.ExpiresAt <= now && h != myRow)) { changed.Add(id); _db.StockHolds.Remove(expired); }
            var others = holds.Where(h => h.UserId != userId && h.ExpiresAt > now).ToList();
            var available = stock.Value - others.Sum(h => h.Quantity);
            DateTime? othersUntil = others.Count > 0 ? others.Max(h => h.ExpiresAt) : (DateTime?)null;

            if (available >= wanted[id])
            {
                if (myRow is null)
                {
                    myRow = new StockHold { ProductVariantId = id, UserId = userId };
                    _db.StockHolds.Add(myRow);
                }
                if (myRow.ExpiresAt <= now)
                {
                    // A new hold, or my old one had ended (the same row is reused: one row per customer and variant).
                    // A hold is never renewed while it runs: after 5 minutes it ends, and the customer
                    // gets a new one only if the item is still free at that moment.
                    myRow.CreatedAt = now;
                    myRow.ExpiresAt = now.AddMinutes(HoldMinutes);
                    myRow.Quantity = wanted[id];
                    changed.Add(id);
                }
                else if (myRow.Quantity != wanted[id])
                {
                    myRow.Quantity = wanted[id];
                    changed.Add(id);
                }
                result[id] = new CheckoutHold(id, true, myRow.ExpiresAt, available, othersUntil);
            }
            else
            {
                // Not enough for me while others hold it: I keep nothing, the page tells me to wait
                if (myRow is not null) { _db.StockHolds.Remove(myRow); changed.Add(id); }
                result[id] = new CheckoutHold(id, false, null, available, othersUntil);
            }
        }

        await _db.SaveChangesAsync();
        await transaction.CommitAsync();
        await _notifier.NotifyAsync(changed);
        return result;
    }

    public async Task<Dictionary<Guid, StockState>> GetStatesAsync(IEnumerable<Guid> variantIds, Guid? userId)
    {
        var ids = variantIds.Distinct().ToList();
        var now = DateTime.UtcNow;
        var stocks = await _db.ProductVariants.AsNoTracking().Where(v => ids.Contains(v.Id))
            .Select(v => new { v.Id, v.Stock }).ToListAsync();
        var holds = await _db.StockHolds.AsNoTracking().Where(h => ids.Contains(h.ProductVariantId) && h.ExpiresAt > now)
            .Select(h => new { h.ProductVariantId, h.UserId, h.Quantity, h.ExpiresAt }).ToListAsync();

        return stocks.ToDictionary(s => s.Id, s =>
        {
            var others = holds.Where(h => h.ProductVariantId == s.Id && h.UserId != userId).ToList();
            var mine = holds.Where(h => h.ProductVariantId == s.Id && userId != null && h.UserId == userId).ToList();
            return new StockState(s.Id, s.Stock, others.Sum(h => h.Quantity), mine.Sum(h => h.Quantity),
                others.Count > 0 ? others.Max(h => h.ExpiresAt) : (DateTime?)null,
                mine.Count > 0 ? mine.Max(h => h.ExpiresAt) : (DateTime?)null);
        });
    }

    public async Task<List<Guid>> SweepExpiredAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var variants = await _db.StockHolds.Where(h => h.ExpiresAt <= now)
            .Select(h => h.ProductVariantId).Distinct().ToListAsync(cancellationToken);
        if (variants.Count == 0) return variants;

        await _db.StockHolds.Where(h => h.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken);
        await _notifier.NotifyAsync(variants);
        return variants;
    }
}
