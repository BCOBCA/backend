using BCOBCA.BLL.Common;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed class ReturnShipmentService(ICommerceStore store,GhnQuoteClient client,MarketplaceLedgerService ledger)
{
    public async Task<bool> ProcessOneAsync(CancellationToken ct)
    {
        Guid id; int attempt,shop; string payload,reference,tracking;
        await using (var tx = await store.BeginTransactionAsync(ct))
        {
            var now = DateTimeOffset.UtcNow;
            var s = await store.Set<ReturnShipment>().Where(s => s.Status != "DELIVERED" && s.Status != "FAILED" && (s.NextAttemptAt == null || s.NextAttemptAt <= now))
                .OrderBy(s => s.NextAttemptAt).ThenBy(s => s.Id).FirstOrDefaultAsync(ct);
            if (s == null) return false;
            id = s.Id; shop = s.GhnShopId; payload = s.RequestJson; reference = s.ClientReference; tracking = s.TrackingCode;
            s.CreationAttempts++; attempt = s.CreationAttempts; s.NextAttemptAt = now.AddMinutes(2);
            await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        }
        GhnOrderState? state; string code;
        try
        {
            state = tracking != "" ? await client.ShipmentStateAsync(shop,tracking,ct) : attempt > 1 ? await client.FindShipmentByClientCodeAsync(shop,reference,ct) : null;
            code = state?.OrderCode ?? await client.CreateShipmentAsync(shop,payload,ct);
            if (state != null && state.CodAmount != 0) throw new BusinessException("Vận đơn hoàn không được thu COD.",409);
            if (state?.UpdatedAt > DateTimeOffset.UtcNow.AddMinutes(5)) throw new BusinessException("Mốc trạng thái GHN không hợp lệ.",409);
        }
        catch (BusinessException)
        {
            await using var tx = await store.BeginTransactionAsync(ct);
            var s = await store.Set<ReturnShipment>().SingleAsync(s => s.Id == id,ct); await store.ReloadAsync(s,ct);
            if (s.CreationAttempts == attempt) { s.FailureReason = "Chưa xác minh được kết quả GHN; hệ thống sẽ đối chiếu trước khi thử lại."; s.NextAttemptAt = DateTimeOffset.UtcNow.AddMinutes(5); await store.SaveChangesAsync(ct); }
            await tx.CommitAsync(ct); return true;
        }
        await using (var tx = await store.BeginTransactionAsync(ct))
        {
            var s = await store.Set<ReturnShipment>().SingleAsync(s => s.Id == id,ct); await store.ReloadAsync(s,ct);
            if (s.CreationAttempts != attempt) return true;
            if (s.TrackingCode != "" && s.TrackingCode != code) throw new BusinessException("Mã vận đơn hoàn không khớp.",409);
            var refund = await store.Set<Refund>().SingleAsync(r => r.Id == s.RefundId,ct);
            var order = await (from p in store.Set<Payment>() join o in store.Set<Order>() on p.OrderId equals o.Id where p.Id == refund.PaymentId select o).SingleAsync(ct);
            var first = s.TrackingCode == ""; s.TrackingCode = code; s.FailureReason = "";
            s.ProviderUpdatedAt = state?.UpdatedAt; s.NextAttemptAt = DateTimeOffset.UtcNow.AddMinutes(2);
            refund.ReturnCarrier = "GHN"; refund.ReturnTrackingCode = code;
            if (state?.Status == "delivered") { s.Status = "DELIVERED"; s.DeliveredAt = state.UpdatedAt ?? DateTimeOffset.UtcNow; s.NextAttemptAt = null; refund.ReturnReceivedAt = s.DeliveredAt; if (refund.Status == "PENDING") refund.ReturnStage = "RECEIVED"; }
            else if (state?.Status is "cancel" or "returned" or "return" or "delivery_fail") { s.Status = "FAILED"; s.NextAttemptAt = null; if (refund.Status == "PENDING") refund.ReturnStage = "ESCALATED"; }
            else { s.Status = state?.Status ?? "ready_to_pick"; if (refund.Status == "PENDING") refund.ReturnStage = s.Status is "ready_to_pick" or "picking" ? "WAITING_PICKUP" : "IN_TRANSIT"; }
            if (first || s.Status is "DELIVERED" or "FAILED")
            {
                store.Set<AfterSalesEvent>().Add(new() { OrderId = order.Id,RefundId = refund.Id,Action = "RETURN_SHIPMENT_" + s.Status,Reason = "GHN · " + code });
                await UserNotifications.AddAsync(store,order.UserId,"AFTER_SALES","Cập nhật vận đơn hoàn hàng",s.Status + " · " + code,"Order",order.Id,ct);
            }
            await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        }
        return true;
    }

    public async Task<bool> SyncOneFeeAsync(CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var shipment = await store.Set<ReturnShipment>().Where(s => s.Status == "DELIVERED" && (s.NextAttemptAt == null || s.NextAttemptAt <= now) && !store.Set<ShippingCharge>().Any(c => c.Reference == "return-waybill:" + s.Id)).OrderBy(s => s.NextAttemptAt).FirstOrDefaultAsync(ct);
        if (shipment == null) return false;
        shipment.NextAttemptAt = now.AddMinutes(5); await store.SaveChangesAsync(ct);
        try { await ledger.RecordReturnWaybillFeeAsync(shipment.Id,await client.ServiceFeeAsync(shipment.GhnShopId,shipment.TrackingCode,ct),ct); }
        catch (BusinessException) { /* A delivery remains valid while its invoice is retried. */ }
        return true;
    }
}
