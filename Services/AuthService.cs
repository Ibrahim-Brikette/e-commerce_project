using System.Security.Cryptography;
using System.Text;
using e_commerce.DTOs.Auth;
using e_commerce.Models.Entities;
using e_commerce.Repositories;
using e_commerce.Services.Email;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;

namespace e_commerce.Services.Auth;

public interface IAuthService
{
    Task<ServiceResult> RegisterAsync(RegisterDto dto);
    Task<ServiceResult> VerifyEmailAsync(VerifyEmailDto dto);
    Task<ServiceResult> ResendVerificationAsync(ResendVerificationDto dto);
    Task<ServiceResult<AuthTokensDto>> LoginAsync(LoginDto dto);
    Task<ServiceResult> ForgotPasswordAsync(ForgotPasswordDto dto);
    Task<ServiceResult> ResetPasswordAsync(ResetPasswordDto dto);
    Task<ServiceResult> RestoreAccountAsync(RestoreAccountDto dto);

    // Admin operations (bypass verification & public lockout rules)
    Task<ServiceResult<Guid>> AdminCreateUserAsync(AdminCreateUserDto dto);
    Task<ServiceResult> AdminUnlockUserAsync(Guid userId);
}
public class AuthService : IAuthService
{
    private readonly UserManager<User> _userManager;
    private readonly RoleManager<Role> _roleManager;
    private readonly ITokenService _tokenService;
    private readonly IEmailService _emailService;
    private readonly IRefreshTokenRepository _refreshTokenRepo;
    private readonly IUserActionTokenRepository _actionTokenRepo;

    public AuthService(
        UserManager<User> userManager,
        RoleManager<Role> roleManager,
        ITokenService tokenService,
        IEmailService emailService,
        IRefreshTokenRepository refreshTokenRepo,
        IUserActionTokenRepository actionTokenRepo)
    {
        _userManager = userManager;
        _roleManager = roleManager;
        _tokenService = tokenService;
        _emailService = emailService;
        _refreshTokenRepo = refreshTokenRepo;
        _actionTokenRepo = actionTokenRepo;
    }

    // 1. PUBLIC SIGNUP + EMAIL VERIFICATION
    public async Task<ServiceResult> RegisterAsync(RegisterDto dto)
    {
        if (await _userManager.FindByEmailAsync(dto.Email) is not null)
            return ServiceResult.Fail(409, "An account with this email already exists.");

        var user = new User
        {
            UserName = dto.Email,
            FirstName = dto.FirstName,
            LastName = dto.LastName,
            PhoneNumber = dto.PhoneNumber,
            FullName = dto.FirstName + " " + dto.LastName,
            EmailConfirmed = false
        };

        var createResult = await _userManager.CreateAsync(user, dto.Password);
        if (!createResult.Succeeded)
            return ServiceResult.Fail(400, "Registration failed.", createResult.Errors.Select(e => e.Description));

        // Always hardcode Customer for public signup
        await _userManager.AddToRoleAsync(user, "Customer");

        var rawCode = await CreateActionTokenAsync(user.Id, ActionTokenPurpose.EmailVerification, TimeSpan.FromHours(24));
        await _emailService.SendVerificationEmailAsync(user.Email!, rawCode);

        return ServiceResult.Ok("Account created. Please check your email to verify your account.");
    }

    public async Task<ServiceResult> VerifyEmailAsync(VerifyEmailDto dto)
    {
        var tokenHash = HashCode(dto.Code);
        var actionToken = await _actionTokenRepo.GetValidTokenAsync(tokenHash, ActionTokenPurpose.EmailVerification);
        if (actionToken is null)
            return ServiceResult.Fail(400, "Verification link is invalid or has expired.");

        var user = actionToken.User;
        if (!user.EmailConfirmed)
        {
            var identityToken = await _userManager.GenerateEmailConfirmationTokenAsync(user);
            var confirmResult = await _userManager.ConfirmEmailAsync(user, identityToken);
            if (!confirmResult.Succeeded)
                return ServiceResult.Fail(400, "Could not verify email.", confirmResult.Errors.Select(e => e.Description));
        }

        actionToken.IsUsed = true;
        _actionTokenRepo.Update(actionToken);
        await _actionTokenRepo.SaveAsync();

        return ServiceResult.Ok("Email verified successfully. You can now log in.");
    }

    public async Task<ServiceResult> ResendVerificationAsync(ResendVerificationDto dto)
    {
        var user = await _userManager.FindByEmailAsync(dto.Email);
        // Generic response prevents email enumeration
        if (user is null || user.EmailConfirmed || user.IsPermanentlyBlocked)
            return ServiceResult.Ok("If an unverified account exists for this email, a new link has been sent.");

        var rawCode = await CreateActionTokenAsync(user.Id, ActionTokenPurpose.EmailVerification, TimeSpan.FromHours(24));
        await _emailService.SendVerificationEmailAsync(user.Email!, rawCode);

        return ServiceResult.Ok("If an unverified account exists for this email, a new link has been sent.");
    }

    // 2. LOGIN WITH 3 / 6 / 8 PROGRESSIVE LOCKOUT
    public async Task<ServiceResult<AuthTokensDto>> LoginAsync(LoginDto dto)
    {
        var user = await _userManager.FindByEmailAsync(dto.Email);
        if (user is null)
            return ServiceResult<AuthTokensDto>.Fail(401, "Invalid email or password.");

        var nowUtc = DateTime.UtcNow;

        // Check permanent block / 8th-attempt restore window first
        if (user.IsPermanentlyBlocked)
        {
            if (user.RestoreDeadlineUtc.HasValue && user.RestoreDeadlineUtc.Value > nowUtc)
            {
                var minsLeft = Math.Ceiling((user.RestoreDeadlineUtc.Value - nowUtc).TotalMinutes);
                return ServiceResult<AuthTokensDto>.Fail(
                    403,
                    $"Account locked after 8 failed attempts. Use the restore email within {minsLeft} minute(s) or your account will be permanently blocked.");
            }

            return ServiceResult<AuthTokensDto>.Fail(403, "Account is permanently blocked. Contact an administrator.");
        }

        // Check active 10m / 30m temporary lockout BEFORE verifying password
        if (user.LockoutEnd.HasValue && user.LockoutEnd.Value > DateTimeOffset.UtcNow)
        {
            var minsLeft = Math.Ceiling((user.LockoutEnd.Value - DateTimeOffset.UtcNow).TotalMinutes);
            return ServiceResult<AuthTokensDto>.Fail(
                423,
                $"Too many failed attempts. Try again in {minsLeft} minute(s).");
        }

        // Block login until email is verified
        if (!user.EmailConfirmed)
            return ServiceResult<AuthTokensDto>.Fail(403, "Please verify your email address before logging in.");

        // Verify password manually so Identity does not reset our progressive counter
        var isValidPassword = await _userManager.CheckPasswordAsync(user, dto.Password);
        if (!isValidPassword)
            return await HandleFailedLoginAsync(user);

        // Success: reset failure count & clear expired lockout
        if (user.AccessFailedCount > 0 || user.LockoutEnd.HasValue)
        {
            user.AccessFailedCount = 0;
            user.LockoutEnd = null;
            await _userManager.UpdateAsync(user);
        }

        var accessToken = await _tokenService.GenerateAccessTokenAsync(user);
        var rawRefreshToken = _tokenService.GenerateRefreshToken();
        var refreshExpiry = DateTime.UtcNow.AddDays(7);

        await _refreshTokenRepo.AddAsync(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = _tokenService.HashToken(rawRefreshToken),
            ExpiresAt = refreshExpiry
        });
        await _refreshTokenRepo.SaveChangesAsync();

        return ServiceResult<AuthTokensDto>.Ok(new AuthTokensDto(accessToken, rawRefreshToken, refreshExpiry));
    }

    private async Task<ServiceResult<AuthTokensDto>> HandleFailedLoginAsync(User user)
    {
        user.AccessFailedCount++;

        if (user.AccessFailedCount == 3)
        {
            user.LockoutEnd = DateTimeOffset.UtcNow.AddMinutes(10);
            await _userManager.UpdateAsync(user);
            return ServiceResult<AuthTokensDto>.Fail(423, "3 wrong passwords entered. Account locked for 10 minutes.");
        }

        if (user.AccessFailedCount == 6)
        {
            user.LockoutEnd = DateTimeOffset.UtcNow.AddMinutes(30);
            await _userManager.UpdateAsync(user);

            var rawCode = await CreateActionTokenAsync(user.Id, ActionTokenPurpose.RestoreLockout6, TimeSpan.FromMinutes(5));
            await _emailService.SendAccountRestoreEmailAsync(user.Email!, rawCode, expiresInMinutes: 5, isFinalWarning: false);

            return ServiceResult<AuthTokensDto>.Fail(
                423,
                "6 wrong passwords entered. Account locked for 30 minutes. A 5-minute restore link has been sent to your email.");
        }

        if (user.AccessFailedCount >= 8)
        {
            user.IsPermanentlyBlocked = true;
            user.LockoutEnd = null;
            user.RestoreDeadlineUtc = DateTime.UtcNow.AddMinutes(20);
            await _userManager.UpdateAsync(user);

            // Invalidate active JWTs (via SecurityStamp) and all Refresh Tokens
            await _userManager.UpdateSecurityStampAsync(user);
            await _refreshTokenRepo.RevokeAllUserTokensAsync(user.Id);
            await _refreshTokenRepo.SaveChangesAsync();

            var rawCode = await CreateActionTokenAsync(user.Id, ActionTokenPurpose.RestoreLockout8, TimeSpan.FromMinutes(20));
            await _emailService.SendAccountRestoreEmailAsync(user.Email!, rawCode, expiresInMinutes: 20, isFinalWarning: true);

            return ServiceResult<AuthTokensDto>.Fail(
                403,
                "8 wrong passwords entered. A restore email valid for 20 minutes has been sent. Missing it will permanently block your account.");
        }

        await _userManager.UpdateAsync(user);
        return ServiceResult<AuthTokensDto>.Fail(401, "Invalid email or password.");
    }

    // 3. FORGOT & RESET PASSWORD
    public async Task<ServiceResult> ForgotPasswordAsync(ForgotPasswordDto dto)
    {
        var user = await _userManager.FindByEmailAsync(dto.Email);
        // Never reveal whether email exists, and never let permanently blocked users bypass via Forgot Password
        if (user is null || !user.EmailConfirmed || user.IsPermanentlyBlocked)
            return ServiceResult.Ok("If an account exists for that email, a password reset link has been sent.");

        var rawCode = await CreateActionTokenAsync(user.Id, ActionTokenPurpose.PasswordReset, TimeSpan.FromMinutes(15));
        await _emailService.SendPasswordResetEmailAsync(user.Email!, rawCode);

        return ServiceResult.Ok("If an account exists for that email, a password reset link has been sent.");
    }

    public async Task<ServiceResult> ResetPasswordAsync(ResetPasswordDto dto)
    {
        var tokenHash = HashCode(dto.Code);
        var actionToken = await _actionTokenRepo.GetValidTokenAsync(tokenHash, ActionTokenPurpose.PasswordReset);
        if (actionToken is null)
            return ServiceResult.Fail(400, "Reset link is invalid or has expired.");

        var user = actionToken.User;
        if (user.IsPermanentlyBlocked)
            return ServiceResult.Fail(403, "Account is blocked. Please use the account restore flow or contact support.");

        var identityResetToken = await _userManager.GeneratePasswordResetTokenAsync(user);
        var resetResult = await _userManager.ResetPasswordAsync(user, identityResetToken, dto.NewPassword);
        if (!resetResult.Succeeded)
            return ServiceResult.Fail(400, "Password does not meet requirements.", resetResult.Errors.Select(e => e.Description));

        user.AccessFailedCount = 0;
        user.LockoutEnd = null;
        await _userManager.UpdateAsync(user);

        actionToken.IsUsed = true;
        _actionTokenRepo.Update(actionToken);
        await _refreshTokenRepo.RevokeAllUserTokensAsync(user.Id);
        await _actionTokenRepo.SaveAsync();

        return ServiceResult.Ok("Password reset successfully. Please log in with your new password.");
    }

    // 4. RESTORE LOCKED ACCOUNT (Handles both 6th-attempt 5m link & 8th-attempt 20m link)
    public async Task<ServiceResult> RestoreAccountAsync(RestoreAccountDto dto)
    {
        var tokenHash = HashCode(dto.Code);
        var actionToken = await _actionTokenRepo.GetValidTokenAsync(
            tokenHash,
            ActionTokenPurpose.RestoreLockout6,
            ActionTokenPurpose.RestoreLockout8);

        if (actionToken is null)
            return ServiceResult.Fail(400, "Restore link is invalid or has expired.");

        var user = actionToken.User;

        // Enforce the strict 20-minute deadline for 8th-attempt lockouts
        if (actionToken.Purpose == ActionTokenPurpose.RestoreLockout8 &&
            (!user.RestoreDeadlineUtc.HasValue || user.RestoreDeadlineUtc.Value < DateTime.UtcNow))
        {
            return ServiceResult.Fail(403, "The 20-minute restore window has expired. Account is permanently blocked.");
        }

        // Reset password (validates strength & rotates SecurityStamp automatically)
        var identityResetToken = await _userManager.GeneratePasswordResetTokenAsync(user);
        var resetResult = await _userManager.ResetPasswordAsync(user, identityResetToken, dto.NewPassword);
        if (!resetResult.Succeeded)
            return ServiceResult.Fail(400, "Password does not meet requirements.", resetResult.Errors.Select(e => e.Description));

        // Clear all lockout flags & burn token
        user.AccessFailedCount = 0;
        user.LockoutEnd = null;
        user.IsPermanentlyBlocked = false;
        user.RestoreDeadlineUtc = null;
        await _userManager.UpdateAsync(user);

        actionToken.IsUsed = true;
        _actionTokenRepo.Update(actionToken);
        await _refreshTokenRepo.RevokeAllUserTokensAsync(user.Id);
        await _actionTokenRepo.SaveAsync();

        return ServiceResult.Ok("Account restored and password updated. You can now log in.");
    }

    // 5. ADMIN USER CREATION & UNLOCK (Bypasses verification & public rate limits)
    public async Task<ServiceResult<Guid>> AdminCreateUserAsync(AdminCreateUserDto dto)
    {
        if (await _userManager.FindByEmailAsync(dto.Email) is not null)
            return ServiceResult<Guid>.Fail(409, "A user with this email already exists.");

        if (!await _roleManager.RoleExistsAsync(dto.Role))
            return ServiceResult<Guid>.Fail(400, $"Role '{dto.Role}' does not exist.");

        var user = new User
        {
            UserName = dto.Email,
            Email = dto.Email,
            FullName = dto.FullName,
            EmailConfirmed = true // Admin-created accounts skip email verification
        };

        var createResult = await _userManager.CreateAsync(user, dto.Password);
        if (!createResult.Succeeded)
            return ServiceResult<Guid>.Fail(400, "Could not create user.", createResult.Errors.Select(e => e.Description));

        await _userManager.AddToRoleAsync(user, dto.Role);

        return ServiceResult<Guid>.Ok(user.Id, "User created and verified.");
    }

    public async Task<ServiceResult> AdminUnlockUserAsync(Guid userId)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null)
            return ServiceResult.Fail(404, "User not found.");

        user.AccessFailedCount = 0;
        user.LockoutEnd = null;
        user.IsPermanentlyBlocked = false;
        user.RestoreDeadlineUtc = null;

        await _userManager.UpdateAsync(user);
        await _actionTokenRepo.InvalidateActiveTokensAsync(
            user.Id,
            ActionTokenPurpose.RestoreLockout6,
            ActionTokenPurpose.RestoreLockout8);
        await _actionTokenRepo.SaveAsync();

        return ServiceResult.Ok("User account has been unlocked.");
    }

    // HELPERS
    private async Task<string> CreateActionTokenAsync(Guid userId, ActionTokenPurpose purpose, TimeSpan lifetime)
    {
        await _actionTokenRepo.InvalidateActiveTokensAsync(userId, purpose);

        var rawCode = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(48));
        var token = new UserActionToken
        {
            UserId = userId,
            TokenHash = HashCode(rawCode),
            Purpose = purpose,
            ExpiresAtUtc = DateTime.UtcNow.Add(lifetime)
        };

        await _actionTokenRepo.AddAsync(token);
        await _actionTokenRepo.SaveAsync();

        return rawCode;
    }

    private static string HashCode(string rawCode) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawCode)));
}