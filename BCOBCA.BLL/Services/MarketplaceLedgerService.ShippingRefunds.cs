using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class MarketplaceLedgerService
{
    private async Task ApproveOriginalShippingRefundAsync(Guid? actor,Order order,ShippingLiabilityInput decision,CancellationToken ct)
    {
        var original=Math.Max(0,order.ShippingFee-order.ShippingDiscountAmount);
        if(original==0)return;
        var paymentId=await store.Set<Payment>().Where(p=>p.OrderId==order.Id).Select(p=>p.Id).SingleAsync(ct);
        await RefundMoneyRules.LockPaymentByIdAsync(store,paymentId,ct);
        var payment=await store.Set<Payment>().AsNoTracking().SingleAsync(p=>p.Id==paymentId,ct);
        if(!await CarrierCollectionRules.EarnedPayments(store).AnyAsync(e=>e.Payment.Id==paymentId,ct))return;
        var obligations=await store.Set<Refund>().Where(r=>r.PaymentId==paymentId&&(r.Status=="PENDING"||r.Status=="APPROVED"||r.Status=="COMPLETED")).ToArrayAsync(ct);
        // Legacy whole-payment reimbursement already included checkout shipping.
        // Its absence of a new component column is not permission to pay again.
        if(obligations.Any(r=>r.ShippingRefundAmount==0&&r.Amount==payment.Amount&&r.Mode is "LEGACY_FULL" or "CANCELLATION" or "DELIVERY_FAILURE"))return;
        var reserved=obligations.Where(r=>r.Mode!="RETURN_FEE_REFUND").Sum(r=>r.ShippingRefundAmount);
        var amount=Math.Max(0,original-reserved);if(amount==0)return;
        var totalReserved=obligations.Where(r=>r.Mode!="RETURN_FEE_REFUND").Sum(r=>r.Amount);
        if(totalReserved+amount>payment.Amount)throw new BusinessException("Quyền lợi hoàn phí ship vượt phần thanh toán còn được hoàn; cần đối chiếu các khoản đã duyệt.",409);
        Refund? target=null;
        if(decision.CaseType=="REFUND"&&decision.CaseId!=null)
        {
            var candidate=obligations.SingleOrDefault(r=>r.Id==decision.CaseId&&r.Status=="APPROVED"&&!RefundMoneyRules.ShippingOnly(r));
            if(candidate!=null)
            {
                var online=await store.Set<AuditLog>().Where(a=>a.EntityType=="Refund"&&a.EntityId==candidate.Id&&a.Action.StartsWith("ONLINE_REFUND_"))
                    .OrderByDescending(a=>a.CreatedAt).Select(a=>a.Action).FirstOrDefaultAsync(ct);
                var executing=online is "ONLINE_REFUND_PROCESSING" or "ONLINE_REFUND_UNKNOWN" or "ONLINE_REFUND_SUCCEEDED"
                    ||await store.Set<MarketplaceTransfer>().AnyAsync(t=>t.SubjectType=="REFUND"&&t.SubjectId==candidate.Id&&t.Status!="VERIFIED_FAILED",ct);
                if(!executing)target=candidate;
            }
        }
        if(target==null)
        {
            target=new Refund{Destination="USER_WALLET",PaymentId=paymentId,Mode="SHIPPING_FEE_REFUND",Status="APPROVED",ReturnStage="APPROVED_REFUND",CreatedAt=DateTimeOffset.UtcNow,
                IdempotencyKey="shipping-fault:"+decision.CommandId,RequestHash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(decision)))),
                Reason="Hoàn toàn bộ phí giao hàng khách đã trả theo kết luận lỗi shop hoặc sàn."};
            store.Set<Refund>().Add(target);
        }
        target.Amount+=amount;target.ShippingRefundAmount+=amount;
        store.Set<AfterSalesEvent>().Add(new(){ActorAccountId=actor,OrderId=order.Id,RefundId=target.Id,
            ComplaintId=decision.CaseType=="COMPLAINT"?decision.CaseId:null,Action="ORIGINAL_SHIPPING_REFUND_APPROVED",
            Reason=$"Duyệt hoàn toàn bộ phí giao hàng khách đã trả: {amount:N0} đ. Khoản này được tách khỏi tiền hàng và chỉ thực chi khi hoàn tiền thành công."});
        Audit(actor,"ORIGINAL_SHIPPING_REFUND_APPROVED",target.Id,"Refund",new{order.Id,decision.CommandId,decision.CaseId,decision.CaseType,decision.Cause,decision.EvidenceReference,Amount=amount,OriginalCustomerShipping=original});
    }
}
