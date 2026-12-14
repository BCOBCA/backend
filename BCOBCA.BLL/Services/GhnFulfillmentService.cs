using BCOBCA.BLL.Common;
using BCOBCA.BLL.Interfaces;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace BCOBCA.BLL.Services;

public sealed record GhnCallback(int ShopID, string OrderCode, string ClientOrderCode, string Type, string Status, DateTimeOffset Time,string? ReasonCode=null);
public sealed partial class GhnFulfillmentService(ICommerceStore store, GhnQuoteClient client, IOrderService orders, MarketplaceLedgerService ledger, IConfiguration? config = null)
{
    public async Task CallbackAsync(GhnCallback input, CancellationToken ct)
    {
        if(string.IsNullOrWhiteSpace(input.OrderCode)||input.OrderCode.Length>100||input.ShopID<=0)throw new BusinessException("Callback GHN không hợp lệ.",400);
        var verified=NeedsDetail(input.Status)?await client.ShipmentStateAsync(input.ShopID,input.OrderCode,ct):null;
        await ApplyCallbackAsync(input,ct,verified);
        if((input.Type?.ToLowerInvariant() is "switch_status" or "update_fee")
            &&(input.Status is "delivery_fail" or "return" or "returning" or "returned" or "lost" or "damage" or "scrap" or "cancel"))
            await TrySyncFailedFeesAsync(input,ct);
        if(input.Status=="delivered"&&(input.Type?.ToLowerInvariant() is "create" or "switch_status" or "cod" or "update_fee"))
        {
            var id=await store.Set<Shipment>().Where(s=>s.Carrier=="GHN"&&s.TrackingCode==input.OrderCode&&s.GhnShopId==input.ShopID).Select(s=>(Guid?)s.Id).SingleOrDefaultAsync(ct);
            if(id!=null)await TrySyncDeliveredFeeAsync(id.Value,ct);
        }
    }

    private static bool NeedsDetail(string status)=>status is "delivered" or "returned" or "lost" or "damage" or "scrap" or "exception";
    private async Task ApplyCallbackAsync(GhnCallback input, CancellationToken ct,GhnOrderState? verifiedState=null)
    {
        if (string.IsNullOrWhiteSpace(input.OrderCode) || input.OrderCode.Length > 100 || input.ShopID <= 0
            || string.IsNullOrWhiteSpace(input.Status) || input.Time == default || input.Time > DateTimeOffset.UtcNow.AddMinutes(5)) throw new BusinessException("Callback GHN không hợp lệ", 400);
        input = input with { Time = (verifiedState?.UpdatedAt??input.Time).ToUniversalTime() };
        var type = input.Type?.ToLowerInvariant();
        if (type is not ("create" or "switch_status" or "cod")) return;
        var label = GhnLifecycleRules.Label(input.Status);
        await using var tx = await store.BeginTransactionAsync(ct);
        var shipment = await store.Set<Shipment>().SingleOrDefaultAsync(s => s.Carrier == "GHN" && s.TrackingCode == input.OrderCode && s.GhnShopId == input.ShopID, ct);
        if (shipment is null) throw new BusinessException("Vận đơn chưa sẵn sàng nhận trạng thái. Vui lòng gửi lại.", 409);
        await store.ReloadAsync(shipment,ct);
        var order = await store.Set<Order>().SingleAsync(o => o.Id == shipment.OrderId, ct);await store.ReloadAsync(order,ct);
        var oldOrderStatus = order.Status;
        if (!string.IsNullOrEmpty(input.ClientOrderCode) && input.ClientOrderCode != order.OrderCode) throw new BusinessException("Mã đơn GHN không khớp", 400);
        if (input.Status is not ("delivered" or "returned" or "lost" or "damage" or "scrap") && await store.Set<ShipmentEvent>().AnyAsync(e => e.ShipmentId == shipment.Id && e.Type == type && e.OccurredAt == input.Time, ct)) return;
        if (shipment.ProviderUpdatedAt > input.Time || GhnLifecycleRules.IsTerminal(shipment.Status) && shipment.Status != input.Status) return;
        var collected = false;
        var previousCollected = shipment.CollectedCodAmount;
        var verifiedTime = input.Time;
        if (input.Status is "delivered" or "returned" or "lost" or "damage" or "scrap" or "exception")
        {
            var verified = verifiedState??throw new BusinessException("Cần xác minh chi tiết GHN trước khi cập nhật kết quả giao nhận.",503);
            if (verified.Status != input.Status) throw new BusinessException("Trạng thái chưa khớp xác nhận thực tế của GHN", 409);
            // Callback Time is caller input. Use GHN's authenticated detail timestamp,
            // or conservatively start protection now if that field is unavailable.
            verifiedTime = verified.UpdatedAt ?? (input.Status=="delivered"?shipment.DeliveredAt:null) ?? DateTimeOffset.UtcNow;
            if(verifiedTime > DateTimeOffset.UtcNow.AddMinutes(5))throw new BusinessException("Mốc thời gian vận đơn GHN chưa hợp lệ.",503);
            // Verified COD delivery means the courier collected the customer's payment.
            // GHN remittance is a separate bank receipt; no extra collection flag is required.
            var codAmount=input.Status=="delivered"?await store.Set<Payment>().Where(p=>p.OrderId==order.Id&&p.PaymentMethod=="COD").Select(p=>(decimal?)p.Amount).SingleOrDefaultAsync(ct):null;
            var ambiguousWaybills=codAmount!=null&&await store.Set<Shipment>().AnyAsync(s=>s.OrderId==order.Id&&s.Id!=shipment.Id&&s.Status!="CANCELLED"&&s.Status!="cancel",ct);
            if(codAmount!=null&&(ambiguousWaybills||verified.CodAmount!=codAmount.Value||codAmount.Value!=order.TotalAmount||shipment.CollectedCodAmount>codAmount.Value))
            {
                // COD delivery is a full collection, never a customer installment.
                // Conflicting provider facts require review before completing stock/payment.
                await RecordCodMismatchAsync(order,shipment,codAmount.Value,verified.CodAmount,ct,ambiguousWaybills);
                await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);return;
            }
            if (codAmount is > 0)
            {
                // Late evidence or corrections must not rewrite immutable prior periods.
                var recordedAmount=await store.Set<CarrierCodCollection>().Where(c=>c.ShipmentId==shipment.Id).SumAsync(c=>c.Amount,ct);
                if(recordedAmount>codAmount.Value){
                    await RecordCodMismatchAsync(order,shipment,codAmount.Value,recordedAmount,ct);
                    await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);return;
                }
                if(recordedAmount==0&&shipment.CollectedCodAmount>0)
                {
                    var original=await CarrierCollectionRules.Rows(store).SingleOrDefaultAsync(c=>c.Id==shipment.Id,ct);
                    if(original!=null){store.Set<CarrierCodCollection>().Add(new(){ShipmentId=shipment.Id,Amount=original.Amount,CollectedAt=original.At});recordedAmount=original.Amount;}
                }
                if(verified.CodAmount>recordedAmount){
                    var collectedAt=verified.UpdatedAt??DateTimeOffset.UtcNow;
                    var month=CarrierMonthlyRules.CurrentMonth(collectedAt);
                    if(await CarrierMonthlyRules.IsClosedAsync(store,collectedAt,ct)
                        ||await store.Set<ClosedFinancePeriod>().AnyAsync(p=>p.Month==month,ct))collectedAt=DateTimeOffset.UtcNow;
                    var collection=new CarrierCodCollection{ShipmentId=shipment.Id,Amount=verified.CodAmount-recordedAmount,CollectedAt=collectedAt};
                    store.Set<CarrierCodCollection>().Add(collection);
                    if(collectedAt!=verified.UpdatedAt&&verified.UpdatedAt!=null)
                        store.Set<AuditLog>().Add(new(){Action="LATE_COD_POSTED",EntityType="CarrierCodCollection",EntityId=collection.Id,CreatedAt=collectedAt,
                            Details=System.Text.Json.JsonSerializer.Serialize(new{shipment.Id,shipment.TrackingCode,ProviderCollectedAt=verified.UpdatedAt,PostedAt=collectedAt,collection.Amount})});
                }
                if(verified.CodAmount>=recordedAmount)shipment.CollectedCodAmount = verified.CodAmount;
            }
            var siblings = await store.Set<Shipment>().Where(s => s.OrderId == order.Id).ToArrayAsync(ct);
            collected = siblings.Sum(s => s.CollectedCodAmount) == order.TotalAmount;
        }
        var changed = shipment.Status != input.Status;
        if(!changed&&shipment.ProviderUpdatedAt==input.Time&&previousCollected==shipment.CollectedCodAmount)return;
        var recorded=await store.Set<ShipmentEvent>().AnyAsync(e=>e.ShipmentId==shipment.Id&&e.Type==type&&e.Status==input.Status&&e.OccurredAt==verifiedTime,ct);
        if(recorded&&previousCollected==shipment.CollectedCodAmount)return;
        // Keep the carrier's actual delivery time, while posting newly received
        // evidence in the open period. This also covers the first delivery callback.
        var eventTime=verifiedTime;
        var eventMonth=CarrierMonthlyRules.CurrentMonth(eventTime);
        if(input.Status=="delivered"&&await store.Set<ClosedFinancePeriod>().AnyAsync(p=>p.Month==eventMonth,ct))eventTime=DateTimeOffset.UtcNow;
        if(!recorded)
        {
            var shipmentEvent=new ShipmentEvent { ShipmentId = shipment.Id, Type = type!, Status = input.Status, OccurredAt = eventTime };
            store.Set<ShipmentEvent>().Add(shipmentEvent);
            if(eventTime!=verifiedTime)
                store.Set<AuditLog>().Add(new(){Action="LATE_GHN_EVENT_POSTED",EntityType="ShipmentEvent",EntityId=shipmentEvent.Id,CreatedAt=eventTime,
                    Details=System.Text.Json.JsonSerializer.Serialize(new{shipment.Id,shipment.OrderId,shipment.TrackingCode,ProviderOccurredAt=verifiedTime,PostedAt=eventTime})});
        }
        shipment.Status = input.Status; shipment.ProviderUpdatedAt = input.Time;
        if (GhnLifecycleRules.HasPickedUp(input.Status)) shipment.ShippedAt ??= input.Time;
        if (input.Status == "delivered") shipment.DeliveredAt ??= verifiedTime;
        var firstDeliveredAt = shipment.DeliveredAt;
        // Persist linked, verified evidence within this same transaction before
        // completion can save intermediate READY/SHIPPING transitions.
        if(input.Status=="delivered"&&eventTime!=verifiedTime)await store.SaveChangesAsync(ct);
        await orders.ApplyCarrierStatusAsync(order.Id, input.Status, collected, ct);
        // Commerce completion also updates shipments using legacy uppercase statuses.
        // Preserve the provider status/timestamp for subsequent callback ordering.
        shipment.Status = input.Status;
        if (input.Status == "delivered") shipment.DeliveredAt = firstDeliveredAt ?? verifiedTime;
        if (changed)
        {
            store.Set<OrderStatusHistory>().Add(new OrderStatusHistory { OrderId = order.Id, OldStatus = oldOrderStatus,
                NewStatus = "GHN:" + input.Status, Note = label, CreatedAt = input.Time });
            await UserNotifications.AddAsync(store, order.UserId, "ORDER_SHIPMENT", "Đơn hàng " + order.OrderCode, label, "Order", order.Id, ct);
        }
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }

    private async Task RecordCodMismatchAsync(Order order,Shipment shipment,decimal expected,decimal actual,CancellationToken ct,bool multipleWaybills=false)
    {
        if(await store.Set<AfterSalesEvent>().AnyAsync(e=>e.OrderId==order.Id&&e.Action=="COD_DELIVERY_AMOUNT_MISMATCH",ct))return;
        var reason=multipleWaybills?"Đơn COD có nhiều vận đơn cũ. Cần admin đối soát số phải thu toàn đơn; không tự chia khoản thu hoặc suy ra khách trả từng phần."
            :$"GHN báo giao thành công nhưng COD {actual:N0}đ khác số phải thu {expected:N0}đ. COD phải thu đủ một lần; cần đối soát, không ghi nhận thanh toán một phần.";
        var complaint=new OrderComplaint{OrderId=order.Id,UserId=order.UserId,Subject="Sai lệch số tiền COD GHN",Status="OPEN",EvidenceJson="[]"};
        store.Set<OrderComplaint>().Add(complaint);
        store.Set<AfterSalesEvent>().Add(new(){OrderId=order.Id,ComplaintId=complaint.Id,Action="COD_DELIVERY_AMOUNT_MISMATCH",Reason=reason});
        store.Set<AuditLog>().Add(new(){EntityType="Shipment",EntityId=shipment.Id,Action="COD_DELIVERY_AMOUNT_MISMATCH",CreatedAt=DateTimeOffset.UtcNow,
            Details=System.Text.Json.JsonSerializer.Serialize(new{Expected=expected,Reported=actual,shipment.TrackingCode})});
        foreach(var actor in await store.Set<Account>().Where(a=>a.Status==1&&(a.Role=="Admin"||a.Role=="SuperAdmin")).Select(a=>a.Id).ToArrayAsync(ct))
            await UserNotifications.AddAccountAsync(store,actor,"CARRIER_REVIEW","Cần kiểm tra tiền COD "+order.OrderCode,reason,"Order",order.Id,ct);
    }

}
