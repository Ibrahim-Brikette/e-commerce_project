using e_commerce.Models.Data;
using e_commerce.Models.DTOs;
using e_commerce.Models.Entities.Enums;
using Microsoft.EntityFrameworkCore;

namespace e_commerce.Services;

// ---------- What the /Manage dashboard and user pages show ----------

public record DashboardOrderStats(
    int TodayCount, decimal TodayTotal,       // placed today (cancelled ones excluded)
    int ToConfirm,                            // Pending
    int ToShip,                               // Confirmed
    int OutForDelivery,                       // Shipped
    decimal CashToCollect,                    // shipped cash orders not paid yet
    decimal Last30DaysTotal, int Last30DaysCount);

public record LowStockRow(Guid ProductId, string ProductName, string VariantLabel, int Stock);

public record DashboardProductStats(int Visible, int Hidden, int OutOfStockVariants, List<LowStockRow> LowStock);

public class UserSearchQuery
{
    public string? Search { get; set; }        // part of the name, email, username or phone
    public string? Role { get; set; }          // only users with this role
    public string? Status { get; set; }        // banned | locked | unverified
    public int Page { get; set; } = 1;
}

public record UserRow(
    Guid Id, string FullName, string? Email, string? UserName, string? Phone, bool EmailConfirmed,
    bool IsBanned, bool IsLocked, List<string> Roles, int OrderCount);

public record UserDetails(UserRow User, int AddressCount, decimal OrdersTotal, DateTimeOffset? LockoutEnd, int FailedLogins);

// Read-only queries for the /Manage pages (dashboard numbers, user list). Changes go through the existing
// services (OrderService, AuthService, AccessControlService), the same as the API.
public interface IManageReadService
{
    Task<DashboardOrderStats> OrderStatsAsync();
    Task<DashboardProductStats> ProductStatsAsync(int lowStockLimit = 3);
    Task<PagedResult<UserRow>> SearchUsersAsync(UserSearchQuery query, int pageSize = 25);
    Task<UserDetails?> GetUserAsync(Guid userId);
    Task<List<string>> RoleNamesAsync();
}

public class ManageReadService : IManageReadService
{
    private readonly AppDbContext _db;
    public ManageReadService(AppDbContext db) => _db = db;

    public async Task<DashboardOrderStats> OrderStatsAsync()
    {
        // "Today" in the shop's time zone (the server's local time), stored dates are UTC
        var todayStart = DateTime.Today.ToUniversalTime();
        var since30 = DateTime.UtcNow.AddDays(-30);
        var orders = _db.Orders.AsNoTracking();
        var live = orders.Where(o => o.Status != OrderStatus.Cancelled);

        return new DashboardOrderStats(
            await live.CountAsync(o => o.OrderDate >= todayStart),
            await live.Where(o => o.OrderDate >= todayStart).SumAsync(o => (decimal?)o.TotalAmount) ?? 0,
            await orders.CountAsync(o => o.Status == OrderStatus.Pending),
            await orders.CountAsync(o => o.Status == OrderStatus.Confirmed),
            await orders.CountAsync(o => o.Status == OrderStatus.Shipped),
            await orders.Where(o => o.Status == OrderStatus.Shipped && o.PaymentMethod == PaymentMethod.Cash
                                    && o.PaymentStatus == PaymentStatus.Pending)
                .SumAsync(o => (decimal?)o.TotalAmount) ?? 0,
            await live.Where(o => o.OrderDate >= since30).SumAsync(o => (decimal?)o.TotalAmount) ?? 0,
            await live.CountAsync(o => o.OrderDate >= since30));
    }

    public async Task<DashboardProductStats> ProductStatsAsync(int lowStockLimit = 3)
    {
        var products = _db.Products.AsNoTracking();
        var onSale = _db.ProductVariants.AsNoTracking().Where(v => v.IsActive && v.Product.IsActive);

        var low = await onSale.Where(v => v.Stock <= lowStockLimit)
            .OrderBy(v => v.Stock).ThenBy(v => v.Product.Name)
            .Take(10)
            .Select(v => new { v.ProductId, v.Product.Name, v.Size, v.Color, v.Description, v.Stock })
            .ToListAsync();

        return new DashboardProductStats(
            await products.CountAsync(p => p.IsActive),
            await products.CountAsync(p => !p.IsActive),
            await onSale.CountAsync(v => v.Stock == 0),
            low.Select(v => new LowStockRow(v.ProductId, v.Name, Label(v.Size, v.Color, v.Description), v.Stock)).ToList());
    }

    public async Task<PagedResult<UserRow>> SearchUsersAsync(UserSearchQuery q, int pageSize = 25)
    {
        var users = _db.Users.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var pattern = "%" + q.Search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            users = users.Where(u =>
                EF.Functions.ILike(u.Email!, pattern, "\\") || EF.Functions.ILike(u.FullName, pattern, "\\")
                || EF.Functions.ILike(u.UserName!, pattern, "\\") || (u.PhoneNumber != null && EF.Functions.ILike(u.PhoneNumber, pattern, "\\")));
        }
        if (!string.IsNullOrWhiteSpace(q.Role))
        {
            var roleId = await _db.Roles.Where(r => r.Name == q.Role).Select(r => (Guid?)r.Id).FirstOrDefaultAsync();
            users = users.Where(u => _db.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == roleId));
        }
        var now = DateTimeOffset.UtcNow;
        users = q.Status switch
        {
            "banned" => users.Where(u => u.IsBanned),
            "locked" => users.Where(u => u.LockoutEnd != null && u.LockoutEnd > now),
            "unverified" => users.Where(u => !u.EmailConfirmed),
            _ => users
        };

        var total = await users.CountAsync();
        var page = Math.Max(1, q.Page);
        var rows = await users.OrderBy(u => u.Email)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(u => new
            {
                u.Id, u.FullName, u.Email, u.UserName, u.PhoneNumber, u.EmailConfirmed, u.IsBanned, u.LockoutEnd,
                Orders = u.Orders.Count
            })
            .ToListAsync();

        var roles = await RolesOfAsync(rows.Select(r => r.Id).ToList());
        var items = rows.Select(r => new UserRow(r.Id, r.FullName, r.Email, r.UserName, r.PhoneNumber, r.EmailConfirmed,
            r.IsBanned, r.LockoutEnd > now, roles.GetValueOrDefault(r.Id) ?? new(), r.Orders)).ToList();
        return new PagedResult<UserRow>(items, page, pageSize, total);
    }

    public async Task<UserDetails?> GetUserAsync(Guid userId)
    {
        var u = await _db.Users.AsNoTracking().FirstOrDefaultAsync(x => x.Id == userId);
        if (u is null) return null;

        var roles = await RolesOfAsync(new List<Guid> { userId });
        var orders = _db.Orders.AsNoTracking().Where(o => o.UserId == userId);
        var row = new UserRow(u.Id, u.FullName, u.Email, u.UserName, u.PhoneNumber, u.EmailConfirmed, u.IsBanned,
            u.LockoutEnd > DateTimeOffset.UtcNow, roles.GetValueOrDefault(userId) ?? new(), await orders.CountAsync());

        return new UserDetails(row,
            await _db.Set<Models.Entities.Adress>().CountAsync(a => a.UserId == userId),
            await orders.Where(o => o.Status != OrderStatus.Cancelled).SumAsync(o => (decimal?)o.TotalAmount) ?? 0,
            u.LockoutEnd, u.AccessFailedCount);
    }

    public Task<List<string>> RoleNamesAsync() =>
        _db.Roles.AsNoTracking().OrderBy(r => r.Name).Select(r => r.Name!).ToListAsync();

    private async Task<Dictionary<Guid, List<string>>> RolesOfAsync(List<Guid> userIds)
    {
        var pairs = await (from ur in _db.UserRoles
                           join r in _db.Roles on ur.RoleId equals r.Id
                           where userIds.Contains(ur.UserId)
                           select new { ur.UserId, r.Name }).ToListAsync();
        return pairs.GroupBy(p => p.UserId).ToDictionary(g => g.Key, g => g.Select(p => p.Name!).OrderBy(n => n).ToList());
    }

    // Same text as ProductVariant.Label: "M / Black", "100 ml", or the description
    private static string Label(string? size, string? color, string? description)
    {
        var parts = new[] { size, color }.Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
        return parts.Count > 0 ? string.Join(" / ", parts) : description ?? "Default";
    }
}
