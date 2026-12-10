using e_commerce.Exceptions;
using e_commerce.Infrastructure;
using e_commerce.Models.DTOs;
using e_commerce.Models.Entities;
using e_commerce.Models.Entities.Enums;
using e_commerce.Models.ViewModels.Orders;
using e_commerce.Services;
using e_commerce.Services.Payments;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace e_commerce.Controllers;

/// <summary>
/// The checkout PAGES (login required). Same services as the API (POST /api/orders, POST /api/orders/{id}/pay):
///   GET  /checkout                     address + payment method + summary
///   POST /checkout                     places the order; card -> Stripe's page, cash -> confirmation
///   GET  /checkout/confirmation/{id}   "Thank you" page of one of my orders
///   GET  /checkout/success?session_id  where Stripe sends the customer after paying (checks with Stripe)
///   GET  /checkout/cancelled?orderId   where Stripe sends the customer who clicked "back"
///   POST /checkout/pay/{id}            open Stripe's page again for an unpaid card order
/// Delivery is free. Prices are TND; card payments are charged in EUR at Stripe:TndToEurRate.
/// </summary>
[Authorize]
[AutoValidateAntiforgeryToken]
public class CheckoutController : Controller
{
    private readonly IShopCartService _cart;
    private readonly IAddressService _addresses;
    private readonly IOrderService _orders;
    private readonly IPaymentService _payments;
    private readonly IProfileService _profile;
    private readonly IOrderViewService _orderViews;
    private readonly IStockHoldService _holds;
    private readonly ILogger<CheckoutController> _logger;

    public CheckoutController(IShopCartService cart, IAddressService addresses, IOrderService orders, IPaymentService payments,
        IProfileService profile, IOrderViewService orderViews, IStockHoldService holds, ILogger<CheckoutController> logger)
    {
        _holds = holds;
        _cart = cart;
        _addresses = addresses;
        _orders = orders;
        _payments = payments;
        _profile = profile;
        _orderViews = orderViews;
        _logger = logger;
    }

    private Guid UserId => User.GetUserId() ?? throw new UnauthorizedAccessException();

    [HttpGet("/checkout")]
    public async Task<IActionResult> Index()
    {
        var model = await BuildAsync(null);
        if (RedirectIfCartNotReady(model) is { } back) return back;
        await HoldAsync(model);
        return View(model);
    }

    [HttpPost("/checkout")]
    public async Task<IActionResult> Place([Bind(Prefix = "Form")] CheckoutForm form)
    {
        // A saved address must be one of mine
        var mine = await _addresses.GetUserAddressesAsync(UserId);
        if (!form.UsesNewAddress && mine.All(a => a.Id != form.AddressId))
            ModelState.AddModelError("Form.AddressId", "Choose one of your addresses.");
        if (form.PaymentMethod == PaymentMethod.Stripe && !_payments.CardPaymentsAvailable)
            ModelState.AddModelError("Form.PaymentMethod", "Card payment is not available right now. Please choose cash on delivery.");

        if (!ModelState.IsValid)
            return await ShowAgainAsync(form);

        Order order;
        try
        {
            var addressId = form.AddressId ?? CheckoutForm.NewAddress;
            if (form.UsesNewAddress)
            {
                // The new address is saved to the account, so next time it is one click
                var saved = await _addresses.AddAsync(UserId, new Adress
                {
                    Street = form.Street!.Trim(),
                    City = form.City!.Trim(),
                    PostalCode = form.PostalCode!.Trim(),
                    Country = form.Country,
                    IsDefault = form.SaveAsDefault
                });
                addressId = saved.Id;
            }

            // Same as POST /api/orders: stock is reserved and the cart emptied in one transaction
            order = await _orders.CreateFromCartAsync(UserId, addressId, form.PaymentMethod);
        }
        catch (Exception ex) when (ex is BusinessRuleException or NotFoundException or ArgumentException)
        {
            // e.g. "Not enough stock for Oud Night (100 ml)": nothing was saved, show the page again
            ModelState.AddModelError(string.Empty, ex.Message);
            return await ShowAgainAsync(form);
        }

        if (order.PaymentMethod == PaymentMethod.Cash)
            return Redirect($"/checkout/confirmation/{order.Id}");

        return await GoToStripeAsync(order.Id);
    }

    [HttpGet("/checkout/confirmation/{id:guid}")]
    public async Task<IActionResult> Confirmation(Guid id)
    {
        var order = await MyOrderAsync(id);
        return order is null ? NotFound() : View(order);
    }

    /// <summary>Back from Stripe after paying. The browser's word is not trusted: Stripe is asked directly.</summary>
    [HttpGet("/checkout/success")]
    public async Task<IActionResult> Success([FromQuery(Name = "session_id")] string? sessionId)
    {
        try
        {
            var result = await _payments.HandleReturnAsync(sessionId ?? string.Empty);
            if (result.PaymentStatus != PaymentStatus.Paid)
                SiteFlash.Success(TempData, result.Message);
            return Redirect($"/checkout/confirmation/{result.OrderId}");
        }
        catch (Exception ex) when (ex is ArgumentException or NotFoundException)
        {
            SiteFlash.Error(TempData, "We could not find this payment. Your orders are listed below.");
        }
        catch (PaymentProviderException ex)
        {
            _logger.LogWarning(ex, "Stripe could not be reached on the return page");
            SiteFlash.Error(TempData, "We could not check your payment with the bank right now. It will appear on your order in a few minutes.");
        }
        return Redirect("/account/orders");
    }

    /// <summary>The customer left Stripe's page without paying. Nothing changes: the order waits until the page expires.</summary>
    [HttpGet("/checkout/cancelled")]
    public async Task<IActionResult> Cancelled(Guid orderId)
    {
        var order = await MyOrderAsync(orderId);
        if (order is null) return NotFound();
        if (!order.CanPayOnline) return Redirect($"/checkout/confirmation/{order.Id}");
        return View(order);
    }

    [HttpPost("/checkout/pay/{id:guid}")]
    public async Task<IActionResult> Pay(Guid id)
    {
        if (await MyOrderAsync(id) is null) return NotFound();
        return await GoToStripeAsync(id);
    }

    // ---------------------------------------------------------------- helpers

    private async Task<IActionResult> GoToStripeAsync(Guid orderId)
    {
        try
        {
            var page = await _payments.StartCheckoutAsync(orderId, UserId);
            return Redirect(page.CheckoutUrl);
        }
        catch (PaymentProviderException ex)
        {
            _logger.LogWarning(ex, "Stripe's payment page could not be opened for order {OrderId}", orderId);
            SiteFlash.Error(TempData, "Your order is saved, but the card payment page could not open. Please try \"Pay now\" again in a moment.");
        }
        catch (BusinessRuleException ex)   // already paid, cancelled, card payment switched off...
        {
            SiteFlash.Error(TempData, ex.Message);
        }
        return Redirect($"/checkout/confirmation/{orderId}");
    }

    private async Task<OrderView?> MyOrderAsync(Guid id) =>
        await _orders.GetOrderAsync(UserId, id) is null ? null : await _orderViews.GetAsync(id);

    private async Task<IActionResult> ShowAgainAsync(CheckoutForm form)
    {
        var model = await BuildAsync(form);
        if (RedirectIfCartNotReady(model) is { } back) return back;
        await HoldAsync(model);
        return View("Index", model);
    }

    // Opening the checkout holds the cart's items for 5 minutes, so nobody else can buy them meanwhile.
    // A line another customer is holding is shown as "please wait" and the order button stays off.
    private async Task HoldAsync(CheckoutViewModel model) =>
        model.Holds = await _holds.HoldCartAsync(UserId,
            model.Cart.Lines.Where(l => l.Available).Select(l => (l.VariantId, l.Quantity)).ToList());

    private IActionResult? RedirectIfCartNotReady(CheckoutViewModel model)
    {
        if (model.Cart.IsEmpty)
        {
            SiteFlash.Error(TempData, "Your cart is empty.");
            return Redirect("/cart");
        }
        if (model.Cart.HasProblems)
        {
            SiteFlash.Error(TempData, "Some products in your cart changed. Please check the marked lines before checking out.");
            return Redirect("/cart");
        }
        return null;
    }

    private async Task<CheckoutViewModel> BuildAsync(CheckoutForm? form)
    {
        var cart = await _cart.GetAsync();
        var addresses = await _addresses.GetUserAddressesAsync(UserId);
        var profile = await _profile.GetAsync(UserId);

        form ??= new CheckoutForm
        {
            // The default address is pre-selected; without any address the "new address" form is open
            AddressId = addresses.FirstOrDefault(a => a.IsDefault)?.Id ?? addresses.FirstOrDefault()?.Id ?? CheckoutForm.NewAddress,
            SaveAsDefault = addresses.Count == 0
        };

        // What a card payment would cost in EUR (card is off when Stripe or the rate is not configured)
        ChargeQuoteDto? quote = null;
        if (_payments.CardPaymentsAvailable)
        {
            try { quote = _payments.QuoteCharge(cart.Lines.Where(l => l.Available).Select(l => (l.UnitPrice, l.Quantity))); }
            catch (BusinessRuleException ex) { _logger.LogWarning("Card payment hidden: {Reason}", ex.Message); }
        }

        return new CheckoutViewModel
        {
            Cart = cart,
            Addresses = addresses,
            Form = form,
            CardAvailable = quote is not null,
            CardQuote = quote,
            Phone = profile.PhoneNumber,
            Email = profile.Email
        };
    }
}
