using e_commerce.Infrastructure;
using e_commerce.Models.DTOs;
using e_commerce.Services.Payments;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace e_commerce.Controllers;

/// <summary>
/// Card payments with Stripe. Cash orders do not use this controller.
/// The customer pays on Stripe's own payment page; only Stripe's signed webhook (or a direct check with Stripe)
/// marks an order as paid, never the browser.
/// </summary>
[ApiController]
public class PaymentsController : ControllerBase
{
    private readonly IPaymentService _payments;
    public PaymentsController(IPaymentService payments) => _payments = payments;

    /// <summary>
    /// POST /api/orders/{id}/pay (login, my order): get the Stripe payment page of a card order.
    /// Returns { orderId, checkoutUrl, expiresAt }: open checkoutUrl in a browser and pay
    /// (test card 4242 4242 4242 4242, any future date, any CVC).
    /// The same page is returned while it is open. 409 if the order is paid in cash, already paid, or cancelled.
    /// 502 if Stripe cannot be reached.
    /// </summary>
    [HttpPost("api/orders/{id:guid}/pay")]
    [Authorize]
    public async Task<ActionResult<CheckoutSessionDto>> Pay(Guid id) =>
        await _payments.StartCheckoutAsync(id, User.GetUserId() ?? throw new UnauthorizedAccessException("User id not found in token."));

    /// <summary>
    /// POST /api/payments/stripe/webhook: called by Stripe, not by the app or a user (no login).
    /// Protected by the Stripe-Signature header, checked with Stripe:WebhookSecret; 400 if it is wrong.
    /// Handles checkout.session.completed / async_payment_succeeded (order Paid + Confirmed),
    /// async_payment_failed and expired (unpaid order cancelled, stock back). Other events are ignored.
    /// Locally, "stripe listen --forward-to https://localhost:7167/api/payments/stripe/webhook" forwards them.
    /// </summary>
    [HttpPost("api/payments/stripe/webhook")]
    [AllowAnonymous]
    public async Task<IActionResult> Webhook()
    {
        // The signature is computed on the exact bytes Stripe sent, so read the raw body
        using var reader = new StreamReader(Request.Body);
        var json = await reader.ReadToEndAsync();
        await _payments.HandleWebhookAsync(json, Request.Headers["Stripe-Signature"]);
        return Ok();
    }

    /// <summary>
    /// GET /api/payments/stripe/return?session_id=cs_...: where Stripe sends the browser after paying (no login).
    /// Asks Stripe directly and confirms the order if the webhook has not done it yet.
    /// Returns { orderId, status, paymentStatus, message }. 404 for an unknown session.
    /// </summary>
    [HttpGet("api/payments/stripe/return")]
    [AllowAnonymous]
    public async Task<ActionResult<PaymentResultDto>> Return([FromQuery(Name = "session_id")] string sessionId) =>
        await _payments.HandleReturnAsync(sessionId);

    /// <summary>
    /// GET /api/payments/stripe/cancelled?orderId=...: where Stripe sends the browser when the customer clicks "back".
    /// Nothing is changed: the order stays reserved until the payment page expires.
    /// Pay later with POST /api/orders/{id}/pay, or cancel with POST /api/orders/{id}/cancel.
    /// </summary>
    [HttpGet("api/payments/stripe/cancelled")]
    [AllowAnonymous]
    public IActionResult Cancelled([FromQuery] Guid orderId) => Ok(new
    {
        orderId,
        message = "The payment was not completed. You can pay later or cancel the order."
    });
}
