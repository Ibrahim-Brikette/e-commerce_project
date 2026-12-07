using e_commerce.DTOs.Auth;
using e_commerce.Infrastructure;
using e_commerce.Models.DTOs.Auth;
using e_commerce.Models.Entities;
using e_commerce.Models.ViewModels.Manage;
using e_commerce.Services.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace e_commerce.Areas.Manage.Controllers;

/// <summary>
/// /Manage/Roles (Roles.Manage): what each role can do. Same service as /api/admin/roles.
/// The Admin role always has every permission and cannot be edited; Admin and Customer cannot be deleted.
/// A user gets a role on their page in /Manage/Users.
/// </summary>
[Authorize(Policy = ManagePolicies.Roles)]
public class RolesController : ManageControllerBase
{
    private readonly IAccessControlService _access;
    private readonly UserManager<User> _users;

    public RolesController(IAccessControlService access, UserManager<User> users)
    {
        _access = access;
        _users = users;
    }

    public async Task<IActionResult> Index()
    {
        var roles = (await _access.GetRolesAsync()).ToList();
        var counts = new Dictionary<string, int>();
        foreach (var role in roles)
            counts[role.Name] = (await _users.GetUsersInRoleAsync(role.Name)).Count;
        return View(new ManageRolesViewModel { Roles = roles, UserCounts = counts });
    }

    [HttpPost]
    public async Task<IActionResult> Create(string name) => Done(await _access.CreateRoleAsync(name ?? string.Empty), name);

    /// <summary>Saves the ticked permissions of one role (replaces its list).</summary>
    [HttpPost]
    public async Task<IActionResult> Save(string role, List<string>? permissions) =>
        Done(await _access.SetRolePermissionsAsync(role, permissions ?? new List<string>()), role);

    [HttpPost]
    public async Task<IActionResult> Delete(string role) => Done(await _access.DeleteRoleAsync(role), null);

    private IActionResult Done(ServiceResult result, string? anchorRole)
    {
        if (result.Succeeded) Success(result.Message + " Users get the change at their next login or within 15 minutes.");
        else Error(result.Message);
        return RedirectToAction(nameof(Index), null, null, anchorRole is null ? null : "role-" + Slug.For(anchorRole));
    }
}
