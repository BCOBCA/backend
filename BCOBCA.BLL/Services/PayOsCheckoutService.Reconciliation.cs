using BCOBCA.DAL.Entities;
using BCOBCA.BLL.Common;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class PayOsCheckoutService
{
    public async Task<bool> ReconcileOneAsync(CancellationToken ct)
    {
        if(!Available)return false;
        var now=DateTimeOffset.UtcNow;
        var recent=now.AddDays(-7);var activeRetry=now.AddSeconds(-30);var settledRetry=now.AddMinutes(-5);var historicalRetry=now.AddDays(-1);
        var schedules=store.Set<AuditLog>().Where(a=>a.EntityType=="Payment"&&a.Action=="PAYOS_RECONCILIATION_ATTEMPT")
            .GroupBy(a=>a.EntityId).Select(g=>new{Id=g.Key,At=(DateTimeOffset?)g.Max(a=>a.CreatedAt)});
        var candidate=await(from payment in store.Set<Payment>().AsNoTracking()
            join order in store.Set<Order>().AsNoTracking() on payment.OrderId equals order.Id
            join schedule in schedules on (Guid?)payment.Id equals schedule.Id into matching
            from schedule in matching.DefaultIfEmpty()
            where payment.PaymentMethod=="PAYOS"&&payment.ProviderReference!=""
            let attempt=schedule.At
            where attempt==null||attempt<=(order.Status=="AWAITING_PAYMENT"?activeRetry:order.CreatedAt>=recent?settledRetry:historicalRetry)
            orderby attempt,order.CreatedAt,order.Id
            select new{order.UserId,order.Id}).FirstOrDefaultAsync(ct);
        if(candidate==null)return false;
        var batch=await OwnedAsync(candidate.UserId,candidate.Id,ct);
        // Persist the backoff before HTTP; outages cannot starve later sessions.
        await using(var tx=await store.BeginTransactionAsync(ct)){
            await store.Set<Payment>().Where(p=>p.Id==batch.Root.Id).ExecuteUpdateAsync(p=>p.SetProperty(x=>x.ProviderReference,x=>x.ProviderReference),ct);
            var cutoff=batch.Orders.Any(o=>o.Status=="AWAITING_PAYMENT")?activeRetry:batch.Orders.Any(o=>o.CreatedAt>=recent)?settledRetry:historicalRetry;
            if(await store.Set<AuditLog>().AnyAsync(a=>a.EntityType=="Payment"&&a.EntityId==batch.Root.Id&&a.Action=="PAYOS_RECONCILIATION_ATTEMPT"&&a.CreatedAt>cutoff,ct))return false;
            foreach(var payment in batch.Payments)
                store.Set<AuditLog>().Add(new(){EntityType="Payment",EntityId=payment.Id,Action="PAYOS_RECONCILIATION_ATTEMPT",CreatedAt=now});
            await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);
        }
        System.Text.Json.JsonElement data;
        try{data=await client.GetAsync(batch.Code,ct);}
        catch(BusinessException){
            if(batch.ExpiresAt<=DateTimeOffset.UtcNow&&!batch.Paid&&batch.Orders.Any(o=>o.Status=="AWAITING_PAYMENT"))
                await EscalateReconciliationAsync(batch,ct);
            throw;
        }
        await ApplyFactsAsync(batch,data,null,ct);
        return true;
    }

    private async Task EscalateReconciliationAsync(CheckoutPayments batch,CancellationToken ct)
    {
        await using var tx=await store.BeginTransactionAsync(ct);
        await store.Set<Payment>().Where(p=>p.Id==batch.Root.Id).ExecuteUpdateAsync(p=>p.SetProperty(x=>x.ProviderReference,x=>x.ProviderReference),ct);
        if(!await store.Set<AuditLog>().AnyAsync(a=>a.EntityId==batch.Root.Id&&a.Action=="PAYOS_RECONCILIATION_REVIEW",ct)){
            store.Set<AuditLog>().Add(new(){EntityType="Payment",EntityId=batch.Root.Id,Action="PAYOS_RECONCILIATION_REVIEW",CreatedAt=DateTimeOffset.UtcNow});
            const string message="Phiên QR đã hết hạn nhưng chưa xác minh được kết quả PayOS. Đang giữ đơn để đối soát; vui lòng không chuyển thêm tiền.";
            await UserNotifications.AddAsync(store,batch.UserId,"PAYMENT_REVIEW","Thanh toán đang được đối soát",message,"Order",batch.RootOrderId,ct);
            foreach(var admin in await store.Set<Account>().Where(a=>a.Status==1&&(a.Role=="Admin"||a.Role=="SuperAdmin")).Select(a=>a.Id).ToArrayAsync(ct))
                await UserNotifications.AddAccountAsync(store,admin,"PAYMENT_REVIEW","Cần kiểm tra phiên QR hết hạn",message,"Order",batch.RootOrderId,ct);
            await store.SaveChangesAsync(ct);
        }
        await tx.CommitAsync(ct);
    }

    public async Task<BCOBCA.BLL.DTOs.PayOsCheckoutDto> AbandonVerifiedAsync(Guid userId,Guid orderId,CancellationToken ct)
    {
        var batch=await OwnedAsync(userId,orderId,ct);
        if(batch.Code!=0){
            // Do not release inventory while bank facts are unavailable.
            await RefreshAsync(userId,orderId,ct);
            batch=await OwnedAsync(userId,orderId,ct);
        }
        if(!batch.Paid)await orders.AbandonPayOsCheckoutAsync(userId,orderId,ct);
        return Dto(await OwnedAsync(userId,orderId,ct));
    }

    public async Task RecoverDraftsAsync(Guid userId,CancellationToken ct)
    {
        var pending=await store.Set<Order>().AsNoTracking().Where(o=>o.UserId==userId
            &&(o.Status=="AWAITING_PAYMENT"||o.Status=="PENDING")&&o.PaymentStatus=="UNPAID"
            &&store.Set<Payment>().Any(p=>p.OrderId==o.Id&&p.PaymentMethod=="PAYOS"&&p.PaidAt==null))
            .OrderBy(o=>o.CreatedAt).ThenBy(o=>o.Id).Select(o=>new{o.Id,o.CheckoutGroupId}).ToArrayAsync(ct);
        foreach(var group in pending.GroupBy(o=>o.CheckoutGroupId??o.Id))
            await AbandonVerifiedAsync(userId,group.First().Id,ct);
    }
}
