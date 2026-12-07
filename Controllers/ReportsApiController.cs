using e_commerce.Models.DTOs;
using e_commerce.Models.DTOs.Auth;
using e_commerce.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace e_commerce.Controllers;

/// <summary>
/// Reports API (permission Permissions.Reports.View). Same service as the page /Manage/Reports.
/// Period: ?range=today|7d|30d|12m|custom (default 30d), with from/to (yyyy-MM-dd, inclusive) for custom.
/// Days are the shop's local days. Bad dates -> 400.
/// </summary>
[ApiController]
[Route("api/admin/reports")]
[Authorize(Policy = Permissions.Reports.View)]
public class ReportsApiController : ControllerBase
{
    private readonly IReportService _reports;
    public ReportsApiController(IReportService reports) => _reports = reports;

    /// <summary>GET /api/admin/reports/summary: every figure (with the previous period) and every chart.</summary>
    [HttpGet("summary")]
    public Task<ReportSummaryDto> Summary([FromQuery] ReportQuery query) => _reports.GetSummaryAsync(query);

    /// <summary>GET /api/admin/reports/sales: revenue and orders per day (per month for 12m or long custom periods).</summary>
    [HttpGet("sales")]
    public Task<List<SalesPointDto>> Sales([FromQuery] ReportQuery query) => _reports.GetSalesAsync(query);

    /// <summary>GET /api/admin/reports/orders.csv: the orders of the period as a CSV file (UTF-8, ";").</summary>
    [HttpGet("orders.csv")]
    public async Task<IActionResult> OrdersCsv([FromQuery] ReportQuery query)
    {
        var (content, fileName) = await _reports.ExportOrdersCsvAsync(query);
        return File(content, "text/csv; charset=utf-8", fileName);
    }
}
