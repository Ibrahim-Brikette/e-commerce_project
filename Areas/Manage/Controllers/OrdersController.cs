using e_commerce.Infrastructure;
using e_commerce.Models.DTOs;
using e_commerce.Models.DTOs.Auth;
using e_commerce.Models.Entities.Enums;
using e_commerce.Models.ViewModels.Manage;
using e_commerce.Services;
using e_commerce.Services.Payments;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace e_commerce.Areas.Manage.Controllers;

/// <summary>
/// /Manage/Orders: every customer's orders. Same services and rules as /api/orders:
///   list and details ...... Orders.ViewAll
///   change the status ..... Orders.UpdateStatus  (Pending -> Confirmed -> Shipped -> Delivered; cancel before shipping, stock back)
///   change the payment .... Orders.UpdatePayment (cash: mark paid on delivery; card: only Refunded / Failed, Stripe does the rest)
/// </summary>
[Authorize(Policy = ManagePolicies.Orders)]
public class OrdersController : ManageControllerBase
{
    private const int PageSize = 25;
    private readonly IOrderService _orders;
    private readonly IOrderViewService _views;
    private readonly IPaymentService _payments;
    private readonly UserManager<Models.Entities.User> _users;

    public OrdersController(IOrderService orders, IOrderViewService views, IPaymentService payments, UserManager<Models.Entities.User> users)
    {
        _orders = orders;
        _views = views;
        _payments = payments;
        _users = users;
    }

    private Guid UserId => User.GetUserId() ?? throw new UnauthorizedAccessException();

    // Quick tabs above the table: each is a status filter
    private static readonly Dictionary<string, OrderStatus[]> Tabs = new()
    {
        ["to-confirm"] = new[] { OrderStatus.Pending },
        ["to-ship"] = new[] { OrderStatus.Confirmed },
        ["shipped"] = new[] { OrderStatus.Shipped },
        ["done"] = new[] { OrderStatus.Delivered },
        ["cancelled"] = new[] { OrderStatus.Cancelled }
    };

    public async Task<IActionResult> Index([FromQuery] OrderSearchQuery query, string? tab)
    {
        tab = tab is not null && Tabs.ContainsKey(tab) ? tab : "all";
        if (tab != "all") query.Statuses = Tabs[tab].ToList();
        query.PageSize = PageSize;

        var model = new ManageOrderListViewModel { Query = query, Tab = tab };
        try
        {
            model.Result = await _orders.SearchAsync(query, UserId, searchAll: true);
        }
        catch (ArgumentException ex)
        {
            model.Error = ex.Message;
        }
        if (query.UserId is Guid customerId && await _users.FindByIdAsync(customerId.ToString()) is { } customer)
            model.CustomerLabel = customer.Email;
        return View(model);
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var order = await _views.GetAsync(id, withCustomer: true);
        if (order is null) return NotFound();
        return View(new ManageOrderViewModel
        {
            Order = order,
            CanUpdateStatus = Can(Permissions.Orders.UpdateStatus),
            CanUpdatePayment = Can(Permissions.Orders.UpdatePayment)
        });
    }

    [HttpPost]
    [Authorize(Policy = Permissions.Orders.UpdateStatus)]
    public async Task<IActionResult> SetStatus(Guid id, OrderStatus status)
    {
        var ok = await TryAsync(async () =>
        {
            if (status == OrderStatus.Cancelled)
                await _payments.CloseOpenCheckoutAsync(id);   // a card order's open payment page can no longer be paid
            if (!await _orders.UpdateStatusAsync(id, status))
                throw new Exceptions.NotFoundException("Order not found.");
        });
        if (ok) Success($"Order {Models.ViewModels.Orders.OrderNumber.For(id)}: {Models.ViewModels.Orders.OrderText.Status(status).ToLowerInvariant()}."
                        + (status == OrderStatus.Cancelled ? " The stock went back." : ""));
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [Authorize(Policy = Permissions.Orders.UpdatePayment)]
    public async Task<IActionResult> SetPayment(Guid id, PaymentStatus status)
    {
        var ok = await TryAsync(async () =>
        {
            if (!await _orders.UpdatePaymentStatusAsync(id, status))
                throw new Exceptions.NotFoundException("Order not found.");
        });
        if (ok) Success($"Payment of order {Models.ViewModels.Orders.OrderNumber.For(id)}: {Models.ViewModels.Orders.OrderText.Payment(status).ToLowerInvariant()}.");
        return RedirectToAction(nameof(Details), new { id });
    }
}
