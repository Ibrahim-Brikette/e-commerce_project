namespace e_commerce.Services.Payments;

// Runs in the background while the app is up. 1 minute after start-up, then every 5 minutes, it asks Stripe about card orders that
// are still unpaid after their payment page should have expired, so that their stock comes back
// even if Stripe's "expired" webhook was missed (for example when "stripe listen" was not running).
public class StripePaymentSweeper : BackgroundService
{
    private static readonly TimeSpan FirstRunDelay = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<StripePaymentSweeper> _logger;

    public StripePaymentSweeper(IServiceScopeFactory scopes, ILogger<StripePaymentSweeper> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // First check 1 minute after start-up (catches up on orders that expired while the app was off)
        try { await Task.Delay(FirstRunDelay, stoppingToken); }
        catch (OperationCanceledException) { return; }

        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                // A new scope per run: the payment service uses the database context, which is per-request
                using var scope = _scopes.CreateScope();
                var payments = scope.ServiceProvider.GetRequiredService<IPaymentService>();
                var changed = await payments.SweepExpiredAsync(stoppingToken);
                if (changed > 0)
                    _logger.LogInformation("Card payment check: {Count} order(s) updated", changed);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Card payment check failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
