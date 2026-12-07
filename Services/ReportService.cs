using System.Globalization;
using System.Text;
using e_commerce.Models.Data;
using e_commerce.Models.DTOs;
using e_commerce.Models.Entities.Enums;
using e_commerce.Models.ViewModels.Orders;
using Microsoft.EntityFrameworkCore;

namespace e_commerce.Services;

// Money and sales reports for /Manage/Reports and /api/admin/reports (permission "See reports").
// Read-only. Days are the shop's local days (the server's time zone, Tunisia); dates in the database are UTC.
public interface IReportService
{
    // Turns ?range=&from=&to= into a period (throws ArgumentException for wrong custom dates)
    ReportPeriodDto ResolvePeriod(ReportQuery query);
    Task<ReportSummaryDto> GetSummaryAsync(ReportQuery query);
    Task<List<SalesPointDto>> GetSalesAsync(ReportQuery query);
    // The orders of the period as a CSV file for Excel (UTF-8 with BOM, ";" separator)
    Task<(byte[] Content, string FileName)> ExportOrdersCsvAsync(ReportQuery query);
}

public class ReportService : IReportService
{
    public static readonly string[] Ranges = { "today", "7d", "30d", "12m", "custom" };
    private const int MaxCustomDays = 3 * 366;

    private readonly AppDbContext _db;
    public ReportService(AppDbContext db) => _db = db;

    // ---------------------------------------------------------------- period

    public ReportPeriodDto ResolvePeriod(ReportQuery q)
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var range = (q.Range ?? "30d").Trim().ToLowerInvariant();

        switch (range)
        {
            case "today":
                return new ReportPeriodDto(range, today, today, today.AddDays(-1), today.AddDays(-1), "day", "Today");
            case "7d":
                return Same(range, today.AddDays(-6), today, "day", "Last 7 days");
            case "12m":
            {
                // 12 calendar months, this month included, compared with the 12 months before
                var from = new DateOnly(today.Year, today.Month, 1).AddMonths(-11);
                return new ReportPeriodDto(range, from, today, from.AddMonths(-12), from.AddDays(-1), "month", "Last 12 months");
            }
            case "custom":
            {
                if (q.From is not DateOnly from || q.To is not DateOnly to)
                    throw new ArgumentException("Choose a start and an end date.");
                if (from > to)
                    throw new ArgumentException("The start date must be before the end date.");
                if (to.DayNumber - from.DayNumber + 1 > MaxCustomDays)
                    throw new ArgumentException("Choose a period of 3 years at most.");
                var days = to.DayNumber - from.DayNumber + 1;
                var label = $"{from:d MMM yyyy} – {to:d MMM yyyy}";
                return Same(range, from, to, days > 92 ? "month" : "day", label);
            }
            case "30d":
                return Same("30d", today.AddDays(-29), today, "day", "Last 30 days");
            default:
                throw new ArgumentException($"Unknown period '{q.Range}'. Use one of: {string.Join(", ", Ranges)}.");
        }

        // The previous period has the same number of days and ends the day before
        static ReportPeriodDto Same(string range, DateOnly from, DateOnly to, string groupBy, string label)
        {
            var days = to.DayNumber - from.DayNumber + 1;
            return new ReportPeriodDto(range, from, to, from.AddDays(-days), from.AddDays(-1), groupBy, label);
        }
    }

    // Local day -> UTC instant (start of that day in the shop's time zone)
    private static DateTime StartUtc(DateOnly day) =>
        DateTime.SpecifyKind(day.ToDateTime(TimeOnly.MinValue), DateTimeKind.Local).ToUniversalTime();

    // ---------------------------------------------------------------- summary

    public async Task<ReportSummaryDto> GetSummaryAsync(ReportQuery query)
    {
        var p = ResolvePeriod(query);
        var (start, end) = (StartUtc(p.From), StartUtc(p.To.AddDays(1)));
        var now = await FiguresAsync(start, end);
        var before = await FiguresAsync(StartUtc(p.PreviousFrom), StartUtc(p.PreviousTo.AddDays(1)));

        var orders = _db.Orders.AsNoTracking().Where(o => o.OrderDate >= start && o.OrderDate < end);
        var live = orders.Where(o => o.Status != OrderStatus.Cancelled);
        var lines = _db.OrderItems.AsNoTracking()
            .Where(i => i.Order.OrderDate >= start && i.Order.OrderDate < end && i.Order.Status != OrderStatus.Cancelled);

        var byMethod = await live.GroupBy(o => o.PaymentMethod)
            .Select(g => new { g.Key, Total = g.Sum(o => o.TotalAmount), Count = g.Count() }).ToListAsync();

        var byCategory = await lines
            .GroupBy(i => i.ProductVariant.Product.Category != null ? i.ProductVariant.Product.Category.Name : "No category")
            .Select(g => new ReportSliceDto(g.Key, g.Sum(i => i.SubTotal), g.Sum(i => i.Quantity)))
            .ToListAsync();

        var byBrand = await lines
            .GroupBy(i => i.ProductVariant.Product.Brand.Name)
            .Select(g => new ReportSliceDto(g.Key, g.Sum(i => i.SubTotal), g.Sum(i => i.Quantity)))
            .ToListAsync();

        var byStatus = await orders.GroupBy(o => o.Status)
            .Select(g => new { g.Key, Total = g.Sum(o => o.TotalAmount), Count = g.Count() }).ToListAsync();

        var cities = await live.Select(o => new { o.ShippingCity, o.TotalAmount }).ToListAsync();

        return new ReportSummaryDto(
            p,
            Figure(now.Received, before.Received),
            Figure(now.Expected, before.Expected),
            Figure(now.Orders, before.Orders),
            Figure(now.Average, before.Average),
            Figure(now.Items, before.Items),
            Figure(now.NewCustomers, before.NewCustomers),
            Figure(now.Returning, before.Returning),
            Figure(now.CancellationRate, before.CancellationRate),
            Figure(now.Refunds, before.Refunds),
            new[] { PaymentMethod.Cash, PaymentMethod.Stripe }
                .Select(m => byMethod.FirstOrDefault(x => x.Key == m) is { } x
                    ? new ReportSliceDto(OrderText.Method(m), x.Total, x.Count)
                    : new ReportSliceDto(OrderText.Method(m), 0, 0))
                .ToList(),
            await SalesAsync(p, start, end),
            byCategory.OrderByDescending(s => s.Value).ToList(),
            byBrand.OrderByDescending(s => s.Value).ToList(),
            Enum.GetValues<OrderStatus>()
                .Select(s => byStatus.FirstOrDefault(x => x.Key == s) is { } x
                    ? new ReportSliceDto(OrderText.Status(s), x.Total, x.Count)
                    : new ReportSliceDto(OrderText.Status(s), 0, 0))
                .ToList(),
            Cities(cities.Select(c => (c.ShippingCity, c.TotalAmount))));
    }

    public async Task<List<SalesPointDto>> GetSalesAsync(ReportQuery query)
    {
        var p = ResolvePeriod(query);
        return await SalesAsync(p, StartUtc(p.From), StartUtc(p.To.AddDays(1)));
    }

    private record Figures(decimal Received, decimal Expected, int Orders, decimal Average, int Items,
        int NewCustomers, int Returning, decimal CancellationRate, decimal Refunds);

    private async Task<Figures> FiguresAsync(DateTime start, DateTime end)
    {
        var placed = _db.Orders.AsNoTracking().Where(o => o.OrderDate >= start && o.OrderDate < end);
        var live = placed.Where(o => o.Status != OrderStatus.Cancelled);

        var allCount = await placed.CountAsync();
        var cancelled = await placed.CountAsync(o => o.Status == OrderStatus.Cancelled);
        var liveCount = await live.CountAsync();
        var expected = await live.SumAsync(o => (decimal?)o.TotalAmount) ?? 0;

        // Received: payments that came in during the period (cash marked paid, card paid), still Paid today
        var received = await _db.Orders.AsNoTracking()
            .Where(o => o.PaymentStatus == PaymentStatus.Paid && o.PaidAt >= start && o.PaidAt < end)
            .SumAsync(o => (decimal?)o.TotalAmount) ?? 0;

        var items = await _db.OrderItems.AsNoTracking()
            .Where(i => i.Order.OrderDate >= start && i.Order.OrderDate < end && i.Order.Status != OrderStatus.Cancelled)
            .SumAsync(i => (int?)i.Quantity) ?? 0;

        var refunds = await placed.Where(o => o.PaymentStatus == PaymentStatus.Refunded)
            .SumAsync(o => (decimal?)o.TotalAmount) ?? 0;

        // New customer: their very first order (any status) was placed in the period
        var newCustomers = await _db.Orders.AsNoTracking()
            .GroupBy(o => o.UserId)
            .Select(g => g.Min(o => o.OrderDate))
            .CountAsync(first => first >= start && first < end);

        // Returning: ordered in the period (not cancelled) and had already ordered before it
        var returning = await live.Select(o => o.UserId).Distinct()
            .CountAsync(userId => _db.Orders.Any(o => o.UserId == userId && o.OrderDate < start));

        return new Figures(
            received, expected, liveCount,
            liveCount == 0 ? 0 : Math.Round(expected / liveCount, 3),
            items, newCustomers, returning,
            allCount == 0 ? 0 : Math.Round(cancelled * 100m / allCount, 1),
            refunds);
    }

    // Revenue and orders per day (or month); days without orders are 0
    private async Task<List<SalesPointDto>> SalesAsync(ReportPeriodDto p, DateTime start, DateTime end)
    {
        var rows = await _db.Orders.AsNoTracking()
            .Where(o => o.OrderDate >= start && o.OrderDate < end && o.Status != OrderStatus.Cancelled)
            .Select(o => new { o.OrderDate, o.TotalAmount })
            .ToListAsync();

        DateOnly Bucket(DateTime utc)
        {
            var local = DateOnly.FromDateTime(DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime());
            return p.GroupBy == "month" ? new DateOnly(local.Year, local.Month, 1) : local;
        }

        var sums = rows.GroupBy(r => Bucket(r.OrderDate))
            .ToDictionary(g => g.Key, g => (Revenue: g.Sum(r => r.TotalAmount), Orders: g.Count()));

        var points = new List<SalesPointDto>();
        if (p.GroupBy == "month")
        {
            for (var m = new DateOnly(p.From.Year, p.From.Month, 1); m <= p.To; m = m.AddMonths(1))
            {
                var v = sums.GetValueOrDefault(m);
                points.Add(new SalesPointDto(m, m.ToString("MMM yyyy", CultureInfo.InvariantCulture), v.Revenue, v.Orders));
            }
        }
        else
        {
            for (var d = p.From; d <= p.To; d = d.AddDays(1))
            {
                var v = sums.GetValueOrDefault(d);
                points.Add(new SalesPointDto(d, d.ToString("d MMM", CultureInfo.InvariantCulture), v.Revenue, v.Orders));
            }
        }
        return points;
    }

    // "tunis", "Tunis " -> one city (shown with its most used spelling); top 10, the rest as "Other"
    private static List<ReportSliceDto> Cities(IEnumerable<(string City, decimal Total)> rows)
    {
        var grouped = rows
            .Select(r => (City: (r.City ?? string.Empty).Trim(), r.Total))
            .GroupBy(r => r.City.Length == 0 ? "Unknown" : r.City, StringComparer.OrdinalIgnoreCase)
            .Select(g => new ReportSliceDto(
                g.GroupBy(x => x.City).OrderByDescending(x => x.Count()).First().Key is { Length: > 0 } name ? name : "Unknown",
                g.Sum(x => x.Total), g.Count()))
            .OrderByDescending(s => s.Value)
            .ToList();

        if (grouped.Count <= 10) return grouped;
        var rest = grouped.Skip(10).ToList();
        return grouped.Take(10).Append(new ReportSliceDto("Other", rest.Sum(s => s.Value), rest.Sum(s => s.Count))).ToList();
    }

    private static ReportFigureDto Figure(decimal value, decimal previous) =>
        new(value, previous, value - previous,
            previous == 0 ? null : Math.Round((value - previous) * 100m / previous, 1));

    // ---------------------------------------------------------------- CSV

    public async Task<(byte[] Content, string FileName)> ExportOrdersCsvAsync(ReportQuery query)
    {
        var p = ResolvePeriod(query);
        var (start, end) = (StartUtc(p.From), StartUtc(p.To.AddDays(1)));

        var orders = await _db.Orders.AsNoTracking()
            .Where(o => o.OrderDate >= start && o.OrderDate < end)
            .OrderBy(o => o.OrderDate)
            .Select(o => new
            {
                o.Id, o.OrderDate, o.User.FullName, o.User.FirstName, o.User.LastName, o.User.Email, o.ShippingCity,
                Items = o.OrderItems.Sum(i => i.Quantity), o.TotalAmount, o.PaymentMethod, o.PaymentStatus, o.Status
            })
            .ToListAsync();

        var csv = new StringBuilder();
        csv.AppendLine("Order;Date;Customer;Email;City;Items;Total (TND);Payment method;Payment status;Status");
        foreach (var o in orders)
        {
            var name = string.IsNullOrWhiteSpace(o.FullName) ? $"{o.FirstName} {o.LastName}".Trim() : o.FullName;
            csv.AppendLine(string.Join(";",
                Cell(OrderNumber.For(o.Id)),
                Cell(DateTime.SpecifyKind(o.OrderDate, DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)),
                Cell(name), Cell(o.Email), Cell(o.ShippingCity),
                o.Items.ToString(CultureInfo.InvariantCulture),
                o.TotalAmount.ToString("0.000", CultureInfo.InvariantCulture),
                Cell(OrderText.Method(o.PaymentMethod)), Cell(OrderText.Payment(o.PaymentStatus)), Cell(OrderText.Status(o.Status))));
        }

        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray();
        return (bytes, $"orders_{p.From:yyyy-MM-dd}_{p.To:yyyy-MM-dd}.csv");
    }

    // One CSV cell: quoted when needed; a value starting with = + - @ gets a ' so Excel never runs it as a formula
    private static string Cell(string? value)
    {
        var v = (value ?? string.Empty).Replace("\r", " ").Replace("\n", " ");
        if (v.Length > 0 && "=+-@\t".Contains(v[0])) v = "'" + v;
        return v.Contains(';') || v.Contains('"') ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;
    }
}
