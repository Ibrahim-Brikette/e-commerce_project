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

    // Every permission that exists (from Permissions.cs)
    [HttpGet("permissions")]
    public IActionResult GetPermissions() => Ok(_access.GetAllPermissions());

    // Every role with its permissions
    [HttpGet("roles")]
    public async Task<IActionResult> GetRoles() => Ok(await _access.GetRolesAsync());

    // Set exactly which permissions a role has. Body: { "permissions": ["Permissions.Orders.Create", ...] }
    [HttpPut("roles/{roleName}/permissions")]
    public async Task<IActionResult> SetRolePermissions(string roleName, [FromBody] SetRolePermissionsDto dto)
    {
        var result = await _access.SetRolePermissionsAsync(roleName, dto.Permissions);
        return StatusCode(result.StatusCode, result);
    }

    // A user's roles, direct permissions and effective permissions
    [HttpGet("users/{userId:guid}/access")]
    public async Task<IActionResult> GetUserAccess(Guid userId)
    {
        var result = await _access.GetUserAccessAsync(userId);
        return result.Succeeded ? Ok(result.Data) : StatusCode(result.StatusCode, new { result.Message });
    }

    // Give a user a role. Body: { "role": "Customer" }
    [HttpPost("users/{userId:guid}/roles")]
    public async Task<IActionResult> AssignRole(Guid userId, [FromBody] AssignRoleDto dto)
    {
        var result = await _access.AssignRoleAsync(userId, dto.Role);
        return StatusCode(result.StatusCode, result);
    }

    [HttpDelete("users/{userId:guid}/roles/{roleName}")]
    public async Task<IActionResult> RemoveRole(Guid userId, string roleName)
    {
        if (!Guid.TryParse(User.FindFirstValue("sub"), out var currentAdminId))
            return Unauthorized();

        var result = await _access.RemoveRoleAsync(userId, roleName, currentAdminId);
        return StatusCode(result.StatusCode, result);
    }

    // Give one user an extra permission on top of their roles. Body: { "permission": "Permissions.Users.View" }
    [HttpPost("users/{userId:guid}/permissions")]
    public async Task<IActionResult> AssignPermission(Guid userId, [FromBody] AssignPermissionDto dto)
    {
        var result = await _access.AssignPermissionAsync(userId, dto.Permission);
        return StatusCode(result.StatusCode, result);
    }

    [HttpDelete("users/{userId:guid}/permissions/{permission}")]
    public async Task<IActionResult> RemovePermission(Guid userId, string permission)
    {
        var result = await _access.RemovePermissionAsync(userId, permission);
        return StatusCode(result.StatusCode, result);
    }
}
