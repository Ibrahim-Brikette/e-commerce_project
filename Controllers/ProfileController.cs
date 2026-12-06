using e_commerce.Infrastructure;
using e_commerce.Models.DTOs;
using e_commerce.Services;
using Microsoft.AspNetCore.Mvc;

namespace e_commerce.Controllers;

/// <summary>
/// The logged-in user's own account (login required).
/// Order history is GET /api/orders.
/// </summary>
[Route("api/account")]
public class ProfileController : UserApiController
{
    private readonly IProfileService _profile;

    public ProfileController(IProfileService profile) => _profile = profile;

    /// <summary>GET /api/account/me: my profile: names, email, phone, roles, permissions, number of orders and addresses.</summary>
    [HttpGet("me")]
    public Task<ProfileDto> Me() => _profile.GetAsync(UserId);

    /// <summary>
    /// PUT /api/account/me: edit my first name, last name and phone.
    /// Body: { "firstName": "Sara", "lastName": "Ben Ali", "phoneNumber": "+21620123456" }
    /// </summary>
    [HttpPut("me")]
    public Task<ProfileDto> Update(UpdateProfileRequest req) => _profile.UpdateAsync(UserId, req);

    /// <summary>
    /// POST /api/account/change-password: change my password.
    /// Body: { "currentPassword": "...", "newPassword": "..." }
    /// On success every session ends (all devices, this one included): log in again with the new password.
    /// 400 if the current password is wrong or the new one is too weak.
    /// </summary>
    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest req)
    {
        await _profile.ChangePasswordAsync(UserId, req);
        // Every session was ended: remove the login cookies of this browser too
        AuthCookies.Clear(Response);
        return Ok(new { message = "Password changed. Please log in again." });
    }
}
