using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Common;

public static class ReturnWorkflow
{
    public static bool Closed(Refund refund) => refund.Status is "COMPLETED" or "REJECTED";
    public static bool CarrierCanAdvance(Refund refund) => refund.Status == "PENDING" && refund.ReturnStage is "RETURN_CREATING" or "WAITING_PICKUP" or "IN_TRANSIT";
    public static bool TerminalShipment(string status) => status is "DELIVERED" or "CANCELLED" or "FAILED";
    public static async Task<DateTimeOffset> NextDeadlineAsync(ICommerceStore store,CancellationToken ct)
        => DateTimeOffset.UtcNow.AddHours(await store.Set<MarketplaceFinanceConfiguration>().Select(c => c.ShopResponseHours).SingleAsync(ct));

    // Financial rejection waits for outstanding external creation/cancellation results.
    public static async Task<bool> RejectAsync(ICommerceStore store,Refund refund,Guid actor,string reason,CancellationToken ct)
    {
        if (!store.HasTransaction) throw new InvalidOperationException("Return rejection requires a transaction.");
        var shipments = await store.Set<ReturnShipment>().Where(s => s.RefundId == refund.Id && s.Status != "DELIVERED" && s.Status != "CANCELLED" && s.Status != "FAILED").ToArrayAsync(ct);
        var pending = false;
        foreach (var shipment in shipments)
        {
            if (shipment.TrackingCode == "" && shipment.CreationAttempts == 0 && shipment.Status != "RECONCILE_REQUIRED") { shipment.Status = "CANCELLED";shipment.NextAttemptAt = null; }
            else { shipment.Status = "CANCEL_REQUESTED";shipment.NextAttemptAt = DateTimeOffset.UtcNow;pending = true; }
        }
        var orderId = await store.Set<Payment>().Where(p => p.Id == refund.PaymentId).Select(p => p.OrderId).SingleAsync(ct);
        refund.StageDueAt = null;
        if (pending)
        {
            if (refund.ReturnStage != "CANCEL_PENDING") store.Set<AfterSalesEvent>().Add(new() { ActorAccountId = actor,OrderId = orderId,RefundId = refund.Id,Action = "ADMIN_REJECT_PENDING",Reason = reason });
            refund.Status = "PENDING";refund.ReturnStage = "CANCEL_PENDING";refund.ShopResponse = reason;
            return false;
        }
        refund.Status = "REJECTED";refund.ReturnStage = "REJECTED";refund.ClosedAt = DateTimeOffset.UtcNow;
        await MarketplaceLedger.ReleaseReturnAsync(store,refund.Id,actor,ct);
        foreach (var complaint in await store.Set<OrderComplaint>().Where(c => c.RefundId == refund.Id && c.Status != "RESOLVED" && c.Status != "REJECTED").ToArrayAsync(ct))
        {
            complaint.Status = "RESOLVED";complaint.Resolution = reason;complaint.ResolvedAt = DateTimeOffset.UtcNow;
            store.Set<AfterSalesEvent>().Add(new() { ActorAccountId = actor,OrderId = orderId,RefundId = refund.Id,ComplaintId = complaint.Id,Action = "COMPLAINT_RESOLVED",Reason = "REJECT: " + reason });
        }
        return true;
    }
}
