using BCOBCA.BLL.Common;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class GhnFulfillmentService
{
    public async Task<bool> SyncOneStatusAsync(CancellationToken ct)
    {
        Guid id;int shop;string code,clientCode;
        await using(var tx=await store.BeginTransactionAsync(ct))
        {
            var now=DateTimeOffset.UtcNow;
            var s=await store.Set<Shipment>().Where(s=>s.Carrier=="GHN"&&s.GhnShopId>0&&s.TrackingCode!=""&&(s.NextStatusCheckAt==null||s.NextStatusCheckAt<=now)
                &&((s.Status!="delivered"&&s.Status!="DELIVERED"&&s.Status!="returned"&&s.Status!="RETURNED"&&s.Status!="cancel"&&s.Status!="CANCELLED"&&s.Status!="lost"&&s.Status!="damage"&&s.Status!="scrap")
                    ||store.Set<Payment>().Any(p=>p.OrderId==s.OrderId&&p.PaymentMethod=="COD"&&p.Status=="PENDING"&&p.PaidAt==null&&(s.Status=="delivered"||s.Status=="DELIVERED"))
                    ||store.Set<AuditLog>().Any(a=>a.EntityId==s.Id&&a.Action=="REQUEST_GHN_RECHECK"&&(s.LastStatusCheckedAt==null||a.CreatedAt>s.LastStatusCheckedAt))))
                .OrderBy(s=>s.NextStatusCheckAt).ThenBy(s=>s.Id).FirstOrDefaultAsync(ct);
            if(s==null)return false;
            id=s.Id;shop=s.GhnShopId!.Value;code=s.TrackingCode;
            clientCode=await store.Set<Order>().Where(o=>o.Id==s.OrderId).Select(o=>o.OrderCode).SingleAsync(ct);
            s.NextStatusCheckAt=now.AddMinutes(2);await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);
        }
        GhnOrderState state;
        try
        {
            state=await client.ShipmentStateAsync(shop,code,ct);_ = GhnLifecycleRules.Label(state.Status);
            if(state.UpdatedAt>DateTimeOffset.UtcNow.AddMinutes(5)||state.CodAmount<0)throw new BusinessException("Trạng thái GHN chưa hợp lệ.",503);
        }
        catch(BusinessException)
        {
            var s=await store.Set<Shipment>().SingleAsync(s=>s.Id==id,ct);await store.ReloadAsync(s,ct);
            s.NextStatusCheckAt=DateTimeOffset.UtcNow.AddMinutes(5);await store.SaveChangesAsync(ct);return true;
        }
        // DB/application failures leave the durable lease; the worker retries
        // in a fresh scope instead of saving a context carrying rolled-back writes.
        await ApplyCallbackAsync(new(shop,code,clientCode,"switch_status",state.Status,state.UpdatedAt??DateTimeOffset.UtcNow),ct,state);
        {
            await using var tx=await store.BeginTransactionAsync(ct);
            var s=await store.Set<Shipment>().SingleAsync(s=>s.Id==id,ct);await store.ReloadAsync(s,ct);
            s.LastStatusCheckedAt=DateTimeOffset.UtcNow;
            var waitingCod=await store.Set<Payment>().AnyAsync(p=>p.OrderId==s.OrderId&&p.PaymentMethod=="COD"&&p.Status=="PENDING"&&p.PaidAt==null,ct);
            s.NextStatusCheckAt=GhnLifecycleRules.IsTerminal(s.Status)&&!(s.Status=="delivered"&&waitingCod)?null:DateTimeOffset.UtcNow.AddMinutes(2);
            var order=await store.Set<Order>().SingleAsync(o=>o.Id==s.OrderId,ct);
            var mismatch=GhnLifecycleRules.IsTerminal(s.Status)&&s.Status!=state.Status;
            if(mismatch||!GhnLifecycleRules.IsTerminal(s.Status)&&DateTimeOffset.UtcNow-(s.ShippedAt??order.ConfirmedAt??order.CreatedAt)>TimeSpan.FromHours(72))
            {
                var action=mismatch?"CARRIER_TERMINAL_MISMATCH":"CARRIER_TRACKING_OVERDUE";
                if(!await store.Set<AfterSalesEvent>().AnyAsync(e=>e.OrderId==order.Id&&e.Action==action,ct))
                {
                    var reason=mismatch?"Kết quả GHN khác trạng thái cuối đã ghi; cần admin đối soát trước khi điều chỉnh hàng và tiền.":"Vận đơn chưa có kết quả cuối sau 72 giờ; cần kiểm tra trách nhiệm thực tế, không tự phạt hoặc hoàn tiền.";
                    var complaint=await store.Set<OrderComplaint>().FirstOrDefaultAsync(c=>c.OrderId==order.Id&&c.Status!="RESOLVED"&&c.Status!="REJECTED",ct);
                    if(complaint==null){complaint=new(){OrderId=order.Id,UserId=order.UserId,Subject=reason};store.Set<OrderComplaint>().Add(complaint);}
                    store.Set<AfterSalesEvent>().Add(new(){OrderId=order.Id,ComplaintId=complaint.Id,Action=action,Reason=reason});
                    store.Set<AuditLog>().Add(new(){EntityType="Shipment",EntityId=s.Id,Action=action,CreatedAt=DateTimeOffset.UtcNow,Details=System.Text.Json.JsonSerializer.Serialize(new{Previous=s.Status,Verified=state.Status,ProviderAt=state.UpdatedAt,CheckedAt=DateTimeOffset.UtcNow,s.TrackingCode})});
                    foreach(var actor in await store.Set<Account>().Where(a=>a.Status==1&&(a.Role=="Admin"||a.Role=="SuperAdmin")).Select(a=>a.Id).ToArrayAsync(ct))await UserNotifications.AddAccountAsync(store,actor,"CARRIER_REVIEW","Cần kiểm tra vận đơn "+order.OrderCode,reason,"Order",order.Id,ct);
                }
            }
            await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);
        }
        return true;
    }

    public async Task RequestStatusCheckAsync(Guid actor,Guid id,CancellationToken ct)
    {
        await ledger.RequireAdminAsync(actor,ct);await using var tx=await store.BeginTransactionAsync(ct);
        var s=await store.Set<Shipment>().SingleOrDefaultAsync(s=>s.Id==id&&s.Carrier=="GHN"&&s.GhnShopId>0&&s.TrackingCode!="",ct)??throw new BusinessException("Vận đơn chưa có mã GHN để đối chiếu.",404);
        var recent=DateTimeOffset.UtcNow.AddSeconds(-30);
        if(s.LastStatusCheckedAt>recent||await store.Set<AuditLog>().AnyAsync(a=>a.EntityId==id&&a.Action=="REQUEST_GHN_RECHECK"&&a.CreatedAt>recent,ct))throw new BusinessException("Đã có yêu cầu hoặc vừa đối chiếu GHN, vui lòng chờ trước khi yêu cầu lại.",429);
        s.NextStatusCheckAt=DateTimeOffset.UtcNow;
        store.Set<AuditLog>().Add(new(){AccountId=actor,Action="REQUEST_GHN_RECHECK",EntityType="Shipment",EntityId=id,CreatedAt=DateTimeOffset.UtcNow});
        await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);
    }
}
