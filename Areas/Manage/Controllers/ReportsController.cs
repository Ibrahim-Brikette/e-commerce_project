using e_commerce.Infrastructure;
using e_commerce.Models.DTOs;
using e_commerce.Models.ViewModels.Manage;
using e_commerce.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace e_commerce.Areas.Manage.Controllers;

/// <summary>
/// /Manage/Reports (permission "See reports"): money figures compared with the previous period,
/// sales charts and the CSV export of the orders. Same service as /api/admin/reports.
/// </summary>
[Authorize(Policy = ManagePolicies.Reports)]
public class ReportsController : ManageControllerBase
{
    private readonly IReportService _reports;
    public ReportsController(IReportService reports) => _reports = reports;

    public async Task<IActionResult> Index([FromQuery] ReportQuery query)
    {
        var model = new ReportsViewModel { Query = query };
        try
        {
            model.Summary = await _reports.GetSummaryAsync(query);
        }
        catch (ArgumentException ex)
        {
            // Wrong custom dates: say why, and show the last 30 days instead
            model.Error = ex.Message;
            model.Summary = await _reports.GetSummaryAsync(new ReportQuery { Range = "30d" });
        }
        return View(model);
    }

    /// <summary>GET /Manage/Reports/Csv?range=...: the orders of the period, for Excel.</summary>
    public async Task<IActionResult> Csv([FromQuery] ReportQuery query)
    {
        try
        {
            var (content, fileName) = await _reports.ExportOrdersCsvAsync(query);
            return File(content, "text/csv; charset=utf-8", fileName);
        }
        catch (ArgumentException ex)
        {
            Error(ex.Message);
            return RedirectToAction(nameof(Index));
        }
    }
}
