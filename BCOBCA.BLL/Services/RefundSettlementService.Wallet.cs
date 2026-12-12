using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class RefundSettlementService
{
    public async Task CompleteWalletAsync(Guid accountId,Guid id,CompleteWalletRefundRequest input,CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Trim().Length < 5 || input.Reason.Length > 2000) throw new BusinessException("Cần lý do xác nhận hoàn vào ví từ 5 đến 2.000 ký tự.");
        await using var tx = store.HasTransaction ? null : await store.BeginTransactionAsync(ct);
        await RequireAdmin(accountId,ct);
        await RefundMoneyRules.LockPaymentAsync(store,id,ct);
        var refund = await store.Set<Refund>().SingleOrDefaultAsync(r => r.Id == id,ct) ?? throw new BusinessException("Không tìm thấy yêu cầu hoàn tiền.",404);
        if (refund.Destination != "USER_WALLET") throw new BusinessException("Yêu cầu này không hoàn vào ví người dùng.",409);
        if (refund.Status != "COMPLETED")
        {
            if (refund.Status != "APPROVED" || refund.ReturnStage != "APPROVED_REFUND") throw new BusinessException("Hồ sơ chưa đủ điều kiện hoàn tiền vào ví.",409);
            var orderId = await store.Set<Payment>().Where(p => p.Id == refund.PaymentId).Select(p => p.OrderId).SingleAsync(ct);
            if (refund.Mode != "UNALLOCATED_PAYMENT" && await store.Set<OrderComplaint>().AnyAsync(c => c.OrderId == orderId && c.Status != "RESOLVED" && c.Status != "REJECTED",ct)) throw new BusinessException("Cần admin kết luận khiếu nại đang mở trước khi hoàn tiền.",409);
        }
        await SetRefundStatusAsync(accountId,id,new("COMPLETED","",refund.RestockReturnedItems,input.Reason.Trim()),ct);
        if (tx != null) await tx.CommitAsync(ct);
    }
}
