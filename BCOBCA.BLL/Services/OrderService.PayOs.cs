using BCOBCA.BLL.Common;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class OrderService
{
    public async Task RecoverPayOsDraftsAsync(Guid userId, CancellationToken ct)
    {
        // Entering a fresh checkout supersedes older unpaid QR attempts, including other devices.
        var pending = await store.Set<Order>().AsNoTracking().Where(o => o.UserId == userId
            && (o.Status == "AWAITING_PAYMENT" || o.Status == "PENDING") && o.PaymentStatus == "UNPAID"
            && store.Set<Payment>().Any(p => p.OrderId == o.Id && p.PaymentMethod == "PAYOS" && p.PaidAt == null))
            .OrderBy(o => o.CreatedAt).ThenBy(o => o.Id).Select(o => new { o.Id, o.CheckoutGroupId }).ToArrayAsync(ct);
        foreach (var group in pending.GroupBy(o => o.CheckoutGroupId ?? o.Id))
            await AbandonPayOsCheckoutAsync(userId, group.First().Id, ct);
    }

    public async Task AbandonPayOsCheckoutAsync(Guid userId, Guid orderId, CancellationToken ct)
    {
        await using var tx = store.HasTransaction ? null : await store.BeginTransactionAsync(ct);
        var order = await store.Set<Order>().AsNoTracking().SingleOrDefaultAsync(o => o.Id == orderId && o.UserId == userId, ct)
            ?? throw new BusinessException("Không tìm thấy phiên thanh toán của bạn.", 404);
        var group = order.CheckoutGroupId ?? order.Id;
        var drafts = await store.Set<Order>().AsNoTracking().Where(o => o.UserId == userId
            && (o.CheckoutGroupId == group || o.CheckoutGroupId == null && o.Id == orderId)).OrderBy(o => o.CreatedAt).ThenBy(o => o.Id).ToArrayAsync(ct);
        var root = drafts.FirstOrDefault(o => o.Id == group) ?? drafts[0];
        var payment = await store.Set<Payment>().SingleOrDefaultAsync(p => p.OrderId == root.Id && p.PaymentMethod == "PAYOS", ct)
            ?? throw new BusinessException("Phiên thanh toán không phải QR.", 409);
        // Match the webhook's root payment lock before inspecting payment or releasing holds.
        await store.Set<Payment>().Where(p => p.Id == payment.Id).ExecuteUpdateAsync(x => x.SetProperty(p => p.ProviderReference, p => p.ProviderReference), ct);
        var ids = drafts.Select(o => o.Id).ToArray();
        if (await store.Set<Payment>().AnyAsync(p => ids.Contains(p.OrderId) && (p.PaymentMethod != "PAYOS" || p.PaidAt != null), ct))
        { if (tx is not null) await tx.CommitAsync(ct); return; }
        foreach (var draft in await store.Set<Order>().Where(o => ids.Contains(o.Id) && o.PaymentStatus == "UNPAID"
            && (o.Status == "AWAITING_PAYMENT" || o.Status == "PENDING")).ToArrayAsync(ct))
            await ChangeAsync(draft, "CANCELLED", null, false, ct, "Chưa thanh toán QR; kết thúc phiên đặt hàng.");
        var bankSources=store.Set<OnlineBankReceipt>().Where(r=>r.CheckoutGroupId==group&&r.UserId==userId);
        var received=await bankSources.SumAsync(r=>r.Amount,ct);
        var expected=await store.Set<Payment>().Where(p=>ids.Contains(p.OrderId)).SumAsync(p=>p.Amount,ct);
        if(received>0&&(received<expected||await store.Set<Refund>().AnyAsync(r=>r.OnlineBankReceiptId!=null&&bankSources.Any(b=>b.Id==r.OnlineBankReceiptId)&&r.Status!="REJECTED",ct)))
            await OnlineBankFunds.ReserveUnallocatedAsync(store,group,userId,root.Id,ct);
        if (tx is not null) await tx.CommitAsync(ct);
    }
}
