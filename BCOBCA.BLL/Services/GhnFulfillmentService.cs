using BCOBCA.BLL.Common;
using BCOBCA.BLL.Interfaces;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed record GhnCallback(int ShopID, string OrderCode, string ClientOrderCode, string Type, string Status, DateTimeOffset Time,string? ReasonCode=null);
public sealed partial class GhnFulfillmentService(ICommerceStore store, GhnQuoteClient client, IOrderService orders, MarketplaceLedgerService ledger)
{
    public async Task<bool> CreateOneAsync(CancellationToken ct)
    {
        await using var tx = await store.BeginTransactionAsync(ct);
        var now = DateTimeOffset.UtcNow;
        var shipment = await store.Set<Shipment>().Where(s => s.Carrier == "GHN" && s.Status == "PENDING" && s.RequestJson != null
            && (s.NextAttemptAt == null || s.NextAttemptAt <= now)
            && store.Set<Order>().Any(o => o.Id == s.OrderId && (o.Status == "CONFIRMED" || o.Status == "READY")))
            .Where(s => store.Set<Payment>().Any(p => p.OrderId == s.OrderId && (p.PaymentMethod == "COD" || p.Status == "PAID")))
            .OrderBy(s => s.NextAttemptAt).ThenBy(s => s.Id).FirstOrDefaultAsync(ct);
        if (shipment is null) return false;
        try
        {
            var payment = await store.Set<Payment>().SingleAsync(p => p.OrderId == shipment.OrderId,ct);
            var body = System.Text.Json.Nodes.JsonNode.Parse(shipment.RequestJson!)!.AsObject();
            body["cod_amount"] = payment.PaymentMethod == "COD" ? payment.Amount : 0m;
            body["payment_type_id"] = 1;
            shipment.RequestJson = body.ToJsonString();
            shipment.TrackingCode = await client.CreateShipmentAsync(shipment.GhnShopId!.Value, shipment.RequestJson!, ct);
            shipment.Status = "ready_to_pick";
            var order = await store.Set<Order>().SingleAsync(o => o.Id == shipment.OrderId, ct);
            store.Set<OrderStatusHistory>().Add(new OrderStatusHistory { OrderId = order.Id, OldStatus = order.Status,
                NewStatus = "GHN:ready_to_pick", Note = "Đã tạo vận đơn GHN, chờ lấy hàng", CreatedAt = now });
            await UserNotifications.AddAsync(store, order.UserId, "ORDER_SHIPMENT", "Đơn hàng " + order.OrderCode,
                "Đã tạo vận đơn GHN, chờ lấy hàng.", "Order", order.Id, ct);
        }
        catch (BusinessException)
        {
            shipment.CreationAttempts++;
            shipment.NextAttemptAt = now.AddSeconds(Math.Min(300, 5 * Math.Pow(2, Math.Min(shipment.CreationAttempts, 6))));
        }
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return true;
    }

    public async Task CallbackAsync(GhnCallback input, CancellationToken ct)
    {
        await ApplyCallbackAsync(input,ct);
        if((input.Type?.ToLowerInvariant() is "switch_status" or "update_fee")
            &&(input.Status is "delivery_fail" or "return" or "returning" or "returned" or "lost" or "damage" or "scrap" or "cancel"))
            await TrySyncFailedFeesAsync(input,ct);
        if(input.Status=="delivered"&&(input.Type?.ToLowerInvariant() is "create" or "switch_status" or "cod"))
        {
            var id=await store.Set<Shipment>().Where(s=>s.Carrier=="GHN"&&s.TrackingCode==input.OrderCode&&s.GhnShopId==input.ShopID).Select(s=>(Guid?)s.Id).SingleOrDefaultAsync(ct);
            if(id!=null)await TrySyncDeliveredFeeAsync(id.Value,ct);
        }
    }

    private async Task ApplyCallbackAsync(GhnCallback input, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(input.OrderCode) || input.OrderCode.Length > 100 || input.ShopID <= 0
            || string.IsNullOrWhiteSpace(input.Status) || input.Time == default || input.Time > DateTimeOffset.UtcNow.AddMinutes(5)) throw new BusinessException("Callback GHN không hợp lệ", 400);
        input = input with { Time = input.Time.ToUniversalTime() };
        var type = input.Type?.ToLowerInvariant();
        if (type is not ("create" or "switch_status" or "cod")) return;
        var label = GhnLifecycleRules.Label(input.Status);
        await using var tx = await store.BeginTransactionAsync(ct);
        var shipment = await store.Set<Shipment>().SingleOrDefaultAsync(s => s.Carrier == "GHN" && s.TrackingCode == input.OrderCode && s.GhnShopId == input.ShopID, ct);
        if (shipment is null) throw new BusinessException("Vận đơn chưa sẵn sàng nhận trạng thái. Vui lòng gửi lại.", 409);
        var order = await store.Set<Order>().SingleAsync(o => o.Id == shipment.OrderId, ct);
        var oldOrderStatus = order.Status;
        if (!string.IsNullOrEmpty(input.ClientOrderCode) && input.ClientOrderCode != order.OrderCode) throw new BusinessException("Mã đơn GHN không khớp", 400);
        if (input.Status is not ("delivered" or "returned" or "lost" or "damage" or "scrap") && await store.Set<ShipmentEvent>().AnyAsync(e => e.ShipmentId == shipment.Id && e.Type == type && e.OccurredAt == input.Time, ct)) return;
        if (shipment.ProviderUpdatedAt > input.Time || GhnLifecycleRules.IsTerminal(shipment.Status) && shipment.Status != input.Status) return;
        var collected = false;
        var previousCollected = shipment.CollectedCodAmount;
        var verifiedTime = input.Time;
        if (input.Status is "delivered" or "returned" or "lost" or "damage" or "scrap")
        {
            var verified = await client.ShipmentStateAsync(input.ShopID, input.OrderCode, ct);
            if (verified.Status != input.Status) throw new BusinessException("Trạng thái chưa khớp xác nhận thực tế của GHN", 409);
            // Callback Time is caller input. Use GHN's authenticated detail timestamp,
            // or conservatively start protection now if that field is unavailable.
            verifiedTime = verified.UpdatedAt ?? (input.Status=="delivered"?shipment.DeliveredAt:null) ?? DateTimeOffset.UtcNow;
            if(verifiedTime > DateTimeOffset.UtcNow.AddMinutes(5))throw new BusinessException("Mốc thời gian vận đơn GHN chưa hợp lệ.",503);
            // Verified COD delivery means the courier collected the customer's payment.
            // GHN remittance is a separate bank receipt; no extra collection flag is required.
            var codDelivery=input.Status=="delivered"&&await store.Set<Payment>().AnyAsync(p=>p.OrderId==order.Id&&p.PaymentMethod=="COD",ct);
            if (codDelivery && verified.CodAmount>0 && verified.CodAmount <= order.TotalAmount)
            {
                // Keep a dated immutable collection ledger: late/partial collection must not rewrite prior periods.
                var recordedAmount=await store.Set<CarrierCodCollection>().Where(c=>c.ShipmentId==shipment.Id).SumAsync(c=>c.Amount,ct);
                if(recordedAmount==0&&shipment.CollectedCodAmount>0)
                {
                    var original=await CarrierCollectionRules.Rows(store).SingleOrDefaultAsync(c=>c.Id==shipment.Id,ct);
                    if(original!=null){store.Set<CarrierCodCollection>().Add(new(){ShipmentId=shipment.Id,Amount=original.Amount,CollectedAt=original.At});recordedAmount=original.Amount;}
                }
                if(verified.CodAmount>recordedAmount){
                    var collectedAt=verified.UpdatedAt??DateTimeOffset.UtcNow;
                    if(await CarrierMonthlyRules.IsClosedAsync(store,collectedAt,ct))collectedAt=DateTimeOffset.UtcNow;
                    store.Set<CarrierCodCollection>().Add(new(){ShipmentId=shipment.Id,Amount=verified.CodAmount-recordedAmount,CollectedAt=collectedAt});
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
        if(!recorded)store.Set<ShipmentEvent>().Add(new ShipmentEvent { ShipmentId = shipment.Id, Type = type!, Status = input.Status, OccurredAt = verifiedTime });
        shipment.Status = input.Status; shipment.ProviderUpdatedAt = input.Time;
        if (GhnLifecycleRules.HasPickedUp(input.Status)) shipment.ShippedAt ??= input.Time;
        if (input.Status == "delivered") shipment.DeliveredAt ??= verifiedTime;
        var firstDeliveredAt = shipment.DeliveredAt;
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
}
