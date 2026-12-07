using e_commerce.Infrastructure;
using e_commerce.Models.DTOs;
using e_commerce.Models.DTOs.Auth;
using e_commerce.Models.ViewModels.Manage;
using e_commerce.Services;
using Microsoft.AspNetCore.Mvc;

namespace e_commerce.Areas.Manage.Controllers;

/// <summary>
/// GET /Manage: the dashboard. Each block shows only with its permission:
/// orders numbers and latest orders (Orders.ViewAll; the money amounts also need Reports.View),
/// products and low stock (any product permission),
/// shortcuts to users and roles.
/// </summary>
public class HomeController : ManageControllerBase
{
    private readonly IManageReadService _read;
    private readonly IOrderService _orders;
    private readonly IProfileService _profile;

    public HomeController(IManageReadService read, IOrderService orders, IProfileService profile)
    {
        _read = read;
        _orders = orders;
        _profile = profile;
    }

    public async Task<IActionResult> Index()
    {
        var me = User.GetUserId() ?? throw new UnauthorizedAccessException();
        var model = new DashboardViewModel
        {
            FirstName = (await _profile.GetAsync(me)).FirstName,
            CanOrders = Can(Permissions.Orders.ViewAll),
            CanProducts = ManagePolicies.HasAny(User, ManagePolicies.ProductPermissions),
            CanUsers = ManagePolicies.HasAny(User, ManagePolicies.UserPermissions),
            CanRoles = Can(Permissions.Roles.Manage),
            CanReports = Can(Permissions.Reports.View)
        };
        if (model.CanOrders)
        {
            model.Orders = await _read.OrderStatsAsync();
            model.RecentOrders = (await _orders.SearchAsync(new OrderSearchQuery { PageSize = 6 }, me, searchAll: true)).Items.ToList();
        }
        if (model.CanProducts)
            model.Products = await _read.ProductStatsAsync();
        return View(model);
    }
}
