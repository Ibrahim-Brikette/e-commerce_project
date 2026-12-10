using e_commerce.Exceptions;
using e_commerce.Models.Data;
using e_commerce.Models.DTOs;
using e_commerce.Models.Entities;
using e_commerce.Models.Entities.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Stripe;
using Stripe.Checkout;
using PaymentMethod = e_commerce.Models.Entities.Enums.PaymentMethod;

namespace e_commerce.Services.Payments;

public interface IPaymentService
{
    // False when Stripe:SecretKey is not set: card orders are refused, cash still works
    bool CardPaymentsAvailable { get; }

    // Gives the Stripe payment page of one of my card orders (reuses the open one, or opens a new one)
    Task<CheckoutSessionDto> StartCheckoutAsync(Guid orderId, Guid userId);

    // What these TND lines will cost when paid by card (EUR at Stripe:TndToEurRate), for the checkout page
    ChargeQuoteDto QuoteCharge(IEnumerable<(decimal UnitPrice, int Quantity)> lines);

    // A message sent by Stripe to POST /api/payments/stripe/webhook. Throws ArgumentException if the signature is wrong.
    Task HandleWebhookAsync(string json, string? signatureHeader);

    // The customer's browser came back from Stripe: ask Stripe directly and update the order if needed
    Task<PaymentResultDto> HandleReturnAsync(string sessionId);

    // Before cancelling a card order: close its Stripe page so it can no longer be paid
    Task CloseOpenCheckoutAsync(Guid orderId);

    // Background clean-up: unpaid card orders whose payment page expired are cancelled and restocked
    Task<int> SweepExpiredAsync(CancellationToken cancellationToken);
}

// Stripe card payments, with Stripe Checkout (Stripe's own payment page: card numbers never reach this server).
//
// Flow:
//   1. the customer places an order with paymentMethod = Stripe (stock is reserved, payment Pending)
//   2. StartCheckoutAsync creates a Checkout Session from the order lines and returns its URL
//   3. the customer pays on Stripe's page
//   4. Stripe calls the webhook (signed): the order becomes Paid + Confirmed
//      (the return page and the background sweeper also ask Stripe, in case the webhook was missed)
//   5. if the page expires unpaid, the order is cancelled and its stock goes back
public class PaymentService : IPaymentService
{
    private const string OrderIdKey = "orderId";
    private const string RateKey = "tndToEurRate";       // the rate used for this payment page
    private const string AmountKey = "amountCents";      // what the page charges, in cents

    private readonly AppDbContext _db;
    private readonly IStripeGateway _stripe;
    private readonly StripeSettings _settings;
    private readonly ILogger<PaymentService> _logger;

    private readonly IHttpContextAccessor _http;
    private readonly IStockNotifier _notifier;

    public PaymentService(AppDbContext db, IStripeGateway stripe, IOptions<StripeSettings> settings, ILogger<PaymentService> logger,
        IHttpContextAccessor http, IStockNotifier notifier)
    {
        _notifier = notifier;
        _db = db;
        _stripe = stripe;
        _settings = settings.Value;
        _logger = logger;
        _http = http;
    }

    public ChargeQuoteDto QuoteCharge(IEnumerable<(decimal UnitPrice, int Quantity)> lines)
    {
        var rate = Rate();
        var cents = lines.Sum(l => UnitCents(l.UnitPrice, rate) * l.Quantity);
        return new ChargeQuoteDto(cents / 100m, _settings.Currency.ToUpperInvariant(), rate);
    }

    public bool CardPaymentsAvailable => _stripe.IsConfigured;

    public async Task<CheckoutSessionDto> StartCheckoutAsync(Guid orderId, Guid userId)
    {
        if (!CardPaymentsAvailable)
            throw new BusinessRuleException("Card payment is not available right now.");

        var order = await _db.Orders
            .Include(o => o.OrderItems)
            .Include(o => o.User)
            .FirstOrDefaultAsync(o => o.Id == orderId);
        if (order is null || order.UserId != userId)
            throw new NotFoundException("Order not found.");

        if (order.PaymentMethod != PaymentMethod.Stripe)
            throw new BusinessRuleException("This order is paid in cash, not by card.");
        EnsureCanPay(order);

        // A page is already open for this order: give the same one, so the customer cannot pay twice
        if (order.StripeSessionId is not null)
        {
            var existing = await _stripe.GetSessionAsync(order.StripeSessionId);
            if (existing.Status == "open" && existing.ExpiresAt > DateTime.UtcNow.AddMinutes(2))
                return new CheckoutSessionDto(order.Id, existing.Url, existing.ExpiresAt);

            if (existing.Status == "complete")
            {
                // Paid but we had not heard yet (webhook not arrived): record it now
                await ApplySessionAsync(existing, asyncPaymentFailed: false);
                throw new BusinessRuleException("This order has already been paid.");
            }

            if (existing.Status == "open")
                await _stripe.ExpireSessionAsync(existing.Id); // about to expire: close it and open a fresh one
        }

        var minutes = Math.Clamp(_settings.SessionExpiryMinutes, 31, 24 * 60); // Stripe needs at least 30 minutes
        // Prices are in TND; Stripe charges EUR. Each unit price is converted, then rounded to the cent.
        var rate = Rate();
        var amountCents = ExpectedCents(order, rate);
        var metadata = new Dictionary<string, string>
        {
            [OrderIdKey] = order.Id.ToString(),
            [RateKey] = rate.ToString(System.Globalization.CultureInfo.InvariantCulture),
            [AmountKey] = amountCents.ToString(System.Globalization.CultureInfo.InvariantCulture)
        };
        var options = new SessionCreateOptions
        {
            Mode = "payment",
            ClientReferenceId = order.Id.ToString(),
            CustomerEmail = order.User?.Email,
            ExpiresAt = DateTime.UtcNow.AddMinutes(minutes),
            SuccessUrl = Absolute(_settings.SuccessUrl.Replace("{ORDER_ID}", order.Id.ToString())),
            CancelUrl = Absolute(_settings.CancelUrl.Replace("{ORDER_ID}", order.Id.ToString())),
            Metadata = metadata,
            PaymentIntentData = new SessionPaymentIntentDataOptions
            {
                Description = $"Order {order.Id}",
                Metadata = new Dictionary<string, string> { [OrderIdKey] = order.Id.ToString() }
            },
            // The order lines as they were copied when the order was placed (later price changes do not count)
            LineItems = order.OrderItems.Select(i => new SessionLineItemOptions
            {
                Quantity = i.Quantity,
                PriceData = new SessionLineItemPriceDataOptions
                {
                    Currency = _settings.Currency,
                    UnitAmount = UnitCents(i.UnitPrice, rate),
                    ProductData = new SessionLineItemPriceDataProductDataOptions
                    {
                        Name = $"{i.ProductName} ({i.VariantLabel})",
                        Description = $"{i.UnitPrice.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)} TND"
                    }
                }
            }).ToList()
        };

        var session = await _stripe.CreateSessionAsync(options);
        order.StripeSessionId = session.Id;
        await _db.SaveChangesAsync();

        _logger.LogInformation("Stripe payment page {SessionId} opened for order {OrderId}", session.Id, order.Id);
        return new CheckoutSessionDto(order.Id, session.Url, session.ExpiresAt, amountCents / 100m, _settings.Currency);
    }

    public async Task HandleWebhookAsync(string json, string? signatureHeader)
    {
        if (string.IsNullOrWhiteSpace(_settings.WebhookSecret))
            throw new BusinessRuleException("Stripe:WebhookSecret is not configured.");

        Event stripeEvent;
        try
        {
            // Checks the Stripe-Signature header: proves the message really comes from Stripe and was not changed.
            // API version differences between the Stripe account and this library are accepted.
            stripeEvent = EventUtility.ConstructEvent(json, signatureHeader ?? "", _settings.WebhookSecret,
                throwOnApiVersionMismatch: false);
        }
        catch (StripeException ex)
        {
            _logger.LogWarning("Rejected a Stripe webhook: {Reason}", ex.Message);
            throw new ArgumentException("Invalid Stripe signature.");
        }

        if (stripeEvent.Data.Object is not Session session)
        {
            _logger.LogDebug("Stripe event {Type} ignored", stripeEvent.Type);
            return;
        }

        switch (stripeEvent.Type)
        {
            case "checkout.session.completed":
            case "checkout.session.async_payment_succeeded":
            case "checkout.session.expired":
                await ApplySessionAsync(session, asyncPaymentFailed: false);
                break;
            case "checkout.session.async_payment_failed":
                await ApplySessionAsync(session, asyncPaymentFailed: true);
                break;
            default:
                _logger.LogDebug("Stripe event {Type} ignored", stripeEvent.Type);
                break;
        }
    }

    public async Task<PaymentResultDto> HandleReturnAsync(string sessionId)
    {
        if (string.IsNullOrWhiteSpace(sessionId) || !sessionId.StartsWith("cs_"))
            throw new ArgumentException("Invalid session id.");

        // Only sessions this shop created are known here: anything else is "not found"
        var order = await _db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.StripeSessionId == sessionId)
            ?? throw new NotFoundException("Payment not found.");

        // Ask Stripe directly (the browser's word is not trusted). Same update as the webhook.
        var session = await _stripe.GetSessionAsync(sessionId);
        await ApplySessionAsync(session, asyncPaymentFailed: false);

        var updated = await _db.Orders.AsNoTracking().FirstAsync(o => o.Id == order.Id);
        var message = updated.PaymentStatus switch
        {
            PaymentStatus.Paid => "Payment received. Thank you, your order is confirmed.",
            PaymentStatus.Processing => "Your payment is being processed. The order will be confirmed when it completes.",
            _ => "The payment is not completed yet."
        };
        return new PaymentResultDto(updated.Id, updated.Status, updated.PaymentStatus, message);
    }

    public async Task CloseOpenCheckoutAsync(Guid orderId)
    {
        var order = await _db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == orderId);
        if (order is null || order.PaymentMethod != PaymentMethod.Stripe || order.StripeSessionId is null
            || order.PaymentStatus != PaymentStatus.Pending || !CardPaymentsAvailable)
            return;

        var session = await _stripe.GetSessionAsync(order.StripeSessionId);
        if (session.Status == "open")
        {
            await _stripe.ExpireSessionAsync(session.Id);
        }
        else if (session.Status == "complete")
        {
            // Paid just before the cancel request: record the payment, the cancel rules then decide
            await ApplySessionAsync(session, asyncPaymentFailed: false);
        }
    }

    public async Task<int> SweepExpiredAsync(CancellationToken cancellationToken)
    {
        if (!CardPaymentsAvailable) return 0;

        // Orders older than the page lifetime + 5 minutes that are still waiting for a card payment
        var cutoff = DateTime.UtcNow.AddMinutes(-(Math.Clamp(_settings.SessionExpiryMinutes, 31, 24 * 60) + 5));
        var waiting = await _db.Orders.AsNoTracking()
            .Where(o => o.PaymentMethod == PaymentMethod.Stripe
                        && o.Status == OrderStatus.Pending
                        && o.PaymentStatus == PaymentStatus.Pending
                        && o.OrderDate < cutoff)
            .Select(o => new { o.Id, o.StripeSessionId })
            .Take(50)
            .ToListAsync(cancellationToken);

        var changed = 0;
        foreach (var o in waiting)
        {
            if (cancellationToken.IsCancellationRequested) break;
            try
            {
                if (o.StripeSessionId is null)
                {
                    // Never reached Stripe's page: give the stock back
                    changed += await CancelUnpaidAsync(o.Id, null, PaymentStatus.Cancelled, "no payment started") ? 1 : 0;
                    continue;
                }

                var session = await _stripe.GetSessionAsync(o.StripeSessionId);
                if (session.Status == "open") continue; // still payable (a new page was opened later)
                changed += await ApplySessionAsync(session, asyncPaymentFailed: false) ? 1 : 0;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not check the card payment of order {OrderId}", o.Id);
            }
        }
        return changed;
    }

    // ---------- shared logic: one place decides what a Stripe session means for the order ----------

    // Returns true when the order changed. Safe to call several times with the same session
    // (Stripe can send the same event twice, and the return page / sweeper may also call it).
    private async Task<bool> ApplySessionAsync(Session session, bool asyncPaymentFailed)
    {
        var idText = session.Metadata?.GetValueOrDefault(OrderIdKey) ?? session.ClientReferenceId;
        if (!Guid.TryParse(idText, out var orderId))
        {
            _logger.LogWarning("Stripe session {SessionId} has no order id: ignored", session.Id);
            return false;
        }

        if (asyncPaymentFailed)
            return await CancelUnpaidAsync(orderId, session.Id, PaymentStatus.Failed, "the payment failed");

        if (session.Status == "expired")
            return await CancelUnpaidAsync(orderId, session.Id, PaymentStatus.Cancelled, "the payment page expired");

        if (session.Status != "complete")
            return false; // still open: nothing to do

        var order = await _db.Orders.Include(o => o.OrderItems).FirstOrDefaultAsync(o => o.Id == orderId);
        if (order is null)
        {
            _logger.LogError("Stripe session {SessionId} was paid for unknown order {OrderId}", session.Id, orderId);
            return false;
        }

        // Paid by a method that settles later (not cards): wait for async_payment_succeeded
        if (session.PaymentStatus != "paid")
        {
            if (order.PaymentStatus != PaymentStatus.Pending) return false;
            order.PaymentStatus = PaymentStatus.Processing;
            order.StripeSessionId = session.Id;
            await _db.SaveChangesAsync();
            return true;
        }

        if (order.PaymentStatus == PaymentStatus.Paid)
        {
            if (order.StripeSessionId != session.Id)
                _logger.LogWarning("Order {OrderId} was paid a second time (session {SessionId}). Refund it in the Stripe Dashboard.",
                    order.Id, session.Id);
            return false; // already recorded
        }

        // The amount Stripe charged must be the order total converted with the rate of THAT payment page
        // (saved on the page when it was opened), in the charge currency
        var rate = RateOf(session);
        var expected = ExpectedCents(order, rate);
        if (session.AmountTotal != expected
            || !string.Equals(session.Currency, _settings.Currency, StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogError("Order {OrderId}: Stripe charged {Amount} {Currency} but {Expected} was expected ({Total} TND at {Rate}). Not marked as paid.",
                order.Id, session.AmountTotal, session.Currency, expected, order.TotalAmount, rate);
            return false;
        }

        order.PaymentStatus = PaymentStatus.Paid;
        order.PaidAt = DateTime.UtcNow;
        order.StripeSessionId = session.Id;
        if (order.Status == OrderStatus.Pending)
            order.Status = OrderStatus.Confirmed;
        else if (order.Status == OrderStatus.Cancelled)
            _logger.LogWarning("Order {OrderId} was paid after being cancelled. Refund it in the Stripe Dashboard.", order.Id);

        await _db.SaveChangesAsync();
        _logger.LogInformation("Order {OrderId} paid by card (session {SessionId})", order.Id, session.Id);
        return true;
    }

    // Cancels a card order that was not paid and puts its stock back (one transaction).
    // sessionId: only act if it is still the order's current payment page (an older page expiring changes nothing).
    private async Task<bool> CancelUnpaidAsync(Guid orderId, string? sessionId, PaymentStatus paymentStatus, string reason)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync();
        var order = await _db.Orders.Include(o => o.OrderItems).FirstOrDefaultAsync(o => o.Id == orderId);
        if (order is null
            || order.PaymentMethod != PaymentMethod.Stripe
            || order.Status != OrderStatus.Pending
            || order.PaymentStatus is not (PaymentStatus.Pending or PaymentStatus.Processing)
            || (sessionId is not null && order.StripeSessionId != sessionId))
            return false;

        order.Status = OrderStatus.Cancelled;
        order.PaymentStatus = paymentStatus;
        await OrderStock.RestockAsync(_db, order);
        await _db.SaveChangesAsync();
        await transaction.CommitAsync();
        await _notifier.NotifyAsync(order.OrderItems.Select(i => i.ProductVariantId));   // back in stock, live

        _logger.LogInformation("Order {OrderId} cancelled and restocked: {Reason}", order.Id, reason);
        return true;
    }

    private static void EnsureCanPay(Order order)
    {
        if (order.PaymentStatus == PaymentStatus.Paid)
            throw new BusinessRuleException("This order has already been paid.");
        if (order.PaymentStatus == PaymentStatus.Processing)
            throw new BusinessRuleException("A payment for this order is already being processed.");
        if (order.Status == OrderStatus.Cancelled)
            throw new BusinessRuleException("This order is cancelled.");
        if (order.Status != OrderStatus.Pending)
            throw new BusinessRuleException("This order can no longer be paid online.");
    }

    // Stripe counts money in the smallest unit (cents): 49.90 EUR = 4990
    private static long ToCents(decimal amount) => (long)Math.Round(amount * 100m, MidpointRounding.AwayFromZero);

    // One unit, TND -> EUR cents: 49.900 TND at 0.30 = 14.97 EUR = 1497
    private static long UnitCents(decimal unitPriceTnd, decimal rate) => ToCents(unitPriceTnd * rate);

    // What Stripe must charge for the whole order: the same per-unit rounding as the payment page lines
    private static long ExpectedCents(Order order, decimal rate) =>
        order.OrderItems.Sum(i => UnitCents(i.UnitPrice, rate) * i.Quantity);

    private decimal Rate()
    {
        if (_settings.TndToEurRate <= 0)
            throw new BusinessRuleException("Card payment is not available right now (Stripe:TndToEurRate is not set).");
        return _settings.TndToEurRate;
    }

    // The rate saved on the payment page; pages opened before the rate setting existed were charged 1:1
    private static decimal RateOf(Session session) =>
        session.Metadata?.GetValueOrDefault(RateKey) is { } text
        && decimal.TryParse(text, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var rate)
        && rate > 0 ? rate : 1m;

    // "/checkout/success?..." -> "https://<this site>/checkout/success?..." (full URLs are kept as they are)
    private string Absolute(string url)
    {
        if (!url.StartsWith('/')) return url;
        var request = _http.HttpContext?.Request
            ?? throw new InvalidOperationException("Stripe:SuccessUrl / CancelUrl are paths: they need a web request to complete them.");
        return $"{request.Scheme}://{request.Host}{request.PathBase}{url}";
    }
}
