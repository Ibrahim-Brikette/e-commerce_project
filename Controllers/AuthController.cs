using System.Security.Claims;
using e_commerce.DTOs.Auth;
using e_commerce.Infrastructure;
using e_commerce.Services.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace e_commerce.Controllers;

[ApiController]
[Route("api/auth")]
/// <summary>
/// Authentication API: sign-up, email verification, login, token refresh, logout, password reset,
/// account restore after lockout. Public endpoints, except logout-all (login required).
/// </summary>
public class AuthController : ControllerBase
{
    private readonly IAuthService _authService;

    public AuthController(IAuthService authService) => _authService = authService;

    /// <summary>
    /// POST /api/auth/register: create a customer account (role Customer) and email a verification link.
    /// Body: { "firstName", "lastName", "phoneNumber", "email", "userName", "password" } (all required, password 8+ chars with upper, lower, digit, symbol).
    /// 409 if the email is already used. The account cannot log in until the email is verified.
    /// </summary>
    [HttpPost("register")]
    [EnableRateLimiting("AuthStrict")]
    public async Task<IActionResult> Register([FromBody] RegisterDto dto)
    {
        var result = await _authService.RegisterAsync(dto);
        return StatusCode(result.StatusCode, result);
    }

    /// <summary>
    /// POST /api/auth/verify-email: confirm the email with the code from the link. Body: { "code": "..." }.
    /// </summary>
    [HttpPost("verify-email")]
    public async Task<IActionResult> VerifyEmail([FromBody] VerifyEmailDto dto)
    {
        var result = await _authService.VerifyEmailAsync(dto);
        return StatusCode(result.StatusCode, result);
    }

    /// <summary>
    /// POST /api/auth/resend-verification: send a new verification link. Body: { "email": "..." }.
    /// Always answers 200 with the same message, so nobody can test which emails exist.
    /// </summary>
    [HttpPost("resend-verification")]
    [EnableRateLimiting("AuthStrict")]
    public async Task<IActionResult> ResendVerification([FromBody] ResendVerificationDto dto)
    {
        var result = await _authService.ResendVerificationAsync(dto);
        return StatusCode(result.StatusCode, result);
    }

    /// <summary>
    /// POST /api/auth/login. Body: { "email", "password" }.
    /// 200: { "accessToken": "..." } (valid 15 min) + an HttpOnly "refreshToken" cookie (valid 7 days).
    /// Send the access token as "Authorization: Bearer ..." on other requests.
    /// 401 wrong email/password, 403 email not verified or account banned, 423 temporarily locked after repeated failures.
    /// </summary>
    [HttpPost("login")]
    [EnableRateLimiting("AuthStrict")]
    public async Task<IActionResult> Login([FromBody] LoginDto dto)
    {
        var result = await _authService.LoginAsync(dto);
        if (!result.Succeeded || result.Data is null)
            return StatusCode(result.StatusCode, new { result.Message, result.Errors });

        // Browser: both tokens in HttpOnly cookies. Bruno / mobile: the access token in the JSON.
        AuthCookies.Set(Response, result.Data);
        return Ok(new { accessToken = result.Data.AccessToken });
    }

    /// <summary>
    /// POST /api/auth/refresh: no body; uses the refreshToken cookie.
    /// 200: a new { "accessToken" } and a new refresh cookie (the old one stops working: rotation).
    /// Reusing an old refresh token ends every session of that user.
    /// </summary>
    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh()
    {
        var result = await _authService.RefreshAsync(Request.Cookies[AuthCookies.RefreshToken]);
        if (!result.Succeeded || result.Data is null)
        {
            AuthCookies.Clear(Response);
            return StatusCode(result.StatusCode, new { result.Message });
        }

        AuthCookies.Set(Response, result.Data);
        return Ok(new { accessToken = result.Data.AccessToken });
    }

    /// <summary>
    /// POST /api/auth/logout: ends this session (revokes the refresh cookie). Works even with an expired access token.
    /// </summary>
    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        var result = await _authService.LogoutAsync(Request.Cookies[AuthCookies.RefreshToken]);
        AuthCookies.Clear(Response);
        return StatusCode(result.StatusCode, result);
    }

    /// <summary>
    /// POST /api/auth/logout-all: ends every session of the logged-in user, on all devices (login required).
    /// </summary>
    [HttpPost("logout-all")]
    [Authorize]
    public async Task<IActionResult> LogoutAll()
    {
        // MapInboundClaims = false, so the user id stays in the raw "sub" claim
        var sub = User.FindFirstValue("sub");
        if (!Guid.TryParse(sub, out var userId))
            return Unauthorized();

        var result = await _authService.LogoutAllAsync(userId);
        AuthCookies.Clear(Response);
        return StatusCode(result.StatusCode, result);
    }

    /// <summary>
    /// POST /api/auth/forgot-password: email a password reset link (valid 15 min). Body: { "email": "..." }.
    /// Always answers 200 with the same message. Works for locked accounts, not for banned ones.
    /// </summary>
    [HttpPost("forgot-password")]
    [EnableRateLimiting("AuthStrict")]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordDto dto)
    {
        var result = await _authService.ForgotPasswordAsync(dto);
        return StatusCode(result.StatusCode, result);
    }

    /// <summary>
    /// POST /api/auth/reset-password: set a new password with the code from the email.
    /// Body: { "code": "...", "newPassword": "..." }. Also unlocks the account and ends all sessions.
    /// </summary>
    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordDto dto)
    {
        var result = await _authService.ResetPasswordAsync(dto);
        return StatusCode(result.StatusCode, result);
    }

    /// <summary>
    /// POST /api/auth/restore-account: unlock a locked account with the code from the "account locked" email
    /// and set a new password. Body: { "code": "...", "newPassword": "..." }.
    /// </summary>
    [HttpPost("restore-account")]
    public async Task<IActionResult> RestoreAccount([FromBody] RestoreAccountDto dto)
    {
        var result = await _authService.RestoreAccountAsync(dto);
        return StatusCode(result.StatusCode, result);
    }
}
