using BCOBCA.BLL.Services;

namespace BCOBCA.API.Services;

public sealed class ReferralProgramWorker(IServiceScopeFactory scopes, ILogger<ReferralProgramWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        do
        {
            try
            {
                var attemptedClosures = new HashSet<Guid>();
                for (var count = 0; count < 100 && !stoppingToken.IsCancellationRequested; count++)
                {
                    var ensured = await Run(s => s.EnsurePolicyRuntimeAsync(stoppingToken), stoppingToken);
                    var qualified = await Run(s => s.QualifyOneAsync(stoppingToken), stoppingToken);
                    var closed = false;
                    for (var closure = 0; closure < 10 && attemptedClosures.Count < 10; closure++)
                    {
                        var attemptedBefore = attemptedClosures.Count;
                        closed |= await Run(s => s.CloseOneAsync(stoppingToken, attemptedClosures), stoppingToken);
                        if (attemptedBefore == attemptedClosures.Count) break;
                    }
                    var issued = await Run(s => s.IssueOneAsync(stoppingToken), stoppingToken);
                    if (!ensured && !qualified && !closed && !issued) break;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex) { logger.LogWarning("Referral worker will retry; failure type: {Type}", ex.GetType().Name); }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
    private async Task<bool> Run(Func<ReferralService, Task<bool>> action, CancellationToken ct)
    {
        try
        {
            using var scope = scopes.CreateScope();
            return await action(scope.ServiceProvider.GetRequiredService<ReferralService>());
        }
        catch (ReferralIssuanceException ex)
        {
            using var clean = scopes.CreateScope();
            await clean.ServiceProvider.GetRequiredService<ReferralService>().MarkGrantFailedAsync(ex.GrantId, ct);
            logger.LogWarning("Referral reward grant {GrantId} failed; retry available in Admin", ex.GrantId);
            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogWarning("Referral operation will retry in a fresh scope; failure type: {Type}", ex.GetType().Name);
            return false;
        }
    }
}
