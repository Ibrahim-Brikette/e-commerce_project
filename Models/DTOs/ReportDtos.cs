namespace e_commerce.Models.DTOs;

// ---------- Reports (/Manage/Reports, /api/admin/reports) ----------

// Which period to report on: ?range=today|7d|30d|12m|custom&from=2026-11-01&to=2026-11-30
public class ReportQuery
{
    public string? Range { get; set; }          // default 30d
    public DateOnly? From { get; set; }         // custom only (inclusive)
    public DateOnly? To { get; set; }           // custom only (inclusive)
}

// The resolved period, in the shop's local days (inclusive), and the period it is compared with
public record ReportPeriodDto(
    string Range, DateOnly From, DateOnly To, DateOnly PreviousFrom, DateOnly PreviousTo,
    string GroupBy,                             // day | month (for the sales chart)
    string Label);                              // e.g. "Last 30 days"

// One figure with the same figure for the previous period.
// ChangePercent is null when the previous value is 0 (no meaningful %).
public record ReportFigureDto(decimal Value, decimal Previous, decimal Change, decimal? ChangePercent);

// One bar / slice of a chart: label, money, and a count (orders or items)
public record ReportSliceDto(string Label, decimal Value, int Count);

// One point of the sales chart: a day (or the first day of a month)
public record SalesPointDto(DateOnly Date, string Label, decimal Revenue, int Orders);

public record ReportSummaryDto(
    ReportPeriodDto Period,
    ReportFigureDto RevenueReceived,     // orders marked Paid during the period (and not refunded since)
    ReportFigureDto ExpectedRevenue,     // orders placed in the period, not cancelled
    ReportFigureDto Orders,              // orders placed in the period, not cancelled
    ReportFigureDto AverageOrder,        // expected revenue / orders
    ReportFigureDto ItemsSold,           // quantities of those orders
    ReportFigureDto NewCustomers,        // first order ever placed in the period
    ReportFigureDto ReturningCustomers,  // ordered in the period and had ordered before it
    ReportFigureDto CancellationRate,    // % of the orders placed in the period that are cancelled
    ReportFigureDto Refunds,             // orders placed in the period whose payment is Refunded
    List<ReportSliceDto> ByPaymentMethod,// Cash on delivery / Card: expected revenue and orders
    List<SalesPointDto> Sales,
    List<ReportSliceDto> ByCategory,     // revenue of the lines (items sold)
    List<ReportSliceDto> ByBrand,
    List<ReportSliceDto> ByStatus,       // every order placed in the period, cancelled included
    List<ReportSliceDto> ByCity);        // top 10 delivery cities + "Other"
