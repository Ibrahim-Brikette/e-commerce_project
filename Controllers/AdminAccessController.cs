using System.Security.Claims;
using e_commerce.DTOs.Auth;
using e_commerce.Models.DTOs.Auth;
using e_commerce.Services.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace e_commerce.Controllers;

// Admin API to give roles and permissions to users, and permissions to roles.
// Needs the permission Permissions.Roles.Manage (the Admin role has it).
[ApiController]
[Route("api/admin")]
[Authorize(Policy = Permissions.Roles.Manage)]
[DisableRateLimiting]
public class AdminAccessController : ControllerBase
{
    private readonly IAccessControlService _access;

    public AdminAccessController(IAccessControlService access) => _access = access;

    /// <summary>
    /// GET /api/admin/permissions: every permission that exists (from Permissions.cs).
    /// </summary>
    [HttpGet("permissions")]
    public IActionResult GetPermissions() => Ok(_access.GetAllPermissions());

    /// <summary>
    /// GET /api/admin/roles: every role with its permissions.
    /// </summary>
    [HttpGet("roles")]
    public async Task<IActionResult> GetRoles() => Ok(await _access.GetRolesAsync());

    /// <summary>
    /// POST /api/admin/roles: create a role, without any permission yet. Body: { "name": "Stock keeper" }.
    /// 400 for a bad name, 409 if it exists.
    /// </summary>
    [HttpPost("roles")]
    public async Task<IActionResult> CreateRole([FromBody] CreateRoleDto dto)
    {
        var result = await _access.CreateRoleAsync(dto.Name);
        return StatusCode(result.Succeeded ? 201 : result.StatusCode, result);
    }

    /// <summary>
    /// DELETE /api/admin/roles/{roleName}: delete a role nobody has any more. Admin and Customer cannot be deleted.
    /// </summary>
    [HttpDelete("roles/{roleName}")]
    public async Task<IActionResult> DeleteRole(string roleName)
    {
        var result = await _access.DeleteRoleAsync(roleName);
        return StatusCode(result.StatusCode, result);
    }

    /// <summary>
    /// PUT /api/admin/roles/{roleName}/permissions: set EXACTLY which permissions a role has (replaces the list).
    /// Body: { "permissions": ["Permissions.Orders.ViewAll", ...] }. The Admin role cannot be edited (it always has all).
    /// </summary>
    [HttpPut("roles/{roleName}/permissions")]
    public async Task<IActionResult> SetRolePermissions(string roleName, [FromBody] SetRolePermissionsDto dto)
    {
        var result = await _access.SetRolePermissionsAsync(roleName, dto.Permissions);
        return StatusCode(result.StatusCode, result);
    }

    /// <summary>
    /// GET /api/admin/users/{userId}/access: a user's roles, direct permissions and effective permissions (roles + direct).
    /// </summary>
    [HttpGet("users/{userId:guid}/access")]
    public async Task<IActionResult> GetUserAccess(Guid userId)
    {
        var result = await _access.GetUserAccessAsync(userId);
        return result.Succeeded ? Ok(result.Data) : StatusCode(result.StatusCode, new { result.Message });
    }

    /// <summary>
    /// POST /api/admin/users/{userId}/roles: give a user a role. Body: { "role": "Admin" }.
    /// </summary>
    [HttpPost("users/{userId:guid}/roles")]
    public async Task<IActionResult> AssignRole(Guid userId, [FromBody] AssignRoleDto dto)
    {
        var result = await _access.AssignRoleAsync(userId, dto.Role);
        return StatusCode(result.StatusCode, result);
    }

    /// <summary>
    /// DELETE /api/admin/users/{userId}/roles/{roleName}: take a role away.
    /// You cannot remove Admin from yourself or from the last admin.
    /// </summary>
    [HttpDelete("users/{userId:guid}/roles/{roleName}")]
    public async Task<IActionResult> RemoveRole(Guid userId, string roleName)
    {
        if (!Guid.TryParse(User.FindFirstValue("sub"), out var currentAdminId))
            return Unauthorized();

        var result = await _access.RemoveRoleAsync(userId, roleName, currentAdminId);
        return StatusCode(result.StatusCode, result);
    }

    /// <summary>
    /// POST /api/admin/users/{userId}/permissions: give one user an extra permission on top of their roles.
    /// Body: { "permission": "Permissions.Orders.ViewAll" }.
    /// </summary>
    [HttpPost("users/{userId:guid}/permissions")]
    public async Task<IActionResult> AssignPermission(Guid userId, [FromBody] AssignPermissionDto dto)
    {
        var result = await _access.AssignPermissionAsync(userId, dto.Permission);
        return StatusCode(result.StatusCode, result);
    }

    /// <summary>
    /// DELETE /api/admin/users/{userId}/permissions/{permission}: remove a permission given directly (role permissions stay).
    /// </summary>
    [HttpDelete("users/{userId:guid}/permissions/{permission}")]
    public async Task<IActionResult> RemovePermission(Guid userId, string permission)
    {
        var result = await _access.RemovePermissionAsync(userId, permission);
        return StatusCode(result.StatusCode, result);
    }
}
