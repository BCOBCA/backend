using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Services;

namespace BCOBCA.API.Services;

public sealed class ShippingLiabilityWorker(IServiceScopeFactory scopes,ILogger<ShippingLiabilityWorker> logger):BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(30));
        do
        {
            try
            {
                ShippingAutomationWork[] work;
                using(var scope=scopes.CreateScope())work=await scope.ServiceProvider.GetRequiredService<MarketplaceLedgerService>().PendingAutomaticShippingAsync(ct);
                foreach(var item in work)
                {
                    try
                    {
                        using var scope=scopes.CreateScope();
                        await scope.ServiceProvider.GetRequiredService<MarketplaceLedgerService>().ProcessAutomaticShippingAsync(item,ct);
                    }
                    catch(OperationCanceledException) when(ct.IsCancellationRequested){return;}
                    catch(Exception ex)
                    {
                        logger.LogWarning("Automatic shipping allocation will retry; failure type: {ExceptionType}",ex.GetType().Name);
                        using var retry=scopes.CreateScope();
                        await retry.ServiceProvider.GetRequiredService<MarketplaceLedgerService>().MarkAutomaticShippingRetryAsync(item,
                            ex is BusinessException?ex.Message:"Chưa đồng bộ được dữ liệu. Hệ thống sẽ thử lại.",ct);
                    }
                }
            }
            catch(OperationCanceledException) when(ct.IsCancellationRequested){return;}
            catch(Exception ex){logger.LogWarning("Shipping allocation scan will retry; failure type: {ExceptionType}",ex.GetType().Name);}
        }while(await timer.WaitForNextTickAsync(ct));
    }
}
