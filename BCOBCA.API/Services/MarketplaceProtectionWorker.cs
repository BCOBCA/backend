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
                    var completed = await RunAsync("DELIVERY",services=>services.GetRequiredService<MarketplaceLedgerService>().CompleteLegacyDeliveryOneAsync(stoppingToken),stoppingToken);
                    var settled = await RunAsync("SHOP_SETTLEMENT",services=>services.GetRequiredService<MarketplaceLedgerService>().SettleOneAsync(stoppingToken),stoppingToken);
                    var affiliateReleased=await RunAsync("AFFILIATE_RELEASE",services=>services.GetRequiredService<FinanceService>().ReleaseOneCommissionAsync(stoppingToken),stoppingToken);
                    var escalated = await RunAsync("CASE_ESCALATION",services=>services.GetRequiredService<AfterSalesService>().EscalateOneAsync(stoppingToken),stoppingToken);
                    if (!completed && !settled && !escalated && !affiliateReleased) break;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex) { logger.LogWarning("Marketplace protection will retry; failure type: {ExceptionType}",ex.GetType().Name); }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task<bool> RunAsync(string stage,Func<IServiceProvider,Task<bool>> run,CancellationToken ct)
    {
        using var scope=scopes.CreateScope();
        try{return await run(scope.ServiceProvider);}
        catch(OperationCanceledException)when(ct.IsCancellationRequested){throw;}
        catch(Exception ex){logger.LogWarning("Marketplace stage {Stage} will retry; failure type: {ExceptionType}",stage,ex.GetType().Name);return false;}
    }
}
