using BCOBCA.BLL.Services;

namespace BCOBCA.API.Services;

public sealed class PayOsReconciliationWorker(IServiceScopeFactory scopes,ILogger<PayOsReconciliationWorker> logger):BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(15));
        do{
            for(var count=0;count<100&&!stoppingToken.IsCancellationRequested;count++){
                using var scope=scopes.CreateScope();
                try{if(!await scope.ServiceProvider.GetRequiredService<PayOsCheckoutService>().ReconcileOneAsync(stoppingToken))break;}
                catch(OperationCanceledException)when(stoppingToken.IsCancellationRequested){return;}
                catch(Exception ex){logger.LogWarning("PayOS reconciliation will retry; failure type: {ExceptionType}",ex.GetType().Name);}
            }
        }while(await timer.WaitForNextTickAsync(stoppingToken));
    }
}
