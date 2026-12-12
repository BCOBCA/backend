using BCOBCA.BLL.Services;
namespace BCOBCA.API.Services;

public sealed class CommerceDeliveryWorker(IServiceScopeFactory scopes, IConfiguration config, ILogger<CommerceDeliveryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        => await Task.WhenAll(RunAsync(true, stoppingToken), RunAsync(false, stoppingToken), RunFeesAsync(stoppingToken));

    private async Task RunFeesAsync(CancellationToken ct)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(30));
        do
        {
            if(config.GetValue<bool>("Shipping:Ghn:FulfillmentEnabled"))
            {
                try
                {
                    for(var count=0;count<20&&!ct.IsCancellationRequested;count++)
                    {
                        using var scope=scopes.CreateScope();
                        var fulfillment=scope.ServiceProvider.GetRequiredService<GhnFulfillmentService>();
                        var returns=scope.ServiceProvider.GetRequiredService<ReturnShipmentService>();
                        var worked = await fulfillment.SyncOneDeliveredFeeAsync(ct);
                        worked |= await fulfillment.SyncOneStatusAsync(ct);
                        worked |= await fulfillment.SyncOneFailedFeeAsync(ct);
                        worked |= await returns.ProcessOneAsync(ct);
                        worked |= await returns.SyncOneFeeAsync(ct);
                        if(!worked)break;
                    }
                }
                catch(OperationCanceledException) when(ct.IsCancellationRequested){return;}
                catch(Exception ex){logger.LogWarning("GHN service fees will retry; failure type: {ExceptionType}",ex.GetType().Name);}
            }
        }while(await timer.WaitForNextTickAsync(ct));
    }

    private async Task RunAsync(bool shipping, CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        do
        {
            if (config.GetValue<bool>(shipping ? "Shipping:Ghn:FulfillmentEnabled" : "Push:Enabled"))
            {
                try
                {
                    for (var count = 0; count < 20 && !stoppingToken.IsCancellationRequested; count++)
                    {
                        using var scope = scopes.CreateScope();
                        var worked = shipping ? await scope.ServiceProvider.GetRequiredService<GhnFulfillmentService>().CreateOneAsync(stoppingToken)
                            : await scope.ServiceProvider.GetRequiredService<PushDeliveryService>().DeliverOneAsync(stoppingToken);
                        if (!worked) break;
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
                catch (Exception ex) { logger.LogWarning("Commerce delivery will retry; failure type: {ExceptionType}", ex.GetType().Name); }
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
