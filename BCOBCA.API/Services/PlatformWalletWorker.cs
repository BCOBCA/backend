using BCOBCA.BLL.Services;

namespace BCOBCA.API.Services;

public sealed class PlatformWalletWorker(IServiceScopeFactory scopes, ILogger<PlatformWalletWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do {
            try {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<PlatformWalletService>().SynchronizeAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex) { logger.LogWarning("Platform wallet synchronization will retry; failure type: {ExceptionType}", ex.GetType().Name); }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
