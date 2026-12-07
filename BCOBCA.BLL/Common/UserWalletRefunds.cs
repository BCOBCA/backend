using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;

namespace BCOBCA.BLL.Common;

public static class UserWalletRefunds
{
    public static string Reference(Guid refundId) => "WALLET:" + refundId.ToString("N");
    public static async Task CreditAsync(ICommerceStore store, Order order, Payment payment, Refund refund, CancellationToken ct)
    {
        if (refund.Destination != "USER_WALLET" || payment.Currency != "VND" || refund.PaymentId != payment.Id || payment.OrderId != order.Id)
            throw new BusinessException("Nguồn hoàn tiền không khớp ví người dùng.", 409);
        var amount = RefundMoneyRules.CustomerAmount(refund);
        if (amount > 0)
        {
            var wallet = await UserWalletLedger.GetOrCreateAsync(store, order.UserId, ct);
            UserWalletLedger.Credit(store, wallet, amount, "REFUND_CREDIT", "Refund", refund.Id);
        }
        refund.ProviderRefundCode = Reference(refund.Id);
        refund.ActualCashAmount = null; refund.RoundingDifference = null;
    }
    public static async Task CompleteCancellationAsync(ICommerceStore store, Order order, Payment payment, Refund refund, DateTimeOffset now, CancellationToken ct)
    {
        if (refund.Mode != "CANCELLATION" || payment.Status != "PAID" || payment.PaidAt == null || payment.Amount != order.TotalAmount || refund.Amount != payment.Amount || order.DeliveredAt != null || order.CompletedAt != null)
            throw new BusinessException("Thanh toán chưa đủ điều kiện hoàn về ví khi hủy.", 409);
        await CreditAsync(store, order, payment, refund, ct);
        refund.Status = "COMPLETED"; refund.ReturnStage = "COMPLETED"; refund.CompletedAt = now; refund.ClosedAt = now;
        payment.Status = "REFUNDED"; order.PaymentStatus = "REFUNDED";
        await UserNotifications.AddAsync(store, order.UserId, "REFUND_COMPLETED", "Đã hoàn tiền đơn " + order.OrderCode, "Tiền đã được cộng vào ví người dùng sau khi hủy đơn.", "Order", order.Id, ct);
    }
}
