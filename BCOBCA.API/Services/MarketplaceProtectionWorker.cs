using BCOBCA.BLL.Services;

namespace BCOBCA.API.Services;

public sealed class MarketplaceProtectionWorker(IServiceScopeFactory scopes,ILogger<MarketplaceProtectionWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        do
        {
            try
            {
                for (var count = 0;count < 100 && !stoppingToken.IsCancellationRequested;count++)
                {
                    using var scope = scopes.CreateScope();
                    var ledger = scope.ServiceProvider.GetRequiredService<MarketplaceLedgerService>();
                    var completed = await ledger.CompleteLegacyDeliveryOneAsync(stoppingToken);
                    var settled = await ledger.SettleOneAsync(stoppingToken);
                    var escalated = await scope.ServiceProvider.GetRequiredService<AfterSalesService>().EscalateOneAsync(stoppingToken);
                    if (!completed && !settled && !escalated) break;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex) { logger.LogWarning("Marketplace protection will retry; failure type: {ExceptionType}",ex.GetType().Name); }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
