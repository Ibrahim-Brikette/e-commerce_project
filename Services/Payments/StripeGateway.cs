using Microsoft.Extensions.Options;
using Stripe;
using Stripe.Checkout;

namespace e_commerce.Services.Payments;

// Thrown when Stripe cannot be reached or refuses a request. ApiExceptionHandler turns it into 502.
public class PaymentProviderException : Exception
{
    public PaymentProviderException(string message, Exception? inner = null) : base(message, inner) { }
}

// The only class that talks to Stripe's API (create / read / close a Checkout Session).
// Registered once for the whole app (singleton), so its HTTP connection to Stripe is reused.
public interface IStripeGateway
{
    bool IsConfigured { get; }
    Task<Session> CreateSessionAsync(SessionCreateOptions options);
    Task<Session> GetSessionAsync(string sessionId);
    Task<Session> ExpireSessionAsync(string sessionId);
}

public class StripeGateway : IStripeGateway
{
    private readonly StripeSettings _settings;
    private readonly Lazy<SessionService> _sessions;
    private readonly ILogger<StripeGateway> _logger;

    public StripeGateway(IOptions<StripeSettings> settings, ILogger<StripeGateway> logger)
    {
        _settings = settings.Value;
        _logger = logger;
        // Created on first use, so the app still starts without Stripe keys (cash orders keep working)
        _sessions = new Lazy<SessionService>(() =>
        {
            var client = string.IsNullOrWhiteSpace(_settings.ApiBase)
                ? new StripeClient(_settings.SecretKey)
                : new StripeClient(_settings.SecretKey, apiBase: _settings.ApiBase);
            return new SessionService(client);
        });
    }

    public bool IsConfigured => _settings.IsConfigured;

    public Task<Session> CreateSessionAsync(SessionCreateOptions options) =>
        CallAsync("create a payment page", s => s.CreateAsync(options));

    public Task<Session> GetSessionAsync(string sessionId) =>
        CallAsync("read a payment", s => s.GetAsync(sessionId));

    public Task<Session> ExpireSessionAsync(string sessionId) =>
        CallAsync("close a payment page", s => s.ExpireAsync(sessionId));

    private async Task<Session> CallAsync(string action, Func<SessionService, Task<Session>> call)
    {
        if (!IsConfigured)
            throw new PaymentProviderException("Card payment is not configured (Stripe:SecretKey is missing).");
        try
        {
            return await call(_sessions.Value);
        }
        catch (StripeException ex)
        {
            // Stripe's message can mention account details: log it, show a generic text
            _logger.LogError(ex, "Stripe failed to {Action}: {StripeMessage}", action, ex.Message);
            throw new PaymentProviderException($"The payment provider could not {action}. Please try again.", ex);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Stripe could not be reached to {Action}", action);
            throw new PaymentProviderException($"The payment provider could not be reached to {action}. Please try again.", ex);
        }
    }
}
