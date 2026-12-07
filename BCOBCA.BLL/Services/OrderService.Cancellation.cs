using BCOBCA.BLL.Common;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class OrderService
{
    private async Task PrepareCancellationAsync(Order order, Guid? actor, DateTimeOffset now, CancellationToken ct)
    {
        if (order.PaymentStatus is not ("UNPAID" or "PAID") || order.DeliveredAt != null || order.CompletedAt != null
            || await store.Set<InventoryReservation>().AnyAsync(r => r.OrderId == order.Id && r.Status == "CONSUMED", ct)
            || await store.Set<SellerSettlement>().AnyAsync(s => store.Set<SellerOrder>().Any(o => o.Id == s.SellerOrderId && o.OrderId == order.Id), ct))
            throw new BusinessException("Đơn đã có giao nhận hoặc quyết toán; cần xử lý trả hàng/hoàn tiền riêng.", 409);
        Payment? payment = null;
        if (order.PaymentStatus == "PAID")
        {
            payment = await store.Set<Payment>().SingleOrDefaultAsync(p => p.OrderId == order.Id, ct);
            if (payment == null || payment.Status != "PAID" || payment.PaidAt == null || payment.Amount < 0
                || await store.Set<Refund>().AnyAsync(r => r.PaymentId == payment.Id && r.Status != "REJECTED", ct))
                throw new BusinessException("Thanh toán chưa khớp hoặc đã có yêu cầu hoàn tiền. Cần kiểm tra trước khi hủy.", 409);
        }
        foreach (var shipment in await store.Set<Shipment>().Where(s => s.OrderId == order.Id).ToArrayAsync(ct))
        {
            if (shipment.DeliveredAt != null || shipment.ShippedAt != null || shipment.CollectedCodAmount > 0)
                throw new BusinessException("Vận đơn đã giao nhận hoặc thu tiền; chưa thể hủy đơn.", 409);
            if (string.IsNullOrWhiteSpace(shipment.TrackingCode))
            {
                if (shipment.Status != "PENDING" || shipment.CreationAttempts > 0)
                    throw new BusinessException("Chưa rõ kết quả tạo vận đơn; cần đối chiếu GHN trước khi hủy.", 409);
                continue;
            }
            if (shipment.Carrier != "GHN" || shipment.GhnShopId is not > 0 || cancellations == null)
                throw new BusinessException("Chưa có dịch vụ xác nhận hủy vận đơn.", 503);
            await cancellations.CancelAsync(shipment.GhnShopId.Value, shipment.TrackingCode, ct);
            store.Set<AuditLog>().Add(new() { AccountId = actor, EntityType = "Shipment", EntityId = shipment.Id, Action = "CARRIER_CANCELLATION_CONFIRMED", CreatedAt = now });
        }
        if (payment != null && payment.Amount > 0)
        {
            var remaining=await RefundMoneyRules.RemainingOriginalAsync(store,payment,order,ct);
            var refund = new Refund { Destination = "USER_WALLET", PaymentId = payment.Id, Amount = remaining.Amount, ShippingRefundAmount=remaining.Shipping, Reason = "Đơn đã thanh toán được hủy trước khi giao; hoàn tiền về ví người dùng.", Mode = "CANCELLATION", Status = "APPROVED", ReturnStage = "APPROVED_REFUND", IdempotencyKey = "cancel:" + order.Id, RequestHash = "cancel:" + order.Id, CreatedAt = now };
            store.Set<Refund>().Add(refund);
            if (payment.PaymentMethod != "COD") await UserWalletRefunds.CompleteCancellationAsync(store, order, payment, refund, now, ct);
            store.Set<AfterSalesEvent>().Add(new() { ActorAccountId = actor, OrderId = order.Id, RefundId = refund.Id, Action = refund.Status == "COMPLETED" ? "CANCELLATION_REFUND_COMPLETED" : "CANCELLATION_REFUND_APPROVED", Reason = refund.Reason, CreatedAt = now });
        }
    }
}
