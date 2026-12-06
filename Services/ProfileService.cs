using e_commerce.Exceptions;
using e_commerce.Models.Data;
using e_commerce.Models.DTOs;
using e_commerce.Models.Entities;
using e_commerce.Repositories;
using e_commerce.Services.Auth;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace e_commerce.Services;

// The logged-in user's own profile: view, edit name and phone, change password.
// (Changing the email is not offered: it would need a new verification email.)
public interface IProfileService
{
    Task<ProfileDto> GetAsync(Guid userId);
    Task<ProfileDto> UpdateAsync(Guid userId, UpdateProfileRequest request);
    Task ChangePasswordAsync(Guid userId, ChangePasswordRequest request);
}

public class ProfileService : IProfileService
{
    private readonly UserManager<User> _userManager;
    private readonly IAccessControlService _access;
    private readonly IRefreshTokenRepository _refreshTokens;
    private readonly AppDbContext _db;

    public ProfileService(UserManager<User> userManager, IAccessControlService access,
        IRefreshTokenRepository refreshTokens, AppDbContext db)
    {
        _userManager = userManager;
        _access = access;
        _refreshTokens = refreshTokens;
        _db = db;
    }

    public async Task<ProfileDto> GetAsync(Guid userId)
    {
        var user = await FindUserAsync(userId);

        // Roles and permissions (from roles + given directly), same rule as the login token
        var access = await _access.GetUserAccessAsync(userId);
        var roles = access.Data?.Roles ?? Array.Empty<string>();
        var permissions = access.Data?.EffectivePermissions ?? Array.Empty<string>();

        var orderCount = await _db.Orders.CountAsync(o => o.UserId == userId);
        var addressCount = await _db.Set<Adress>().CountAsync(a => a.UserId == userId);

        return new ProfileDto(user.Id, user.Email, user.EmailConfirmed, user.FirstName, user.LastName,
            user.FullName, user.PhoneNumber, roles, permissions, orderCount, addressCount);
    }

    public async Task<ProfileDto> UpdateAsync(Guid userId, UpdateProfileRequest request)
    {
        var user = await FindUserAsync(userId);

        user.FirstName = request.FirstName.Trim();
        user.LastName = request.LastName.Trim();
        user.FullName = $"{user.FirstName} {user.LastName}";
        user.PhoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim();

        var result = await _userManager.UpdateAsync(user);
        if (!result.Succeeded)
            throw new ArgumentException(string.Join(" ", result.Errors.Select(e => e.Description)));

        return await GetAsync(userId);
    }

    // On success every session is ended (all refresh tokens revoked): the user logs in again
    // with the new password on every device, including this one.
    public async Task ChangePasswordAsync(Guid userId, ChangePasswordRequest request)
    {
        var user = await FindUserAsync(userId);

        var result = await _userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded)
            throw new ArgumentException(string.Join(" ", result.Errors.Select(e => e.Description)));

        await _refreshTokens.RevokeAllUserTokensAsync(userId);
        await _refreshTokens.SaveChangesAsync();
    }

    private async Task<User> FindUserAsync(Guid userId) =>
        await _userManager.FindByIdAsync(userId.ToString())
        ?? throw new NotFoundException("User not found.");
}
