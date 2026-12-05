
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
public class AdminUsersController : ControllerBase
{
    private readonly IAuthService _authService;

    public AdminUsersController(IAuthService authService) => _authService = authService;

    [HttpPost]
    public async Task<IActionResult> CreateUser([FromBody] AdminCreateUserDto dto)
    {
        var result = await _authService.AdminCreateUserAsync(dto);
        return StatusCode(result.StatusCode, result);
    }

    [HttpPost("{userId:guid}/unlock")]
    public async Task<IActionResult> UnlockUser(Guid userId)
    {
        var result = await _authService.AdminUnlockUserAsync(userId);
        return StatusCode(result.StatusCode, result);
    }
}