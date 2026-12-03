using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class FinanceService
{
    private async Task FlagAccrualReviewAsync(Order order,string cause,CancellationToken ct)
    {
        await BCOBCA.BLL.Common.PlatformFeeRules.PreserveKnownFundingBeforeReviewAsync(store,order,ct);
        order.FinanceReviewRequired=true;
        var action="FINANCE_REVIEW_"+cause;
        if(!await store.Set<AuditLog>().AnyAsync(a=>a.EntityType=="Order"&&a.EntityId==order.Id&&a.Action==action,ct))
            store.Set<AuditLog>().Add(new(){EntityType="Order",EntityId=order.Id,Action=action,CreatedAt=DateTimeOffset.UtcNow});
        await store.SaveChangesAsync(ct);
    }
}
