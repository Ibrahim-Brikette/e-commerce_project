using System.Security.Claims;
using e_commerce.DTOs.Auth;
using e_commerce.Services.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace e_commerce.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private const string RefreshCookieName = "refreshToken";
    // The cookie is only sent to /api/auth/* (refresh, logout), not with every request
    private const string RefreshCookiePath = "/api/auth";

    private readonly IAuthService _authService;

    public AuthController(IAuthService authService) => _authService = authService;

    [HttpPost("register")]
    [EnableRateLimiting("AuthStrict")]
    public async Task<IActionResult> Register([FromBody] RegisterDto dto)
    {
        var result = await _authService.RegisterAsync(dto);
        return StatusCode(result.StatusCode, result);
    }

    [HttpPost("verify-email")]
    public async Task<IActionResult> VerifyEmail([FromBody] VerifyEmailDto dto)
    {
        var result = await _authService.VerifyEmailAsync(dto);
        return StatusCode(result.StatusCode, result);
    }

    [HttpPost("resend-verification")]
    [EnableRateLimiting("AuthStrict")]
    public async Task<IActionResult> ResendVerification([FromBody] ResendVerificationDto dto)
    {
        var result = await _authService.ResendVerificationAsync(dto);
        return StatusCode(result.StatusCode, result);
    }

    [HttpPost("login")]
    [EnableRateLimiting("AuthStrict")]
    public async Task<IActionResult> Login([FromBody] LoginDto dto)
    {
        var result = await _authService.LoginAsync(dto);
        if (!result.Succeeded || result.Data is null)
            return StatusCode(result.StatusCode, new { result.Message, result.Errors });

        SetRefreshCookie(result.Data);
        return Ok(new { accessToken = result.Data.AccessToken });
    }

    // Exchanges the refresh cookie for a new access token, and rotates the refresh token
    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh()
    {
        var result = await _authService.RefreshAsync(Request.Cookies[RefreshCookieName]);
        if (!result.Succeeded || result.Data is null)
        {
            DeleteRefreshCookie();
            return StatusCode(result.StatusCode, new { result.Message });
        }

        SetRefreshCookie(result.Data);
        return Ok(new { accessToken = result.Data.AccessToken });
    }

    // Ends the current session only. Works even if the access token has already expired.
    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        var result = await _authService.LogoutAsync(Request.Cookies[RefreshCookieName]);
        DeleteRefreshCookie();
        return StatusCode(result.StatusCode, result);
    }

    // Ends every session of the logged-in user (all devices)
    [HttpPost("logout-all")]
    [Authorize]
    public async Task<IActionResult> LogoutAll()
    {
        // MapInboundClaims = false, so the user id stays in the raw "sub" claim
        var sub = User.FindFirstValue("sub");
        if (!Guid.TryParse(sub, out var userId))
            return Unauthorized();

        var result = await _authService.LogoutAllAsync(userId);
        DeleteRefreshCookie();
        return StatusCode(result.StatusCode, result);
    }

    [HttpPost("forgot-password")]
    [EnableRateLimiting("AuthStrict")]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordDto dto)
    {
        var result = await _authService.ForgotPasswordAsync(dto);
        return StatusCode(result.StatusCode, result);
    }

    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordDto dto)
    {
        var result = await _authService.ResetPasswordAsync(dto);
        return StatusCode(result.StatusCode, result);
    }

    [HttpPost("restore-account")]
    public async Task<IActionResult> RestoreAccount([FromBody] RestoreAccountDto dto)
    {
        var result = await _authService.RestoreAccountAsync(dto);
        return StatusCode(result.StatusCode, result);
    }

    private void SetRefreshCookie(AuthTokensDto tokens)
    {
        Response.Cookies.Append(RefreshCookieName, tokens.RefreshToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = RefreshCookiePath,
            Expires = tokens.RefreshTokenExpiresUtc
        });
    }

    private void DeleteRefreshCookie()
    {
        // Path must match the one used when setting the cookie, or the browser keeps it
        Response.Cookies.Delete(RefreshCookieName, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = RefreshCookiePath
        });
    }
}
