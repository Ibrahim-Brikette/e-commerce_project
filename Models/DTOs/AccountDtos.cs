using System.ComponentModel.DataAnnotations;

namespace e_commerce.Models.DTOs;

public record ProfileDto(
    Guid Id,
    string? Email,
    bool EmailConfirmed,
    string FirstName,
    string LastName,
    string FullName,
    string? PhoneNumber,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions,
    int OrderCount,
    int AddressCount);

public record UpdateProfileRequest(
    [Required, MaxLength(100)] string FirstName,
    [Required, MaxLength(100)] string LastName,
    [Phone, MaxLength(30)] string? PhoneNumber);

public record ChangePasswordRequest(
    [Required] string CurrentPassword,
    [Required, MinLength(8)] string NewPassword);
