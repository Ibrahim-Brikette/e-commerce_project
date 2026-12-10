using e_commerce.DTOs.Auth;
using e_commerce.Infrastructure;
using e_commerce.Models.ViewModels.Account;
using e_commerce.Services;
using e_commerce.Services.Auth;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.Text.Json;

namespace e_commerce.Controllers;

/// <summary>
/// Authentication PAGES (Razor views), the hybrid part of the app.
/// These actions call AuthService directly in C# (not the /api/auth endpoints) and keep the user logged in
/// with the same HttpOnly cookies as the API (AuthCookies). URLs: /Account/Login, /Account/Register, ...
/// The links in the emails (SmtpEmailService) point to VerifyEmail, ResetPassword and RestoreAccount.
/// Every form is protected against CSRF (anti-forgery token) and every input is validated twice:
/// in the browser (jQuery Validation) and here (ModelState).
/// </summary>
[AutoValidateAntiforgeryToken]
public class AccountController : Controller
{
    private const string ResultKey = "AccountResult";

    private readonly IAuthService _auth;
    private readonly IShopCartService _cart;
    private readonly ILogger<AccountController> _logger;

    public AccountController(IAuthService auth, IShopCartService cart, ILogger<AccountController> logger)
    {
        _auth = auth;
        _cart = cart;
        _logger = logger;
    }

    // ---------------------------------------------------------------- login / logout

    /// <summary>GET /Account/Login?returnUrl=/somewhere: the login form. Already logged in: go home.</summary>
    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
            return LocalRedirectOrHome(returnUrl);
        return View(new LoginViewModel { ReturnUrl = returnUrl });
    }

    /// <summary>
    /// POST /Account/Login: checks the email and password with AuthService (same rules as the API:
    /// banned, locked out, email not verified), sets the login cookies, then goes back to returnUrl.
    /// </summary>
    [HttpPost]
    [EnableRateLimiting("AuthStrict")]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        model.Email = model.Email?.Trim() ?? string.Empty;
        if (!ModelState.IsValid)
            return View(model);

        var result = await _auth.LoginAsync(new LoginDto(model.Email, model.Password));
        if (!result.Succeeded || result.Data is null)
        {
            // 403 "verify your email" (only said to someone who knows the password): offer a new link
            model.ShowResendLink = result.StatusCode == StatusCodes.Status403Forbidden
                                   && result.Message.Contains("verify", StringComparison.OrdinalIgnoreCase);
            // 423 locked: the page shows its own box with a countdown to the unlock time
            if (result.StatusCode == StatusCodes.Status423Locked
                && await _auth.GetLockoutEndAsync(model.Email) is { } lockedUntil)
            {
                model.LockMessage = result.Message;
                model.LockedUntil = lockedUntil;
            }
            else
            {
                ModelState.AddModelError(string.Empty, result.Message);
            }
            model.Password = string.Empty;
            return View(model);
        }

        AuthCookies.Set(Response, result.Data);

        // A cart filled before logging in (cookie) moves into the account's cart
        var userId = Guid.Parse(new JsonWebToken(result.Data.AccessToken).Subject);
        var mergeNote = await _cart.MergeGuestCartAsync(userId);
        if (mergeNote is not null) SiteFlash.Success(TempData, mergeNote, "/cart", "View cart");

        return LocalRedirectOrHome(model.ReturnUrl);
    }

    /// <summary>POST /Account/Logout: ends this session (refresh token revoked) and clears the cookies.</summary>
    [HttpPost]
    public async Task<IActionResult> Logout()
    {
        await _auth.LogoutAsync(Request.Cookies[AuthCookies.RefreshToken]);
        AuthCookies.Clear(Response);
        return RedirectToAction("Index", "Home");
    }

    // ---------------------------------------------------------------- register / verify

    /// <summary>GET /Account/Register: the sign-up form.</summary>
    [HttpGet]
    public IActionResult Register()
    {
        if (User.Identity?.IsAuthenticated == true)
            return RedirectToAction("Index", "Home");
        return View(new RegisterViewModel());
    }

    /// <summary>
    /// POST /Account/Register: creates a Customer account and emails a verification link.
    /// Errors from Identity (username taken, password rules) are shown under the right field.
    /// </summary>
    [HttpPost]
    [EnableRateLimiting("AuthStrict")]
    public async Task<IActionResult> Register(RegisterViewModel model)
    {
        model.FirstName = model.FirstName?.Trim() ?? string.Empty;
        model.LastName = model.LastName?.Trim() ?? string.Empty;
        model.UserName = model.UserName?.Trim() ?? string.Empty;
        model.Email = model.Email?.Trim() ?? string.Empty;
        model.PhoneNumber = model.PhoneNumber?.Trim() ?? string.Empty;
        if (!ModelState.IsValid)
            return View(model);

        var result = await _auth.RegisterAsync(new RegisterDto(
            model.FirstName, model.LastName, model.FullPhoneNumber, model.Email, model.Password, model.UserName));

        if (!result.Succeeded)
        {
            if (result.StatusCode == StatusCodes.Status409Conflict)
                ModelState.AddModelError(nameof(model.Email), result.Message);
            else if (result.Errors is null || !result.Errors.Any())
                ModelState.AddModelError(string.Empty, result.Message);

            foreach (var error in result.Errors ?? [])
                ModelState.AddModelError(FieldForIdentityError(error), error);

            model.Password = model.ConfirmPassword = string.Empty;
            return View(model);
        }

        // The account exists either way; only say "we sent it" when the email really left
        var emailFailed = result.Message.Contains("could not be sent", StringComparison.OrdinalIgnoreCase);
        return ShowResult(new ResultViewModel
        {
            Kind = emailFailed ? ResultKind.Info : ResultKind.Email,
            Title = emailFailed ? "Account created" : "Check your email",
            Message = emailFailed
                ? result.Message
                : $"We sent a verification link to {model.Email}. Open it to activate your account, then log in.",
            PrimaryText = "Go to login",
            PrimaryUrl = Url.Action(nameof(Login)),
            SecondaryText = "Didn't get the email? Send it again",
            SecondaryUrl = Url.Action(nameof(ResendVerification), new { email = model.Email })
        });
    }

    /// <summary>
    /// GET /Account/VerifyEmail?code=...: the link from the verification email. Shows a confirm button
    /// (email scanners open links automatically; a button stops them from using the code first).
    /// </summary>
    [HttpGet]
    public IActionResult VerifyEmail(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
            return InvalidLink("verification", nameof(ResendVerification), "Send a new verification link");
        return View(new VerifyEmailViewModel { Code = code });
    }

    /// <summary>POST /Account/VerifyEmail: confirms the email address, then the user can log in.</summary>
    [HttpPost]
    [EnableRateLimiting("AuthStrict")]
    public async Task<IActionResult> VerifyEmail(VerifyEmailViewModel model)
    {
        if (!ModelState.IsValid)
            return InvalidLink("verification", nameof(ResendVerification), "Send a new verification link");

        var result = await _auth.VerifyEmailAsync(new VerifyEmailDto(model.Code));
        return ShowResult(result.Succeeded
            ? new ResultViewModel
            {
                Kind = ResultKind.Success,
                Title = "Email verified",
                Message = result.Message,
                PrimaryText = "Log in",
                PrimaryUrl = Url.Action(nameof(Login))
            }
            : new ResultViewModel
            {
                Kind = ResultKind.Error,
                Title = "Link not valid",
                Message = result.Message,
                PrimaryText = "Send a new verification link",
                PrimaryUrl = Url.Action(nameof(ResendVerification))
            });
    }

    /// <summary>GET /Account/ResendVerification?email=...: asks for the email to send a new link to.</summary>
    [HttpGet]
    public IActionResult ResendVerification(string? email = null) =>
        View(new EmailOnlyViewModel { Email = email ?? string.Empty });

    /// <summary>POST /Account/ResendVerification: always the same answer (does not reveal which emails exist).</summary>
    [HttpPost]
    [EnableRateLimiting("AuthStrict")]
    public async Task<IActionResult> ResendVerification(EmailOnlyViewModel model)
    {
        model.Email = model.Email?.Trim() ?? string.Empty;
        if (!ModelState.IsValid)
            return View(model);

        var result = await _auth.ResendVerificationAsync(new ResendVerificationDto(model.Email));
        return ShowResult(new ResultViewModel
        {
            Kind = ResultKind.Email,
            Title = "Check your email",
            Message = result.Message,
            PrimaryText = "Go to login",
            PrimaryUrl = Url.Action(nameof(Login))
        });
    }

    // ---------------------------------------------------------------- forgot / reset / restore

    /// <summary>GET /Account/ForgotPassword: asks for the email to send a reset link to.</summary>
    [HttpGet]
    public IActionResult ForgotPassword(string? email = null) =>
        View(new EmailOnlyViewModel { Email = email ?? string.Empty });

    /// <summary>POST /Account/ForgotPassword: always the same answer (does not reveal which emails exist).</summary>
    [HttpPost]
    [EnableRateLimiting("AuthStrict")]
    public async Task<IActionResult> ForgotPassword(EmailOnlyViewModel model)
    {
        model.Email = model.Email?.Trim() ?? string.Empty;
        if (!ModelState.IsValid)
            return View(model);

        var result = await _auth.ForgotPasswordAsync(new ForgotPasswordDto(model.Email));
        return ShowResult(new ResultViewModel
        {
            Kind = ResultKind.Email,
            Title = "Check your email",
            Message = result.Message,
            PrimaryText = "Back to login",
            PrimaryUrl = Url.Action(nameof(Login))
        });
    }

    /// <summary>GET /Account/ResetPassword?code=...: the link from the reset email; asks for a new password.</summary>
    [HttpGet]
    public IActionResult ResetPassword(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
            return InvalidLink("password reset", nameof(ForgotPassword), "Ask for a new reset link");
        return View(new NewPasswordViewModel { Code = code });
    }

    /// <summary>POST /Account/ResetPassword: sets the new password (also unlocks the account).</summary>
    [HttpPost]
    [EnableRateLimiting("AuthStrict")]
    public async Task<IActionResult> ResetPassword(NewPasswordViewModel model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var result = await _auth.ResetPasswordAsync(new ResetPasswordDto(model.Code, model.NewPassword));
        return NewPasswordResult(model, result, "Password changed", nameof(ForgotPassword), "Ask for a new reset link");
    }

    /// <summary>GET /Account/RestoreAccount?code=...: the link emailed after repeated lockouts; asks for a new password.</summary>
    [HttpGet]
    public IActionResult RestoreAccount(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
            return InvalidLink("account restore", nameof(ForgotPassword), "Reset your password instead");
        return View(new NewPasswordViewModel { Code = code });
    }

    /// <summary>POST /Account/RestoreAccount: unlocks the account with a new password.</summary>
    [HttpPost]
    [EnableRateLimiting("AuthStrict")]
    public async Task<IActionResult> RestoreAccount(NewPasswordViewModel model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var result = await _auth.RestoreAccountAsync(new RestoreAccountDto(model.Code, model.NewPassword));
        return NewPasswordResult(model, result, "Account restored", nameof(ForgotPassword), "Reset your password instead");
    }

    // ---------------------------------------------------------------- other pages

    /// <summary>GET /Account/AccessDenied: logged in, but missing the permission for a page.</summary>
    [HttpGet]
    public IActionResult AccessDenied() => View("Result", new ResultViewModel
    {
        Kind = ResultKind.Error,
        Title = "Access denied",
        Message = "Your account does not have permission to open this page.",
        PrimaryText = "Back to the shop",
        PrimaryUrl = Url.Action("Index", "Home")
    });

    /// <summary>GET /Account/TooManyRequests: shown when the rate limit (10 tries a minute) is hit.</summary>
    [HttpGet]
    public IActionResult TooManyRequests() => View("Result", new ResultViewModel
    {
        Kind = ResultKind.Error,
        Title = "Too many attempts",
        Message = "You tried too many times in a short time. Please wait a minute and try again.",
        PrimaryText = "Back to login",
        PrimaryUrl = Url.Action(nameof(Login))
    });

    /// <summary>GET /Account/Result: the message page shown after a form (post/redirect/get, so refresh does not resend).</summary>
    [HttpGet]
    public IActionResult Result()
    {
        if (TempData[ResultKey] is not string json)
            return RedirectToAction(nameof(Login));
        return View(JsonSerializer.Deserialize<ResultViewModel>(json));
    }

    // ---------------------------------------------------------------- helpers

    // Shows a message page after a POST: redirect, so pressing F5 does not send the form again
    private IActionResult ShowResult(ResultViewModel model)
    {
        TempData[ResultKey] = JsonSerializer.Serialize(model);
        return RedirectToAction(nameof(Result));
    }

    private IActionResult NewPasswordResult(NewPasswordViewModel model, ServiceResult result, string successTitle,
        string retryAction, string retryText)
    {
        if (result.Succeeded)
            return ShowResult(new ResultViewModel
            {
                Kind = ResultKind.Success,
                Title = successTitle,
                Message = result.Message,
                PrimaryText = "Log in",
                PrimaryUrl = Url.Action(nameof(Login))
            });

        // Password refused by Identity: stay on the form and show why
        if (result.Errors is not null && result.Errors.Any())
        {
            foreach (var error in result.Errors)
                ModelState.AddModelError(nameof(model.NewPassword), error);
            model.NewPassword = model.ConfirmPassword = string.Empty;
            return View(model);
        }

        // Link expired / already used / account suspended
        return ShowResult(new ResultViewModel
        {
            Kind = ResultKind.Error,
            Title = "Link not valid",
            Message = result.Message,
            PrimaryText = retryText,
            PrimaryUrl = Url.Action(retryAction)
        });
    }

    private IActionResult InvalidLink(string what, string retryAction, string retryText) => View("Result", new ResultViewModel
    {
        Kind = ResultKind.Error,
        Title = "Link not valid",
        Message = $"This {what} link is incomplete. Open the link from your email again, or ask for a new one.",
        PrimaryText = retryText,
        PrimaryUrl = Url.Action(retryAction)
    });

    // Only redirect inside this site (an attacker could send a login link with returnUrl=https://evil.example)
    private IActionResult LocalRedirectOrHome(string? returnUrl) =>
        !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? LocalRedirect(returnUrl)
            : RedirectToAction("Index", "Home");

    // Puts an Identity error message under the field it is about
    private static string FieldForIdentityError(string error)
    {
        if (error.StartsWith("Username", StringComparison.OrdinalIgnoreCase) || error.Contains("User name", StringComparison.OrdinalIgnoreCase))
            return nameof(RegisterViewModel.UserName);
        if (error.StartsWith("Passwords", StringComparison.OrdinalIgnoreCase))
            return nameof(RegisterViewModel.Password);
        if (error.StartsWith("Email", StringComparison.OrdinalIgnoreCase))
            return nameof(RegisterViewModel.Email);
        return string.Empty;
    }
}
