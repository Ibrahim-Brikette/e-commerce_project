namespace e_commerce.Services;

// Runs in the background while the app is up. Every 15 seconds it removes the stock holds that have expired
// (a customer left the checkout without ordering) and tells the people watching those products, live,
// that they can buy again.
public class StockHoldSweeper : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<StockHoldSweeper> _logger;

    public StockHoldSweeper(IServiceScopeFactory scopes, ILogger<StockHoldSweeper> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                // A new scope per run: the hold service uses the database context, which is per-request
                using var scope = _scopes.CreateScope();
                var holds = scope.ServiceProvider.GetRequiredService<IStockHoldService>();
                var released = await holds.SweepExpiredAsync(stoppingToken);
                if (released.Count > 0)
                    _logger.LogInformation("Stock holds: {Count} variant(s) released after 5 minutes", released.Count);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Stock hold check failed");
            }
        }
    }
}
