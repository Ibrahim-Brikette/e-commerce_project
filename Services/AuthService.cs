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
    // When the account is locked right now: the moment it unlocks (UTC), for the login page's countdown. Otherwise null.
    Task<DateTimeOffset?> GetLockoutEndAsync(string email);
    Task<ServiceResult<AuthTokensDto>> RefreshAsync(string? rawRefreshToken);
    Task<ServiceResult> LogoutAsync(string? rawRefreshToken);
    Task<ServiceResult> LogoutAllAsync(Guid userId);
    Task<ServiceResult> ForgotPasswordAsync(ForgotPasswordDto dto);
    Task<ServiceResult> ResetPasswordAsync(ResetPasswordDto dto);
    Task<ServiceResult> RestoreAccountAsync(RestoreAccountDto dto);

    // Admin operations (bypass verification & public lockout rules)
    Task<ServiceResult<Guid>> AdminCreateUserAsync(AdminCreateUserDto dto);
    Task<ServiceResult> AdminUnlockUserAsync(Guid userId);
    Task<ServiceResult> AdminBanUserAsync(Guid userId);
    Task<ServiceResult> AdminUnbanUserAsync(Guid userId);
}

public class AuthService : IAuthService
{
    // Lockout policy: every 3 failed attempts locks the account, for longer each time.
    // 3 fails -> 5 min, 6 fails -> 15 min, 9 / 12 / 15 ... fails -> 60 min.
    // From the second lockout on, a restore link is emailed so the real owner can unlock immediately.
    // Failed logins NEVER ban an account permanently: that would let anyone who knows an email address
    // lock its owner out forever. Banning is an admin-only action (IsBanned).
    private const int AttemptsPerLockout = 3;
    private static readonly int[] LockoutMinutesByLevel = { 5, 15, 60 };
    private const int RestoreLinkMinutes = 30;

    private readonly UserManager<User> _userManager;
    private readonly RoleManager<Role> _roleManager;
    private readonly ITokenService _tokenService;
    private readonly IEmailService _emailService;
    private readonly IRefreshTokenRepository _refreshTokenRepo;
    private readonly IUserActionTokenRepository _actionTokenRepo;
    private readonly int _refreshTokenDays;
    private readonly ILogger<AuthService> _logger;

    public AuthService(
        UserManager<User> userManager,
        RoleManager<Role> roleManager,
        ITokenService tokenService,
        IEmailService emailService,
        IRefreshTokenRepository refreshTokenRepo,
        IUserActionTokenRepository actionTokenRepo,
        IConfiguration config,
        ILogger<AuthService> logger)
    {
        _userManager = userManager;
        _roleManager = roleManager;
        _tokenService = tokenService;
        _emailService = emailService;
        _refreshTokenRepo = refreshTokenRepo;
        _actionTokenRepo = actionTokenRepo;
        _refreshTokenDays = config.GetValue("JwtSettings:RefreshTokenExpirationDays", 7);
        _logger = logger;
    }

    // 1. PUBLIC SIGNUP + EMAIL VERIFICATION
    public async Task<ServiceResult> RegisterAsync(RegisterDto dto)
    {
        if (await _userManager.FindByEmailAsync(dto.Email) is not null)
            return ServiceResult.Fail(409, "An account with this email already exists.");

        var user = new User
        {
            UserName = dto.UserName, // the username chosen in the form (it used to be replaced by the email)
            Email = dto.Email,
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
        var roleResult = await _userManager.AddToRoleAsync(user, "Customer");
        if (!roleResult.Succeeded)
            return ServiceResult.Fail(500, "Account created but the Customer role could not be assigned.", roleResult.Errors.Select(e => e.Description));

        var rawCode = await CreateActionTokenAsync(user.Id, ActionTokenPurpose.EmailVerification, TimeSpan.FromHours(24));
        var sent = await TrySendEmailAsync(() => _emailService.SendVerificationEmailAsync(user.Email!, rawCode), "verification", user.Id);
        if (!sent)
            return ServiceResult.Ok("Account created, but the verification email could not be sent. Use \"resend verification\" to try again.");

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
        if (user is null || user.EmailConfirmed || user.IsBanned)
            return ServiceResult.Ok("If an unverified account exists for this email, a new link has been sent.");

        var rawCode = await CreateActionTokenAsync(user.Id, ActionTokenPurpose.EmailVerification, TimeSpan.FromHours(24));
        await TrySendEmailAsync(() => _emailService.SendVerificationEmailAsync(user.Email!, rawCode), "verification", user.Id);

        return ServiceResult.Ok("If an unverified account exists for this email, a new link has been sent.");
    }

    // 2. LOGIN WITH ESCALATING TEMPORARY LOCKOUT
    public async Task<ServiceResult<AuthTokensDto>> LoginAsync(LoginDto dto)
    {
        var user = await _userManager.FindByEmailAsync(dto.Email);
        if (user is null)
            return ServiceResult<AuthTokensDto>.Fail(401, "Invalid email or password.");

        if (user.IsBanned)
            return ServiceResult<AuthTokensDto>.Fail(403, "This account has been suspended. Please contact support.");

        // Check the lockout BEFORE the password, otherwise a locked account could still be brute-forced
        if (IsLockedOut(user, out var minutesLeft))
            return ServiceResult<AuthTokensDto>.Fail(423, $"Too many failed attempts. Try again in {minutesLeft} minute(s), or use the link sent to your email.");

        // Verify password manually so Identity does not reset our progressive counter
        var isValidPassword = await _userManager.CheckPasswordAsync(user, dto.Password);
        if (!isValidPassword)
            return await HandleFailedLoginAsync(user);

        // Only reveal "not verified" to someone who knows the password
        if (!user.EmailConfirmed)
            return ServiceResult<AuthTokensDto>.Fail(403, "Please verify your email address before logging in.");

        // Success: reset failure count & clear expired lockout
        if (user.AccessFailedCount > 0 || user.LockoutEnd.HasValue)
        {
            user.AccessFailedCount = 0;
            user.LockoutEnd = null;
            await _userManager.UpdateAsync(user);
        }

        var tokens = await IssueTokensAsync(user);
        await _refreshTokenRepo.SaveChangesAsync();

        return ServiceResult<AuthTokensDto>.Ok(tokens);
    }

    private async Task<ServiceResult<AuthTokensDto>> HandleFailedLoginAsync(User user)
    {
        user.AccessFailedCount++;

        if (user.AccessFailedCount % AttemptsPerLockout != 0)
        {
            // UpdateAsync checks the ConcurrencyStamp, so two simultaneous failures cannot both
            // write the same count (one of them fails here and is simply not counted).
            await _userManager.UpdateAsync(user);
            return ServiceResult<AuthTokensDto>.Fail(401, "Invalid email or password.");
        }

        // 1st lockout = level 0, 2nd = level 1, 3rd and later = level 2 (capped)
        var level = Math.Min(user.AccessFailedCount / AttemptsPerLockout - 1, LockoutMinutesByLevel.Length - 1);
        var lockoutMinutes = LockoutMinutesByLevel[level];
        user.LockoutEnd = DateTimeOffset.UtcNow.AddMinutes(lockoutMinutes);

        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
            return ServiceResult<AuthTokensDto>.Fail(401, "Invalid email or password.");

        if (level == 0)
            return ServiceResult<AuthTokensDto>.Fail(423, $"Too many failed attempts. Account locked for {lockoutMinutes} minutes.");

        // Repeated lockouts: email the owner a link to reset the password and unlock right away
        var rawCode = await CreateActionTokenAsync(user.Id, ActionTokenPurpose.AccountRestore, TimeSpan.FromMinutes(RestoreLinkMinutes));
        var sent = await TrySendEmailAsync(
            () => _emailService.SendAccountRestoreEmailAsync(user.Email!, rawCode, RestoreLinkMinutes, lockoutMinutes), "account restore", user.Id);

        return ServiceResult<AuthTokensDto>.Fail(
            423,
            sent
                ? $"Too many failed attempts. Account locked for {lockoutMinutes} minutes. A link to unlock it has been sent to your email."
                : $"Too many failed attempts. Account locked for {lockoutMinutes} minutes.");
    }

    // 3. REFRESH TOKEN ROTATION & LOGOUT
    public async Task<ServiceResult<AuthTokensDto>> RefreshAsync(string? rawRefreshToken)
    {
        if (string.IsNullOrWhiteSpace(rawRefreshToken))
            return ServiceResult<AuthTokensDto>.Fail(401, "Not logged in.");

        var stored = await _refreshTokenRepo.GetByHashAsync(_tokenService.HashToken(rawRefreshToken));
        if (stored is null)
            return ServiceResult<AuthTokensDto>.Fail(401, "Session is invalid. Please log in again.");

        if (stored.IsRevoked)
        {
            // A token that was already rotated is being used again: either it was stolen or
            // replayed. Kill every session of this user so the attacker's copy stops working too.
            if (stored.ReplacedByTokenHash is not null)
            {
                await _refreshTokenRepo.RevokeAllUserTokensAsync(stored.UserId);
                await _refreshTokenRepo.SaveChangesAsync();
            }
            return ServiceResult<AuthTokensDto>.Fail(401, "Session is invalid. Please log in again.");
        }

        if (stored.ExpiresAt <= DateTime.UtcNow)
            return ServiceResult<AuthTokensDto>.Fail(401, "Session has expired. Please log in again.");

        var user = stored.User;
        if (user.IsBanned || !user.EmailConfirmed || IsLockedOut(user, out _))
        {
            Revoke(stored, replacedByHash: null);
            await _refreshTokenRepo.SaveChangesAsync();
            return ServiceResult<AuthTokensDto>.Fail(401, "Session is no longer valid. Please log in again.");
        }

        var tokens = await IssueTokensAsync(user);
        Revoke(stored, replacedByHash: _tokenService.HashToken(tokens.RefreshToken));
        await _refreshTokenRepo.SaveChangesAsync();

        return ServiceResult<AuthTokensDto>.Ok(tokens);
    }

    public async Task<ServiceResult> LogoutAsync(string? rawRefreshToken)
    {
        if (!string.IsNullOrWhiteSpace(rawRefreshToken))
        {
            var stored = await _refreshTokenRepo.GetByHashAsync(_tokenService.HashToken(rawRefreshToken));
            if (stored is not null && !stored.IsRevoked)
            {
                Revoke(stored, replacedByHash: null);
                await _refreshTokenRepo.SaveChangesAsync();
            }
        }

        // Always succeed: logging out with a missing/unknown token is not an error
        return ServiceResult.Ok("Logged out.");
    }

    public async Task<ServiceResult> LogoutAllAsync(Guid userId)
    {
        await _refreshTokenRepo.RevokeAllUserTokensAsync(userId);
        await _refreshTokenRepo.SaveChangesAsync();
        return ServiceResult.Ok("Logged out from all devices.");
    }

    // 4. FORGOT & RESET PASSWORD
    public async Task<ServiceResult> ForgotPasswordAsync(ForgotPasswordDto dto)
    {
        var user = await _userManager.FindByEmailAsync(dto.Email);
        // Never reveal whether the email exists. Locked accounts CAN reset (that is how the owner gets back in);
        // only banned accounts cannot.
        if (user is null || !user.EmailConfirmed || user.IsBanned)
            return ServiceResult.Ok("If an account exists for that email, a password reset link has been sent.");

        var rawCode = await CreateActionTokenAsync(user.Id, ActionTokenPurpose.PasswordReset, TimeSpan.FromMinutes(15));
        await TrySendEmailAsync(() => _emailService.SendPasswordResetEmailAsync(user.Email!, rawCode), "password reset", user.Id);

        return ServiceResult.Ok("If an account exists for that email, a password reset link has been sent.");
    }

    public async Task<ServiceResult> ResetPasswordAsync(ResetPasswordDto dto)
    {
        var tokenHash = HashCode(dto.Code);
        var actionToken = await _actionTokenRepo.GetValidTokenAsync(tokenHash, ActionTokenPurpose.PasswordReset);
        if (actionToken is null)
            return ServiceResult.Fail(400, "Reset link is invalid or has expired.");

        return await ResetPasswordAndUnlockAsync(
            actionToken, dto.NewPassword, "Password reset successfully. Please log in with your new password.");
    }

    // 5. RESTORE LOCKED ACCOUNT (link emailed on the 2nd and later lockouts)
    public async Task<ServiceResult> RestoreAccountAsync(RestoreAccountDto dto)
    {
        var tokenHash = HashCode(dto.Code);
        var actionToken = await _actionTokenRepo.GetValidTokenAsync(tokenHash, ActionTokenPurpose.AccountRestore);
        if (actionToken is null)
            return ServiceResult.Fail(400, "Restore link is invalid or has expired.");

        return await ResetPasswordAndUnlockAsync(
            actionToken, dto.NewPassword, "Account restored and password updated. You can now log in.");
    }

    private async Task<ServiceResult> ResetPasswordAndUnlockAsync(UserActionToken actionToken, string newPassword, string successMessage)
    {
        var user = actionToken.User;
        if (user.IsBanned)
            return ServiceResult.Fail(403, "This account has been suspended. Please contact support.");

        // Reset password (validates strength & rotates SecurityStamp automatically)
        var identityResetToken = await _userManager.GeneratePasswordResetTokenAsync(user);
        var resetResult = await _userManager.ResetPasswordAsync(user, identityResetToken, newPassword);
        if (!resetResult.Succeeded)
            return ServiceResult.Fail(400, "Password does not meet requirements.", resetResult.Errors.Select(e => e.Description));

        // Clear lockout
        user.AccessFailedCount = 0;
        user.LockoutEnd = null;
        await _userManager.UpdateAsync(user);

        // Burn this link and any other outstanding reset/restore links, and end all sessions
        actionToken.IsUsed = true;
        _actionTokenRepo.Update(actionToken);
        await _actionTokenRepo.InvalidateActiveTokensAsync(user.Id, ActionTokenPurpose.PasswordReset, ActionTokenPurpose.AccountRestore);
        await _refreshTokenRepo.RevokeAllUserTokensAsync(user.Id);
        await _actionTokenRepo.SaveAsync();

        return ServiceResult.Ok(successMessage);
    }

    // 6. ADMIN USER CREATION, UNLOCK, BAN (Bypasses verification & public rate limits)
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

    // Clears a temporary lockout. Does NOT lift a ban (use AdminUnbanUserAsync for that).
    public async Task<ServiceResult> AdminUnlockUserAsync(Guid userId)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null)
            return ServiceResult.Fail(404, "User not found.");

        user.AccessFailedCount = 0;
        user.LockoutEnd = null;

        await _userManager.UpdateAsync(user);
        await _actionTokenRepo.InvalidateActiveTokensAsync(user.Id, ActionTokenPurpose.AccountRestore);
        await _actionTokenRepo.SaveAsync();

        return ServiceResult.Ok("User account has been unlocked.");
    }

    public async Task<ServiceResult> AdminBanUserAsync(Guid userId)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null)
            return ServiceResult.Fail(404, "User not found.");

        if (user.IsBanned)
            return ServiceResult.Ok("User is already banned.");

        user.IsBanned = true;
        await _userManager.UpdateAsync(user);
        await _userManager.UpdateSecurityStampAsync(user);

        // End all sessions and cancel every pending email link
        await _refreshTokenRepo.RevokeAllUserTokensAsync(user.Id);
        await _actionTokenRepo.InvalidateActiveTokensAsync(
            user.Id,
            ActionTokenPurpose.EmailVerification,
            ActionTokenPurpose.PasswordReset,
            ActionTokenPurpose.AccountRestore);
        await _actionTokenRepo.SaveAsync();

        return ServiceResult.Ok("User has been banned and logged out everywhere.");
    }

    public async Task<ServiceResult> AdminUnbanUserAsync(Guid userId)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null)
            return ServiceResult.Fail(404, "User not found.");

        user.IsBanned = false;
        user.AccessFailedCount = 0;
        user.LockoutEnd = null;
        await _userManager.UpdateAsync(user);

        return ServiceResult.Ok("User has been unbanned.");
    }

    // HELPERS

    // Sending email must never break or block a request: on failure, log the error and carry on.
    // (Catching it here also stops Visual Studio from pausing on the exception.)
    private async Task<bool> TrySendEmailAsync(Func<Task> send, string emailKind, Guid userId)
    {
        try
        {
            await send();
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not send the {EmailKind} email to user {UserId}. Check EmailSettings.", emailKind, userId);
            return false;
        }
    }
    public async Task<DateTimeOffset?> GetLockoutEndAsync(string email)
    {
        var user = await _userManager.FindByEmailAsync(email);
        return user is not null && IsLockedOut(user, out _) ? user.LockoutEnd : null;
    }

    private static bool IsLockedOut(User user, out int minutesLeft)
    {
        minutesLeft = 0;
        if (!user.LockoutEnd.HasValue || user.LockoutEnd.Value <= DateTimeOffset.UtcNow)
            return false;

        minutesLeft = (int)Math.Ceiling((user.LockoutEnd.Value - DateTimeOffset.UtcNow).TotalMinutes);
        return true;
    }

    // Creates an access token + a new refresh token row (caller must save changes)
    private async Task<AuthTokensDto> IssueTokensAsync(User user)
    {
        var accessToken = await _tokenService.GenerateAccessTokenAsync(user);
        var rawRefreshToken = _tokenService.GenerateRefreshToken();
        var refreshExpiry = DateTime.UtcNow.AddDays(_refreshTokenDays);

        await _refreshTokenRepo.AddAsync(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = _tokenService.HashToken(rawRefreshToken),
            ExpiresAt = refreshExpiry
        });

        return new AuthTokensDto(accessToken, rawRefreshToken, refreshExpiry);
    }

    private static void Revoke(RefreshToken token, string? replacedByHash)
    {
        token.IsRevoked = true;
        token.RevokedAtUtc = DateTime.UtcNow;
        token.ReplacedByTokenHash = replacedByHash;
    }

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
