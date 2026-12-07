using e_commerce.DTOs.Auth;
using e_commerce.Infrastructure;
using e_commerce.Models.DTOs;
using e_commerce.Models.DTOs.Auth;
using e_commerce.Models.ViewModels.Manage;
using e_commerce.Services;
using e_commerce.Services.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace e_commerce.Areas.Manage.Controllers;

/// <summary>
/// /Manage/Users: everyone with an account. Same services and rules as /api/admin/users and /api/admin/...:
///   list and user page ............ any user permission (Users.View, Users.Manage...)
///   ban, unban, unlock, new staff . Users.Manage
///   roles and permissions of a user Roles.Manage
/// Changes of roles or permissions reach the user's login within 15 minutes (next token refresh) or at their next login.
/// </summary>
[Authorize(Policy = ManagePolicies.Users)]
public class UsersController : ManageControllerBase
{
    private readonly IManageReadService _read;
    private readonly IAuthService _auth;
    private readonly IAccessControlService _access;
    private readonly IOrderService _orders;

    public UsersController(IManageReadService read, IAuthService auth, IAccessControlService access, IOrderService orders)
    {
        _read = read;
        _auth = auth;
        _access = access;
        _orders = orders;
    }

    private Guid MyId => User.GetUserId() ?? throw new UnauthorizedAccessException();

    public async Task<IActionResult> Index([FromQuery] UserSearchQuery query) => View(new ManageUserListViewModel
    {
        Query = query,
        Result = await _read.SearchUsersAsync(query),
        Roles = await _read.RoleNamesAsync(),
        CanManage = Can(Permissions.Users.Manage)
    });

    public async Task<IActionResult> Details(Guid id)
    {
        var details = await _read.GetUserAsync(id);
        if (details is null) return NotFound();

        var model = new ManageUserViewModel
        {
            Details = details,
            CanManageUser = Can(Permissions.Users.Manage),
            CanManageAccess = Can(Permissions.Roles.Manage),
            CanSeeOrders = Can(Permissions.Orders.ViewAll),
            IsMe = id == MyId
        };
        if (model.CanManageAccess)
        {
            model.Access = (await _access.GetUserAccessAsync(id)).Data;
            model.AllRoles = await _read.RoleNamesAsync();
        }
        if (model.CanSeeOrders)
            model.RecentOrders = (await _orders.SearchAsync(new OrderSearchQuery { UserId = id, PageSize = 5 }, MyId, searchAll: true)).Items.ToList();
        return View(model);
    }

    // ---------------------------------------------------------------- account state (Users.Manage)

    [HttpPost]
    [Authorize(Policy = Permissions.Users.Manage)]
    public async Task<IActionResult> Ban(Guid id)
    {
        if (id == MyId) { Error("You cannot ban yourself."); return RedirectToAction(nameof(Details), new { id }); }
        return Done(await _auth.AdminBanUserAsync(id), id);
    }

    [HttpPost]
    [Authorize(Policy = Permissions.Users.Manage)]
    public async Task<IActionResult> Unban(Guid id) => Done(await _auth.AdminUnbanUserAsync(id), id);

    [HttpPost]
    [Authorize(Policy = Permissions.Users.Manage)]
    public async Task<IActionResult> Unlock(Guid id) => Done(await _auth.AdminUnlockUserAsync(id), id);

    [HttpGet]
    [Authorize(Policy = Permissions.Users.Manage)]
    public async Task<IActionResult> Create() =>
        View(new NewStaffViewModel { Roles = await _read.RoleNamesAsync(), Form = new NewStaffForm { Role = "Customer" } });

    /// <summary>Creates an account that can log in at once (email already verified), e.g. for a new employee.</summary>
    [HttpPost]
    [Authorize(Policy = Permissions.Users.Manage)]
    public async Task<IActionResult> Create([Bind(Prefix = "Form")] NewStaffForm form)
    {
        var roles = await _read.RoleNamesAsync();
        // Giving the Admin role (or any role) through this form needs Roles.Manage too, like the access API
        if (form.Role != "Customer" && !Can(Permissions.Roles.Manage))
            ModelState.AddModelError("Form.Role", "Giving a staff role needs the Manage roles permission.");
        if (!roles.Contains(form.Role))
            ModelState.AddModelError("Form.Role", "Choose a role from the list.");
        if (!ModelState.IsValid)
            return View(new NewStaffViewModel { Roles = roles, Form = form });

        var result = await _auth.AdminCreateUserAsync(new AdminCreateUserDto(form.Email.Trim(), form.Password, form.FullName.Trim(), form.Role));
        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.Errors is { } errors && errors.Any() ? string.Join(" ", errors) : result.Message);
            return View(new NewStaffViewModel { Roles = roles, Form = form });
        }
        Success($"Account {form.Email} created. They can log in now with the password you chose.");
        return RedirectToAction(nameof(Details), new { id = result.Data });
    }

    // ---------------------------------------------------------------- roles and permissions (Roles.Manage)

    [HttpPost]
    [Authorize(Policy = Permissions.Roles.Manage)]
    public async Task<IActionResult> AddRole(Guid id, string role) => Done(await _access.AssignRoleAsync(id, role), id);

    [HttpPost]
    [Authorize(Policy = Permissions.Roles.Manage)]
    public async Task<IActionResult> RemoveRole(Guid id, string role) => Done(await _access.RemoveRoleAsync(id, role, MyId), id);

    [HttpPost]
    [Authorize(Policy = Permissions.Roles.Manage)]
    public async Task<IActionResult> AddPermission(Guid id, string permission) => Done(await _access.AssignPermissionAsync(id, permission), id);

    [HttpPost]
    [Authorize(Policy = Permissions.Roles.Manage)]
    public async Task<IActionResult> RemovePermission(Guid id, string permission) => Done(await _access.RemovePermissionAsync(id, permission), id);

    private IActionResult Done(ServiceResult result, Guid id)
    {
        if (result.StatusCode == 404 && result.Message == "User not found.") return NotFound();
        if (result.Succeeded) Success(result.Message);
        else Error(result.Message);
        return RedirectToAction(nameof(Details), new { id });
    }
}
