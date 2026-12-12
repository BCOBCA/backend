using BCOBCA.BLL.Common;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class MarketplaceLedgerService
{
    internal async Task RecordReturnWaybillFeeAsync(Guid returnId,GhnServiceFee invoice,CancellationToken ct)
    {
        await using var tx = await store.BeginTransactionAsync(ct);
        var returned = await store.Set<ReturnShipment>().SingleAsync(s => s.Id == returnId,ct);
        if (!ReturnWorkflow.TerminalShipment(returned.Status) || returned.TrackingCode == "") throw new BusinessException("Chưa xác minh kết quả vận đơn hoàn.",409);
        var reference = "return-waybill:" + returnId;
        if (await store.Set<ShippingCharge>().AnyAsync(c => c.Reference == reference,ct)) return;
        var orderId = await (from r in store.Set<Refund>() join p in store.Set<Payment>() on r.PaymentId equals p.Id where r.Id == returned.RefundId select p.OrderId).SingleAsync(ct);
        var original = await store.Set<Shipment>().SingleAsync(s => s.OrderId == orderId && s.Carrier == "GHN",ct);
        var now = DateTimeOffset.UtcNow; await FinancialPeriodRules.RequireOpenAsync(store,now,ct);
        var charge = new ShippingCharge { ShipmentId = original.Id,StoreId = returned.StoreId,Kind = "CUSTOMER_RETURN",Payer = "UNASSIGNED",Reference = reference,Reason = "Phí vận đơn hoàn GHN " + returned.TrackingCode,EstimatedAmount = 0,ActualAmount = invoice.Amount,ActualConfirmedAt = now };
        store.Set<ShippingCharge>().Add(charge);
        store.Set<ShippingChargeEvent>().Add(new() { ShippingChargeId = charge.Id,Kind = "BASELINE",Reference = "shipping-baseline:" + charge.Id,Amount = invoice.Amount,UnassignedLiability = invoice.Amount,OccurredAt = now,Cause = "GHN_RETURN_WAYBILL_VERIFIED",EvidenceReference = "GHN:soc:" + returned.TrackingCode,DetailsJson = invoice.EvidenceJson });
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
}
