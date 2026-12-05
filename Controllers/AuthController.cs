using e_commerce.DTOs.Auth;
using e_commerce.Services.Auth;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace e_commerce.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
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

        Response.Cookies.Append("refreshToken", result.Data.RefreshToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Expires = result.Data.RefreshTokenExpiresUtc
        });

        return Ok(new { accessToken = result.Data.AccessToken });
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
}