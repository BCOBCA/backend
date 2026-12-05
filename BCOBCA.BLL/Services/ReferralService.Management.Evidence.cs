using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Common;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class ReferralService
{
    private sealed class ManagementEvidenceRow
    {
        public AffiliateReferral Referral { get; init; } = null!;
        public User User { get; init; } = null!;
        public Order? First { get; init; }
        public DateTimeOffset? DeliveredAt { get; init; }
        public DateTimeOffset? ProtectionEndsAt { get; init; }
        public bool FullyRefunded { get; init; }
        public string EligibilityStatus { get; init; } = "PENDING";
    }

    // Keep this projection composable: status filtering and pagination must execute in PostgreSQL.
    private IQueryable<ManagementEvidenceRow> ManagementEvidence(DateTimeOffset now)
    {
        return from referral in store.Set<AffiliateReferral>().AsNoTracking()
               join user in store.Set<User>() on referral.ReferredUserId equals user.Id
               let first = store.Set<Order>().Where(o => o.UserId == user.Id).OrderBy(o => o.CreatedAt).ThenBy(o => o.Id).FirstOrDefault()
               let delivered = first == null ? null : SellerWalletRules.DeliveryRecords(store).Where(s => s.OrderId == first.Id).Max(s => s.DeliveredAt) ?? first.DeliveredAt
               let deadline = first == null ? null : delivered == null ? first.ProtectionExpiresAt : delivered.Value.AddDays(7)
               let merchandise = first == null ? 0 : store.Set<OrderItem>().Where(i => i.OrderId == first.Id).Sum(i => (decimal?)i.TotalPrice) ?? 0
               let returned = first == null ? 0 : (from line in store.Set<RefundLine>()
                                                   join refund in store.Set<Refund>() on line.RefundId equals refund.Id
                                                   join payment in store.Set<Payment>() on refund.PaymentId equals payment.Id
                                                   where payment.OrderId == first.Id && refund.Status == "COMPLETED"
                                                   select (decimal?)line.Amount).Sum() ?? 0
               let refunded = first != null && (first.PaymentStatus == "REFUNDED" ||
                   merchandise > 0 && returned >= merchandise ||
                   (first.TotalAmount > 0 && (from refund in store.Set<Refund>()
                                              join payment in store.Set<Payment>() on refund.PaymentId equals payment.Id
                                              where payment.OrderId == first.Id && refund.Status == "COMPLETED" && refund.Mode != "SHIPPING_FEE_REFUND" && refund.Mode != "RETURN_FEE_REFUND"
                                              select (decimal?)refund.Amount).Sum() >= first.TotalAmount))
               let blocked = first != null && (store.Set<OrderComplaint>().Any(c => c.OrderId == first.Id && c.Status != "RESOLVED" && c.Status != "REJECTED") ||
                   (from refund in store.Set<Refund>()
                    join payment in store.Set<Payment>() on refund.PaymentId equals payment.Id
                    where payment.OrderId == first.Id && (refund.Status == "PENDING" || refund.Status == "APPROVED") && refund.Mode != "SHIPPING_FEE_REFUND" && refund.Mode != "RETURN_FEE_REFUND"
                    select refund.Id).Any())
               let shipping = first != null && (first.Status == "SHIPPING" || first.Status == "SHIPPED" || store.Set<Shipment>().Any(s => s.OrderId == first.Id && s.ShippedAt != null))
               select new ManagementEvidenceRow
               {
                   Referral = referral,
                   User = user,
                   First = first,
                   DeliveredAt = delivered,
                   ProtectionEndsAt = deadline,
                   FullyRefunded = refunded,
                   EligibilityStatus = referral.Status == "QUALIFIED" || referral.Status == "INVALID" || referral.Status == "HELD" ? referral.Status :
                       first == null ? "NO_ORDER" : first.CancelledAt != null || first.Status == "CANCELLED" || first.Status == "RETURNED" || refunded ? "CANCELLED_OR_RETURNED" :
                       blocked ? "PENDING" : delivered != null ? deadline > now ? "PROTECTION" : "PENDING" :
                       shipping ? "SHIPPING" : first.Status == "PENDING" || first.Status == "CONFIRMED" || first.Status == "PROCESSING" || first.Status == "PREPARING" ? "PROCESSING" : "PENDING"
               };
    }

    private async Task AppendOrderTimeline(List<ReferralTimelineDto> timeline, Guid[] orderIds, CancellationToken ct)
    {
        var histories = await store.Set<OrderStatusHistory>().AsNoTracking().Where(h => orderIds.Contains(h.OrderId)).OrderBy(h => h.CreatedAt).ThenBy(h => h.Id).Take(200).ToArrayAsync(ct);
        timeline.AddRange(histories.Select(h => new ReferralTimelineDto("ORDER_STATUS", "Thay đổi trạng thái đơn hàng", h.CreatedAt, $"{h.OldStatus} → {h.NewStatus}: {h.Note}")));
        var shipments = await store.Set<Shipment>().AsNoTracking().Where(s => orderIds.Contains(s.OrderId)).OrderBy(s => s.Id).Take(100).ToArrayAsync(ct);
        foreach (var shipment in shipments)
        {
            if (shipment.ShippedAt is { } shipped) timeline.Add(new("SHIPPED", "Bàn giao vận chuyển", shipped, shipment.TrackingCode));
            if (shipment.DeliveredAt is { } delivered) timeline.Add(new("SHIPMENT_DELIVERED", "Vận chuyển ghi nhận giao hàng", delivered, shipment.TrackingCode));
        }
        var shipmentIds = shipments.Select(s => s.Id).ToArray();
        var events = await store.Set<ShipmentEvent>().AsNoTracking().Where(e => shipmentIds.Contains(e.ShipmentId)).OrderBy(e => e.OccurredAt).ThenBy(e => e.Id).Take(200).ToArrayAsync(ct);
        timeline.AddRange(events.Select(e => new ReferralTimelineDto("SHIPMENT_EVENT", "Lịch sử vận chuyển", e.OccurredAt, $"{e.Type}: {e.Status}")));
        var refunds = await (from refund in store.Set<Refund>().AsNoTracking() join payment in store.Set<Payment>() on refund.PaymentId equals payment.Id where orderIds.Contains(payment.OrderId) orderby refund.CreatedAt, refund.Id select refund).Take(100).ToArrayAsync(ct);
        foreach (var refund in refunds)
        {
            timeline.Add(new("REFUND_REQUESTED", "Yêu cầu hoàn tiền hoặc trả hàng", refund.CreatedAt, $"{refund.Mode}: {refund.Reason}"));
            if (refund.CompletedAt is { } completed) timeline.Add(new("REFUND_COMPLETED", "Hoàn tiền hoàn tất", completed, refund.Reason));
            if (refund.ReturnReceivedAt is { } returned) timeline.Add(new("RETURN_RECEIVED", "Ghi nhận nhận hàng trả", returned, refund.ReturnTrackingCode));
        }
        var complaints = await store.Set<OrderComplaint>().AsNoTracking().Where(c => orderIds.Contains(c.OrderId)).OrderBy(c => c.CreatedAt).ThenBy(c => c.Id).Take(100).ToArrayAsync(ct);
        foreach (var complaint in complaints)
        {
            timeline.Add(new("COMPLAINT_OPENED", "Mở khiếu nại", complaint.CreatedAt, complaint.Subject));
            if (complaint.ResolvedAt is { } resolved) timeline.Add(new("COMPLAINT_RESOLVED", "Kết thúc xử lý khiếu nại", resolved, complaint.Resolution));
        }
        var afterSales = await store.Set<AfterSalesEvent>().AsNoTracking().Where(e => orderIds.Contains(e.OrderId)).OrderBy(e => e.CreatedAt).ThenBy(e => e.Id).Take(200).ToArrayAsync(ct);
        timeline.AddRange(afterSales.Select(e => new ReferralTimelineDto("AFTER_SALES", "Lịch sử xử lý sau bán hàng", e.CreatedAt, $"{e.Action}: {e.Reason}")));
    }
}
