
using e_commerce.DTOs.Auth;
using e_commerce.Models.DTOs.Auth;
using e_commerce.Services.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace e_commerce.Controllers;

[ApiController]
[Route("api/admin/users")]
[Authorize(Policy = Permissions.Users.Manage)]
[DisableRateLimiting]
/// <summary>
/// Staff management of user accounts. Needs the Permissions.Users.Manage permission.
/// Roles and permissions of users are managed in AdminAccessController (/api/admin/...).
/// </summary>
public class AdminUsersController : ControllerBase
{
    private readonly IAuthService _authService;

    public AdminUsersController(IAuthService authService) => _authService = authService;

    /// <summary>
    /// POST /api/admin/users: create a user who is verified straight away (no email sent).
    /// Body: { "email", "password", "fullName", "role" } with role "Customer" or "Admin". 409 if the email exists.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> CreateUser([FromBody] AdminCreateUserDto dto)
    {
        var result = await _authService.AdminCreateUserAsync(dto);
        return StatusCode(result.StatusCode, result);
    }

    /// <summary>
    /// POST /api/admin/users/{userId}/unlock: clear a temporary lockout (does not lift a ban).
    /// </summary>
    [HttpPost("{userId:guid}/unlock")]
    public async Task<IActionResult> UnlockUser(Guid userId)
    {
        var result = await _authService.AdminUnlockUserAsync(userId);
        return StatusCode(result.StatusCode, result);
    }

    /// <summary>
    /// POST /api/admin/users/{userId}/ban: block the account permanently and end all its sessions.
    /// </summary>
    [HttpPost("{userId:guid}/ban")]
    public async Task<IActionResult> BanUser(Guid userId)
    {
        var result = await _authService.AdminBanUserAsync(userId);
        return StatusCode(result.StatusCode, result);
    }

    /// <summary>
    /// POST /api/admin/users/{userId}/unban: lift a ban.
    /// </summary>
    [HttpPost("{userId:guid}/unban")]
    public async Task<IActionResult> UnbanUser(Guid userId)
    {
        var result = await _authService.AdminUnbanUserAsync(userId);
        return StatusCode(result.StatusCode, result);
    }
}