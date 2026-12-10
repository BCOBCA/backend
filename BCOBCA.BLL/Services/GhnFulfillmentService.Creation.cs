using System.Text.Json.Nodes;
using BCOBCA.BLL.Common;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class GhnFulfillmentService
{
    public async Task<bool> CreateOneAsync(CancellationToken ct)
    {
        Guid id;int attempt,shop;string payload,clientCode;bool reconcile;
        // Commit the attempt/lease before any external side effect. Serializable
        // reads of the order and shipment also coordinate cancellation/other workers.
        await using(var tx=await store.BeginTransactionAsync(ct))
        {
            var now=DateTimeOffset.UtcNow;
            var shipment=await store.Set<Shipment>().Where(s=>s.Carrier=="GHN"&&s.Status=="PENDING"&&s.RequestJson!=null
                &&(s.NextAttemptAt==null||s.NextAttemptAt<=now)
                &&store.Set<Order>().Any(o=>o.Id==s.OrderId&&(o.Status=="CONFIRMED"||o.Status=="READY"||o.Status=="SHIPPING"))
                &&store.Set<Payment>().Any(p=>p.OrderId==s.OrderId&&(p.PaymentMethod=="COD"||p.Status=="PAID")))
                .OrderBy(s=>s.NextAttemptAt).ThenBy(s=>s.Id).FirstOrDefaultAsync(ct);
            if(shipment==null)return false;
            var order=await store.Set<Order>().SingleAsync(o=>o.Id==shipment.OrderId,ct);
            var payment=await store.Set<Payment>().SingleAsync(p=>p.OrderId==order.Id,ct);
            var body=JsonNode.Parse(shipment.RequestJson!)!.AsObject();
            body["client_order_code"]=order.OrderCode;body["cod_amount"]=payment.PaymentMethod=="COD"?payment.Amount:0m;body["payment_type_id"]=1;
            reconcile=shipment.CreationAttempts>0||shipment.TrackingCode!="";
            shipment.RequestJson=body.ToJsonString();shipment.CreationAttempts=checked(shipment.CreationAttempts+1);
            shipment.NextAttemptAt=now.AddMinutes(2);
            id=shipment.Id;attempt=shipment.CreationAttempts;shop=shipment.GhnShopId??0;payload=shipment.RequestJson;clientCode=order.OrderCode;
            await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);
        }

        GhnOrderState? recovered=null;string code;
        try
        {
            if(reconcile)recovered=await client.FindShipmentByClientCodeAsync(shop,clientCode,ct);
            // A stable client code makes creation idempotent at GHN even if an
            // earlier request is still finishing after an authoritative not-found.
            code=recovered?.OrderCode??await client.CreateShipmentAsync(shop,payload,ct);
        }
        catch(BusinessException)
        {
            await using var retry=await store.BeginTransactionAsync(ct);
            var failed=await store.Set<Shipment>().SingleAsync(s=>s.Id==id,ct);await store.ReloadAsync(failed,ct);
            if(failed.Status=="PENDING"&&failed.CreationAttempts==attempt){failed.NextAttemptAt=DateTimeOffset.UtcNow.AddSeconds(Math.Min(300,5*Math.Pow(2,Math.Min(attempt,6))));await store.SaveChangesAsync(ct);}
            await retry.CommitAsync(ct);return true;
        }
        // Cancellation/DB failures intentionally leave the durable lease for recovery.
        await using(var tx=await store.BeginTransactionAsync(ct))
        {
            var shipment=await store.Set<Shipment>().SingleAsync(s=>s.Id==id,ct);await store.ReloadAsync(shipment,ct);
            if(shipment.Status!="PENDING"||shipment.CreationAttempts!=attempt)return true;
            if(shipment.TrackingCode!=""&&shipment.TrackingCode!=code)throw new BusinessException("Mã vận đơn GHN không khớp lần đối chiếu.",409);
            var order=await store.Set<Order>().SingleAsync(o=>o.Id==shipment.OrderId,ct);await store.ReloadAsync(order,ct);
            if(order.Status=="CANCELLED")throw new BusinessException("Đơn đã hủy cần đối chiếu vận đơn GHN.",409);
            var first=shipment.TrackingCode=="";shipment.TrackingCode=code;
            // Keep recovered advanced statuses retryable until the existing
            // authenticated callback workflow has applied them successfully.
            shipment.Status=recovered!=null&&recovered.Status!="ready_to_pick"?"PENDING":"ready_to_pick";
            shipment.NextAttemptAt=shipment.Status=="PENDING"?DateTimeOffset.UtcNow.AddSeconds(30):null;
            if(first){
                var now=DateTimeOffset.UtcNow;
                store.Set<OrderStatusHistory>().Add(new(){OrderId=order.Id,OldStatus=order.Status,NewStatus="GHN:ready_to_pick",Note="Đã ghi nhận vận đơn GHN, chờ cập nhật giao nhận",CreatedAt=now});
                await UserNotifications.AddAsync(store,order.UserId,"ORDER_SHIPMENT","Đơn hàng "+order.OrderCode,"Đã ghi nhận vận đơn GHN.","Order",order.Id,ct);
            }
            await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);
        }
        if(recovered!=null&&recovered.Status!="ready_to_pick")
            await CallbackAsync(new(shop,code,clientCode,"switch_status",recovered.Status,recovered.UpdatedAt??DateTimeOffset.UtcNow),ct);
        return true;
    }
}
