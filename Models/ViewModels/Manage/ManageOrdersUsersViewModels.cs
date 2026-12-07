using e_commerce.Models.DTOs;
using e_commerce.Models.DTOs.Auth;
using e_commerce.DTOs.Auth;
using e_commerce.Models.Entities.Enums;
using e_commerce.Models.ViewModels.Orders;
using e_commerce.Services;

namespace e_commerce.Models.ViewModels.Manage;

// ---------- /Manage (dashboard) ----------
public class DashboardViewModel
{
    public string FirstName { get; set; } = string.Empty;
    public DashboardOrderStats? Orders { get; set; }           // null without Orders.ViewAll
    public List<OrderListItemDto> RecentOrders { get; set; } = new();
    public DashboardProductStats? Products { get; set; }       // null without a product permission
    public bool CanProducts { get; set; }
    public bool CanOrders { get; set; }
    public bool CanUsers { get; set; }
    public bool CanRoles { get; set; }
    public bool CanReports { get; set; }                       // money figures ("See reports")
}

// ---------- /Manage/Reports ----------
public class ReportsViewModel
{
    public ReportQuery Query { get; set; } = new();
    public ReportSummaryDto Summary { get; set; } = null!;
    public string? Error { get; set; }
}

// ---------- /Manage/Orders ----------
public class ManageOrderListViewModel
{
    public OrderSearchQuery Query { get; set; } = new();
    public PagedResult<OrderListItemDto> Result { get; set; } = new(new List<OrderListItemDto>(), 1, 20, 0);
    public string Tab { get; set; } = "all";
    public string? Error { get; set; }
    public string? CustomerLabel { get; set; }     // "Orders of sara@test.com" when filtered on one user
}

public class ManageOrderViewModel
{
    public OrderView Order { get; set; } = null!;
    public bool CanUpdateStatus { get; set; }
    public bool CanUpdatePayment { get; set; }

    // The buttons shown: same rules as OrderService (Pending -> Confirmed -> Shipped -> Delivered; cancel before shipping)
    public IEnumerable<(OrderStatus Status, string Label, bool Danger)> NextStatuses => Order.Status switch
    {
        OrderStatus.Pending => new[] { (OrderStatus.Confirmed, "Confirm", false), (OrderStatus.Cancelled, "Cancel order", true) },
        OrderStatus.Confirmed => new[] { (OrderStatus.Shipped, "Mark shipped", false), (OrderStatus.Cancelled, "Cancel order", true) },
        OrderStatus.Shipped => new[] { (OrderStatus.Delivered, "Mark delivered", false) },
        _ => Array.Empty<(OrderStatus, string, bool)>()
    };

    // Payment changes staff may make (same rules as OrderService.UpdatePaymentStatusAsync)
    public IEnumerable<(PaymentStatus Status, string Label)> PaymentChoices
    {
        get
        {
            var o = Order;
            if (o.PaymentMethod == PaymentMethod.Stripe)
            {
                // Card payments are recorded by Stripe; staff only record a refund made in the Stripe Dashboard, or a failure
                if (o.PaymentStatus == PaymentStatus.Paid) yield return (PaymentStatus.Refunded, "Mark refunded");
                if (o.PaymentStatus is PaymentStatus.Pending or PaymentStatus.Processing) yield return (PaymentStatus.Failed, "Mark failed");
                yield break;
            }
            if (o.Status != OrderStatus.Cancelled && o.PaymentStatus != PaymentStatus.Paid) yield return (PaymentStatus.Paid, "Mark paid (cash received)");
            if (o.PaymentStatus == PaymentStatus.Paid) yield return (PaymentStatus.Refunded, "Mark refunded");
            if (o.PaymentStatus == PaymentStatus.Paid && o.Status != OrderStatus.Cancelled) yield return (PaymentStatus.Pending, "Back to not paid");
        }
    }
}

// ---------- /Manage/Users ----------
public class ManageUserListViewModel
{
    public UserSearchQuery Query { get; set; } = new();
    public PagedResult<UserRow> Result { get; set; } = new(new List<UserRow>(), 1, 25, 0);
    public List<string> Roles { get; set; } = new();
    public bool CanManage { get; set; }
}

public class ManageUserViewModel
{
    public UserDetails Details { get; set; } = null!;
    public UserAccessDto? Access { get; set; }          // null without Roles.Manage
    public List<string> AllRoles { get; set; } = new();
    public List<OrderListItemDto> RecentOrders { get; set; } = new();
    public bool CanManageUser { get; set; }             // ban, unban, unlock
    public bool CanManageAccess { get; set; }           // roles and permissions
    public bool CanSeeOrders { get; set; }
    public bool IsMe { get; set; }
}

public class NewStaffForm
{
    [System.ComponentModel.DataAnnotations.Required(ErrorMessage = "Full name is required.")]
    [System.ComponentModel.DataAnnotations.StringLength(100, MinimumLength = 2, ErrorMessage = "Full name must be 2 to 100 characters.")]
    [System.ComponentModel.DataAnnotations.Display(Name = "Full name")]
    public string FullName { get; set; } = string.Empty;

    [System.ComponentModel.DataAnnotations.Required(ErrorMessage = "Email is required.")]
    [System.ComponentModel.DataAnnotations.EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [System.ComponentModel.DataAnnotations.Display(Name = "Email")]
    public string Email { get; set; } = string.Empty;

    [System.ComponentModel.DataAnnotations.Required(ErrorMessage = "Password is required.")]
    [System.ComponentModel.DataAnnotations.StringLength(100, MinimumLength = 8, ErrorMessage = "Password must be at least 8 characters.")]
    [System.ComponentModel.DataAnnotations.RegularExpression(Account.InputRules.Password, ErrorMessage = Account.InputRules.PasswordHelp)]
    [System.ComponentModel.DataAnnotations.Display(Name = "First password")]
    public string Password { get; set; } = string.Empty;

    [System.ComponentModel.DataAnnotations.Required(ErrorMessage = "Choose a role.")]
    [System.ComponentModel.DataAnnotations.Display(Name = "Role")]
    public string Role { get; set; } = string.Empty;
}

public class NewStaffViewModel
{
    public NewStaffForm Form { get; set; } = new();
    public List<string> Roles { get; set; } = new();
}

// ---------- /Manage/Roles ----------
public class ManageRolesViewModel
{
    public List<RoleAccessDto> Roles { get; set; } = new();
    public Dictionary<string, int> UserCounts { get; set; } = new();
    public string? NewRoleName { get; set; }
}
