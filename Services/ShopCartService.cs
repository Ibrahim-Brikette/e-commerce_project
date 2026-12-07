using System.Text.Json;
using e_commerce.Exceptions;
using e_commerce.Infrastructure;
using e_commerce.Models.Data;
using e_commerce.Models.DTOs;
using e_commerce.Models.Entities;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace e_commerce.Services;

// One line of the cart page
public record ShopCartLine(
    Guid VariantId,
    Guid ProductId,
    string ProductName,
    string BrandName,
    string VariantLabel,
    bool ShowVariant,         // false for the automatic "Default" variant
    string? ImageUrl,
    decimal UnitPrice,
    int Quantity,
    int Stock,
    bool Available,           // product and variant are still on sale
    string? Warning)          // "Only 2 left", "No longer available"...
{
    public decimal LineTotal => Available ? UnitPrice * Quantity : 0;
}

public record ShopCart(List<ShopCartLine> Lines)
{
    public int Count => Lines.Where(l => l.Available).Sum(l => l.Quantity);
    public decimal Total => Lines.Sum(l => l.LineTotal);
    public bool HasProblems => Lines.Any(l => l.Warning is not null);
    public bool IsEmpty => Lines.Count == 0;
}

// The cart of the PAGES, for everyone:
//   - logged-in user: the cart saved in the database (same CartService as /api/cart)
//   - visitor without an account: a cookie holding only variant ids and quantities (never prices),
//     encrypted and signed with ASP.NET Data Protection so it cannot be read or changed by hand
// When the visitor logs in, MergeGuestCartAsync moves the cookie cart into the account's cart.
public interface IShopCartService
{
    Task<ShopCart> GetAsync();
    Task<int> CountAsync();
    Task AddAsync(Guid variantId, int quantity);
    Task UpdateAsync(Guid variantId, int quantity);   // 0 = remove
    Task RemoveAsync(Guid variantId);
    // Returns a message when something could not be moved completely (e.g. stock dropped), else null
    Task<string?> MergeGuestCartAsync(Guid userId);
}

public class ShopCartService : IShopCartService
{
    public const string CookieName = "cart";
    private const int MaxLines = 50;
    private const int MaxQuantityPerLine = 99;

    private readonly IHttpContextAccessor _http;
    private readonly AppDbContext _db;
    private readonly ICartService _carts;
    private readonly IDataProtector _protector;
    private readonly ILogger<ShopCartService> _logger;

    public ShopCartService(IHttpContextAccessor http, AppDbContext db, ICartService carts,
        IDataProtectionProvider protection, ILogger<ShopCartService> logger)
    {
        _http = http;
        _db = db;
        _carts = carts;
        _protector = protection.CreateProtector("GuestCart.v1");
        _logger = logger;
    }

    private HttpContext Context => _http.HttpContext ?? throw new InvalidOperationException("No HTTP request.");
    private Guid? UserId => Context.User.GetUserId();

    // ---------------------------------------------------------------- read

    public async Task<ShopCart> GetAsync()
    {
        var wanted = await WantedAsync();   // variant id -> quantity, from the database or the cookie
        if (wanted.Count == 0) return new ShopCart(new List<ShopCartLine>());

        var ids = wanted.Select(w => w.VariantId).ToList();
        var variants = await _db.ProductVariants.AsNoTracking()
            .Where(v => ids.Contains(v.Id))
            .Select(v => new
            {
                v.Id, v.Size, v.Color, v.Description, v.Stock, v.IsActive, v.Price,
                ProductId = v.Product.Id,
                ProductName = v.Product.Name,
                ProductPrice = v.Product.Price,
                ProductActive = v.Product.IsActive,
                BrandName = v.Product.Brand.Name,
                Image = v.Product.Images.OrderByDescending(i => i.IsMain).ThenBy(i => i.SortOrder)
                    .Select(i => i.FileName).FirstOrDefault()
            })
            .ToListAsync();

        var lines = new List<ShopCartLine>();
        foreach (var (variantId, quantity) in wanted)
        {
            var v = variants.FirstOrDefault(x => x.Id == variantId);
            if (v is null) continue;   // deleted: just drop it

            var label = new ProductVariant { Size = v.Size, Color = v.Color, Description = v.Description }.Label;
            var available = v.IsActive && v.ProductActive && v.Stock > 0;
            string? warning = !v.IsActive || !v.ProductActive ? "No longer available"
                : v.Stock == 0 ? "Out of stock"
                : quantity > v.Stock ? $"Only {v.Stock} left: lower the quantity"
                : null;

            lines.Add(new ShopCartLine(
                v.Id, v.ProductId, v.ProductName, v.BrandName, label,
                label != ProductVariant.DefaultDescription,
                v.Image is null ? null : ProductImageUrls.For(v.Image),
                v.Price ?? v.ProductPrice, quantity, v.Stock, available, warning));
        }
        return new ShopCart(lines);
    }

    public async Task<int> CountAsync()
    {
        if (UserId is Guid userId)
            return await _db.CartItems.Where(i => i.Cart.UserId == userId).SumAsync(i => (int?)i.Quantity) ?? 0;
        return ReadCookie().Sum(l => l.Q);
    }

    // ---------------------------------------------------------------- change

    public async Task AddAsync(Guid variantId, int quantity)
    {
        if (quantity <= 0) throw new ArgumentException("Quantity must be at least 1.");
        if (UserId is Guid userId)
        {
            await _carts.AddItemAsync(userId, variantId, quantity);   // same rules as /api/cart
            return;
        }

        var lines = ReadCookie();
        var line = lines.FirstOrDefault(l => l.V == variantId);
        var newQuantity = (line?.Q ?? 0) + quantity;
        await EnsureBuyableAsync(variantId, newQuantity);

        if (line is null)
        {
            if (lines.Count >= MaxLines) throw new BusinessRuleException($"A cart can hold at most {MaxLines} different products.");
            lines.Add(new CookieLine(variantId, newQuantity));
        }
        else
        {
            line.Q = newQuantity;
        }
        WriteCookie(lines);
    }

    public async Task UpdateAsync(Guid variantId, int quantity)
    {
        if (quantity <= 0)
        {
            await RemoveAsync(variantId);
            return;
        }
        if (UserId is Guid userId)
        {
            var item = await _db.CartItems.AsNoTracking()
                .FirstOrDefaultAsync(i => i.Cart.UserId == userId && i.ProductVariantId == variantId);
            if (item is not null) await _carts.UpdateQuantityAsync(userId, item.Id, quantity);
            return;
        }

        var lines = ReadCookie();
        var line = lines.FirstOrDefault(l => l.V == variantId);
        if (line is null) return;
        await EnsureBuyableAsync(variantId, quantity);
        line.Q = quantity;
        WriteCookie(lines);
    }

    public async Task RemoveAsync(Guid variantId)
    {
        if (UserId is Guid userId)
        {
            var item = await _db.CartItems.AsNoTracking()
                .FirstOrDefaultAsync(i => i.Cart.UserId == userId && i.ProductVariantId == variantId);
            if (item is not null) await _carts.RemoveItemAsync(userId, item.Id);
            return;
        }
        var lines = ReadCookie();
        lines.RemoveAll(l => l.V == variantId);
        WriteCookie(lines);
    }

    public async Task<string?> MergeGuestCartAsync(Guid userId)
    {
        var guest = ReadCookie();
        if (guest.Count == 0) return null;

        var adjusted = false;
        var existing = await _db.CartItems.AsNoTracking()
            .Where(i => i.Cart.UserId == userId)
            .ToDictionaryAsync(i => i.ProductVariantId, i => i.Quantity);
        var stocks = await _db.ProductVariants.AsNoTracking()
            .Where(v => guest.Select(g => g.V).Contains(v.Id) && v.IsActive && v.Product.IsActive)
            .ToDictionaryAsync(v => v.Id, v => v.Stock);

        foreach (var line in guest)
        {
            // Never more than the stock, counting what the account's cart already holds
            var already = existing.GetValueOrDefault(line.V);
            var room = stocks.GetValueOrDefault(line.V) - already;
            var quantity = Math.Min(line.Q, Math.Max(0, room));
            if (quantity < line.Q) adjusted = true;
            if (quantity == 0) continue;
            try
            {
                await _carts.AddItemAsync(userId, line.V, quantity);
            }
            catch (Exception ex) when (ex is BusinessRuleException or NotFoundException or ArgumentException)
            {
                adjusted = true;
                _logger.LogInformation("Guest cart line {VariantId} not merged: {Reason}", line.V, ex.Message);
            }
        }

        ClearCookie();
        return adjusted
            ? "Your cart was added to your account. Some quantities were lowered because of the stock."
            : null;
    }

    // ---------------------------------------------------------------- helpers

    private async Task<List<(Guid VariantId, int Quantity)>> WantedAsync()
    {
        if (UserId is Guid userId)
            return (await _db.CartItems.AsNoTracking()
                    .Where(i => i.Cart.UserId == userId)
                    .OrderBy(i => i.Id)
                    .Select(i => new { i.ProductVariantId, i.Quantity })
                    .ToListAsync())
                .Select(i => (i.ProductVariantId, i.Quantity)).ToList();
        return ReadCookie().Select(l => (l.V, l.Q)).ToList();
    }

    // Same rules as CartService: product and variant on sale, enough stock
    private async Task EnsureBuyableAsync(Guid variantId, int quantity)
    {
        if (quantity > MaxQuantityPerLine) throw new BusinessRuleException($"At most {MaxQuantityPerLine} of one product.");
        var v = await _db.ProductVariants.AsNoTracking()
            .Where(x => x.Id == variantId)
            .Select(x => new { x.IsActive, ProductActive = x.Product.IsActive, x.Stock })
            .FirstOrDefaultAsync()
            ?? throw new NotFoundException("Product variant not found.");
        if (!v.IsActive || !v.ProductActive) throw new BusinessRuleException("This product is not available.");
        if (v.Stock < quantity)
            throw new BusinessRuleException(v.Stock == 0 ? "This product is out of stock." : $"Only {v.Stock} left in stock.");
    }

    private sealed class CookieLine
    {
        public CookieLine() { }
        public CookieLine(Guid v, int q) { V = v; Q = q; }
        public Guid V { get; set; }   // variant id
        public int Q { get; set; }    // quantity
    }

    private List<CookieLine> ReadCookie()
    {
        var raw = Context.Request.Cookies[CookieName];
        if (string.IsNullOrEmpty(raw)) return new List<CookieLine>();
        try
        {
            var json = _protector.Unprotect(raw);
            return (JsonSerializer.Deserialize<List<CookieLine>>(json) ?? new List<CookieLine>())
                .Where(l => l.Q > 0).Take(MaxLines).ToList();
        }
        catch (Exception ex)
        {
            // Changed by hand, or made with an old key: start again with an empty cart
            _logger.LogInformation("Guest cart cookie ignored: {Reason}", ex.Message);
            return new List<CookieLine>();
        }
    }

    private void WriteCookie(List<CookieLine> lines)
    {
        if (lines.Count == 0) { ClearCookie(); return; }
        Context.Response.Cookies.Append(CookieName, _protector.Protect(JsonSerializer.Serialize(lines)), new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Lax,
            IsEssential = true,
            Expires = DateTimeOffset.UtcNow.AddDays(30)
        });
    }

    private void ClearCookie() => Context.Response.Cookies.Delete(CookieName, new CookieOptions { Secure = true, SameSite = SameSiteMode.Lax });
}
