using e_commerce.Exceptions;
using e_commerce.Infrastructure;
using e_commerce.Models.DTOs;
using e_commerce.Models.ViewModels.Account;
using e_commerce.Models.ViewModels.Orders;
using e_commerce.Services;
using e_commerce.Services.Auth;
using e_commerce.Services.Payments;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace e_commerce.Controllers;

/// <summary>
/// "My account" PAGES (login required). Same services as the API (/api/orders, /api/profile, /api/addresses):
///   /account                          -> my orders
///   /account/orders, /account/orders/{id}, POST /account/orders/{id}/cancel
///   /account/profile, POST /account/profile, POST /account/password, POST /account/logout-all
///   /account/addresses, /account/addresses/new, /account/addresses/{id}/edit,
///   POST /account/addresses/save, /account/addresses/{id}/delete, /account/addresses/{id}/default
/// The wishlist page is FavoritesController (/account/wishlist).
/// </summary>
[Authorize]
[AutoValidateAntiforgeryToken]
public class MyAccountController : Controller
{
    private readonly IOrderService _orders;
    private readonly IOrderViewService _orderViews;
    private readonly IPaymentService _payments;
    private readonly IProfileService _profile;
    private readonly IAddressService _addresses;
    private readonly IAuthService _auth;
    private readonly UserManager<Models.Entities.User> _users;

    public MyAccountController(IOrderService orders, IOrderViewService orderViews, IPaymentService payments,
        IProfileService profile, IAddressService addresses, IAuthService auth, UserManager<Models.Entities.User> users)
    {
        _orders = orders;
        _orderViews = orderViews;
        _payments = payments;
        _profile = profile;
        _addresses = addresses;
        _auth = auth;
        _users = users;
    }

    private Guid UserId => User.GetUserId() ?? throw new UnauthorizedAccessException();

    [HttpGet("/account")]
    public IActionResult Index() => Redirect("/account/orders");

    // ---------------------------------------------------------------- orders

    [HttpGet("/account/orders")]
    public async Task<IActionResult> Orders() => View(await _orderViews.GetForUserAsync(UserId));

    [HttpGet("/account/orders/{id:guid}")]
    public async Task<IActionResult> Order(Guid id)
    {
        if (await _orders.GetOrderAsync(UserId, id) is null) return NotFound();
        return View(await _orderViews.GetAsync(id));
    }

    /// <summary>Same rules as POST /api/orders/{id}/cancel: before shipping, not when paid by card. Stock goes back.</summary>
    [HttpPost("/account/orders/{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id)
    {
        if (await _orders.GetOrderAsync(UserId, id) is null) return NotFound();
        try
        {
            await _payments.CloseOpenCheckoutAsync(id);   // a card order's open payment page can no longer be paid
            if (await _orders.CancelAsync(UserId, id))
                SiteFlash.Success(TempData, $"Order {OrderNumber.For(id)} is cancelled.");
        }
        catch (BusinessRuleException ex)
        {
            SiteFlash.Error(TempData, ex.Message);
        }
        catch (PaymentProviderException)
        {
            SiteFlash.Error(TempData, "We could not reach the payment service to close the payment page. Please try again in a moment.");
        }
        return Redirect($"/account/orders/{id}");
    }

    // ---------------------------------------------------------------- profile and password

    [HttpGet("/account/profile")]
    public async Task<IActionResult> Profile() => View(await ProfilePageAsync(null, null));

    [HttpPost("/account/profile")]
    public async Task<IActionResult> SaveProfile([Bind(Prefix = "Profile")] ProfileForm form)
    {
        // Only the profile form is checked here (the password form is empty)
        foreach (var key in ModelState.Keys.Where(k => !k.StartsWith("Profile.")).ToList()) ModelState.Remove(key);
        if (!ModelState.IsValid)
            return View("Profile", await ProfilePageAsync(form, null));

        try
        {
            await _profile.UpdateAsync(UserId, new UpdateProfileRequest(form.FirstName.Trim(), form.LastName.Trim(), form.FullPhoneNumber));
        }
        catch (ArgumentException ex)
        {
            ModelState.AddModelError("Profile", ex.Message);
            return View("Profile", await ProfilePageAsync(form, null));
        }
        SiteFlash.Success(TempData, "Your details are saved.");
        return Redirect("/account/profile");
    }

    /// <summary>Changing the password ends every session (all devices, this one too): log in again with the new one.</summary>
    [HttpPost("/account/password")]
    public async Task<IActionResult> ChangePassword([Bind(Prefix = "Password")] PasswordForm form)
    {
        foreach (var key in ModelState.Keys.Where(k => !k.StartsWith("Password.")).ToList()) ModelState.Remove(key);
        if (!ModelState.IsValid)
            return View("Profile", await ProfilePageAsync(null, new PasswordForm()));

        try
        {
            await _profile.ChangePasswordAsync(UserId, new ChangePasswordRequest(form.CurrentPassword, form.NewPassword));
        }
        catch (ArgumentException ex)
        {
            // Identity says "Incorrect password." for a wrong current password
            var message = ex.Message.Contains("Incorrect password", StringComparison.OrdinalIgnoreCase)
                ? "Your current password is not correct." : ex.Message;
            ModelState.AddModelError("Password.CurrentPassword", message);
            return View("Profile", await ProfilePageAsync(null, new PasswordForm()));
        }

        AuthCookies.Clear(Response);
        SiteFlash.Success(TempData, "Your password is changed. Please log in with the new one.");
        return Redirect("/Account/Login");
    }

    [HttpPost("/account/logout-all")]
    public async Task<IActionResult> LogoutAll()
    {
        await _auth.LogoutAllAsync(UserId);
        AuthCookies.Clear(Response);
        SiteFlash.Success(TempData, "You are logged out on every device.");
        return Redirect("/Account/Login");
    }

    private async Task<ProfilePageViewModel> ProfilePageAsync(ProfileForm? profileForm, PasswordForm? passwordForm)
    {
        var profile = await _profile.GetAsync(UserId);
        var user = await _users.FindByIdAsync(UserId.ToString());
        var (country, national) = Countries.SplitPhone(profile.PhoneNumber);
        return new ProfilePageViewModel
        {
            Email = profile.Email,
            EmailConfirmed = profile.EmailConfirmed,
            UserName = user?.UserName,
            Profile = profileForm ?? new ProfileForm
            {
                FirstName = profile.FirstName,
                LastName = profile.LastName,
                PhoneCountry = country,
                PhoneNumber = national
            },
            Password = passwordForm ?? new PasswordForm()
        };
    }

    // ---------------------------------------------------------------- addresses

    [HttpGet("/account/addresses")]
    public async Task<IActionResult> Addresses() => View(await _addresses.GetUserAddressesAsync(UserId));

    [HttpGet("/account/addresses/new")]
    public async Task<IActionResult> NewAddress() =>
        View("AddressForm", new AddressForm { IsDefault = (await _addresses.GetUserAddressesAsync(UserId)).Count == 0 });

    [HttpGet("/account/addresses/{id:int}/edit")]
    public async Task<IActionResult> EditAddress(int id)
    {
        var address = await _addresses.GetAsync(UserId, id);
        return address is null ? NotFound() : View("AddressForm", AddressForm.From(address));
    }

    [HttpPost("/account/addresses/save")]
    public async Task<IActionResult> SaveAddress(AddressForm form)
    {
        if (!Countries.All.Any(c => c.Name == form.Country))
            ModelState.AddModelError(nameof(form.Country), "Choose a country from the list.");
        if (!ModelState.IsValid) return View("AddressForm", form);

        try
        {
            if (form.Id is int id)
            {
                if (!await _addresses.UpdateAsync(UserId, id, form.ToEntity())) return NotFound();
                if (form.IsDefault) await _addresses.SetDefaultAsync(UserId, id);
                SiteFlash.Success(TempData, "Address updated.");
            }
            else
            {
                await _addresses.AddAsync(UserId, form.ToEntity());
                SiteFlash.Success(TempData, "Address added.");
            }
        }
        catch (ArgumentException ex)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
            return View("AddressForm", form);
        }
        return Redirect("/account/addresses");
    }

    /// <summary>Orders keep their own copy of the address, so deleting it never changes an order.</summary>
    [HttpPost("/account/addresses/{id:int}/delete")]
    public async Task<IActionResult> DeleteAddress(int id)
    {
        if (!await _addresses.DeleteAsync(UserId, id)) return NotFound();
        SiteFlash.Success(TempData, "Address deleted.");
        return Redirect("/account/addresses");
    }

    [HttpPost("/account/addresses/{id:int}/default")]
    public async Task<IActionResult> DefaultAddress(int id)
    {
        if (!await _addresses.SetDefaultAsync(UserId, id)) return NotFound();
        SiteFlash.Success(TempData, "Default address changed.");
        return Redirect("/account/addresses");
    }
}
