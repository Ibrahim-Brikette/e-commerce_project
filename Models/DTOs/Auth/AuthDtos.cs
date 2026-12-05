using System.ComponentModel.DataAnnotations;

namespace e_commerce.DTOs.Auth;

public record RegisterDto(
    [Required] string FirstName,
    [Required] string LastName,
    [Required] String PhoneNumber,
    [Required, EmailAddress] string Email,
    [Required, MinLength(8)] string Password,
    [Required] string UserName);

public record VerifyEmailDto([Required] string Code);

public record ResendVerificationDto([Required, EmailAddress] string Email);

public record LoginDto(
    [Required, EmailAddress] string Email,
    [Required] string Password);

public record ForgotPasswordDto([Required, EmailAddress] string Email);

public record ResetPasswordDto(
    [Required] string Code,
    [Required, MinLength(8)] string NewPassword);

public record RestoreAccountDto(
    [Required] string Code,
    [Required, MinLength(8)] string NewPassword);

public record AdminCreateUserDto(
    [Required, EmailAddress] string Email,
    [Required, MinLength(8)] string Password,
    [Required] string FullName,
    [Required] string Role);

public record AuthTokensDto(string AccessToken, string RefreshToken, DateTime RefreshTokenExpiresUtc);

public record ServiceResult(bool Succeeded, int StatusCode, string Message, IEnumerable<string>? Errors = null)
{
    public static ServiceResult Ok(string message) => new(true, 200, message);
    public static ServiceResult Fail(int statusCode, string message, IEnumerable<string>? errors = null) =>
        new(false, statusCode, message, errors);
}

public record ServiceResult<T>(bool Succeeded, int StatusCode, string Message, T? Data = default, IEnumerable<string>? Errors = null)
{
    public static ServiceResult<T> Ok(T data, string message = "Success") => new(true, 200, message, data);
    public static ServiceResult<T> Fail(int statusCode, string message, IEnumerable<string>? errors = null) =>
        new(false, statusCode, message, default, errors);
}