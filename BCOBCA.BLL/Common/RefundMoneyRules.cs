using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Common;

public static class RefundMoneyRules
{
    public static bool ShippingOnly(Refund refund)=>refund.Mode is "SHIPPING_FEE_REFUND" or "RETURN_FEE_REFUND";
    public static decimal Merchandise(Refund refund)=>refund.Amount-refund.ShippingRefundAmount;
    public static decimal CustomerAmount(Refund refund)
    {
        if(refund.ShippingDeductionAmount<0||refund.ShippingDeductionAmount>refund.Amount)
            throw new BusinessException("Phí hoàn khấu trừ vượt quyền lợi hoàn tiền đã duyệt.",409);
        return refund.Amount-refund.ShippingDeductionAmount;
    }
    public static async Task<(decimal Amount,decimal Shipping)> RemainingOriginalAsync(ICommerceStore store,Payment payment,Order order,CancellationToken ct)
    {
        if(!store.HasTransaction)throw new InvalidOperationException("Refund reservation requires a transaction.");
        await LockPaymentByIdAsync(store,payment.Id,ct);
        var rows=await store.Set<Refund>().Where(r=>r.PaymentId==payment.Id&&r.OnlineBankReceiptId==null&&r.Mode!="RETURN_FEE_REFUND"&&(r.Status=="PENDING"||r.Status=="APPROVED"||r.Status=="COMPLETED")).ToArrayAsync(ct);
        var remaining=payment.Amount-rows.Sum(r=>r.Amount);
        if(remaining<0)throw new BusinessException("Các khoản hoàn đã ghi nhận vượt thanh toán; cần đối chiếu dữ liệu gốc.",409);
        var shipping=Math.Max(0,order.ShippingFee-order.ShippingDiscountAmount);
        var reserved=rows.Sum(r=>r.ShippingRefundAmount);
        if(rows.Any(r=>r.Amount==payment.Amount&&r.Mode is "LEGACY_FULL" or "CANCELLATION" or "DELIVERY_FAILURE"))reserved=shipping;
        return(remaining,Math.Min(remaining,Math.Max(0,shipping-reserved)));
    }

    public static async Task LockPaymentAsync(ICommerceStore store,Guid refundId,CancellationToken ct)
    {
        var payment=await store.Set<Refund>().Where(r=>r.Id==refundId).Select(r=>(Guid?)r.PaymentId).SingleOrDefaultAsync(ct)
            ??throw new BusinessException("Không tìm thấy khoản hoàn tiền.",404);
        await LockPaymentByIdAsync(store,payment,ct);
    }
    public static async Task LockPaymentByIdAsync(ICommerceStore store,Guid paymentId,CancellationToken ct)
    {
        await store.Set<Payment>().Where(p=>p.Id==paymentId).ExecuteUpdateAsync(s=>s.SetProperty(p=>p.Amount,p=>p.Amount),ct);
        var tracked=store.Set<Payment>().Local.SingleOrDefault(p=>p.Id==paymentId);
        if(tracked!=null)await store.ReloadAsync(tracked,ct);
    }

    public static async Task RequireCapacityAsync(ICommerceStore store,Refund current,Payment payment,CancellationToken ct)
    {
        var previous=store.Set<Refund>().Where(r=>r.PaymentId==payment.Id&&r.OnlineBankReceiptId==null&&r.Id!=current.Id&&r.Status=="COMPLETED");
        var gross=await previous.Where(r=>r.Mode!="RETURN_FEE_REFUND").SumAsync(r=>r.Amount,ct);
        var cash=await previous.SumAsync(r=>r.Amount-r.ShippingDeductionAmount,ct);
        if(current.Mode!="RETURN_FEE_REFUND"&&gross+current.Amount>payment.Amount||cash+CustomerAmount(current)>payment.Amount)
            throw new BusinessException("Tổng quyền lợi hoặc tiền thực hoàn vượt thanh toán gốc.",409);
    }

    public static async Task RequireNoOtherExecutionAsync(ICommerceStore store,Guid paymentId,Guid currentId,CancellationToken ct)
    {
        var others=await store.Set<Refund>().Where(r=>r.PaymentId==paymentId&&r.OnlineBankReceiptId==null&&r.Id!=currentId&&r.Status=="APPROVED").Select(r=>r.Id).ToArrayAsync(ct);
        if(await store.Set<MarketplaceTransfer>().AnyAsync(t=>t.SubjectType=="REFUND"&&others.Contains(t.SubjectId)&&t.Status!="VERIFIED_FAILED",ct))
            throw new BusinessException("Đang thực hiện khoản hoàn khác của cùng thanh toán; cần đối soát kết quả trước.",409);
        foreach(var other in others)
        {
            var state=await store.Set<AuditLog>().Where(a=>a.EntityType=="Refund"&&a.EntityId==other&&a.Action.StartsWith("ONLINE_REFUND_"))
                .OrderByDescending(a=>a.CreatedAt).Select(a=>a.Action).FirstOrDefaultAsync(ct);
            if(state is "ONLINE_REFUND_PROCESSING" or "ONLINE_REFUND_UNKNOWN" or "ONLINE_REFUND_SUCCEEDED")
                throw new BusinessException("Cổng thanh toán đang xử lý khoản hoàn khác; cần đối soát trước khi tạo lần thực hiện tiếp theo.",409);
        }
    }
}
