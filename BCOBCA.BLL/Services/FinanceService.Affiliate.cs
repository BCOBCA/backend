using BCOBCA.BLL.Common;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class FinanceService
{
    private async Task AccrueAffiliateAsync(Order order,CancellationToken ct)
    {
        var attribution=await store.Set<AffiliateAttribution>().SingleOrDefaultAsync(a=>a.OrderId==order.Id,ct);
        if(attribution==null){
            if(await store.Set<User>().AnyAsync(u=>u.Id==order.UserId&&u.ReferredByUserId!=null,ct)
                &&await store.Set<OrderItem>().AnyAsync(i=>i.OrderId==order.Id&&i.AffiliateCommissionRateSnapshot==null
                    &&!store.Set<AffiliateCommission>().Any(c=>c.OrderItemId==i.Id),ct)){
                await ReviewAffiliateSnapshotAsync(order.Id,ct);await store.SaveChangesAsync(ct);
            }
            return;
        }
        var profile=await store.Set<AffiliateProfile>().SingleAsync(p=>p.Id==attribution.AffiliateProfileId,ct);
        if(profile.UserId==order.UserId)return;
        var wallet=await store.Set<AffiliateWallet>().SingleAsync(w=>w.AffiliateProfileId==profile.Id,ct);
        var lines=await store.Set<OrderItem>().Where(i=>i.OrderId==order.Id).OrderBy(i=>i.Id).ToArrayAsync(ct);
        var existing=await store.Set<AffiliateCommission>().Where(c=>c.AffiliateProfileId==profile.Id&&lines.Select(i=>i.Id).Contains(c.OrderItemId)).Select(c=>c.OrderItemId).ToArrayAsync(ct);
        var missingOriginal=false;
        foreach(var line in lines.Where(i=>!existing.Contains(i.Id)))
        {
            if(line.AffiliateCommissionRateSnapshot==null||line.AffiliateCommissionAmountSnapshot==null){missingOriginal=true;continue;}
            if(line.AffiliateCommissionAmountSnapshot==0)continue;
            var commission=new AffiliateCommission{AffiliateProfileId=profile.Id,OrderItemId=line.Id,CommissionRate=line.AffiliateCommissionRateSnapshot.Value,
                BaseAmount=line.TotalPrice,CommissionAmount=line.AffiliateCommissionAmountSnapshot.Value,Rank=line.AffiliateRankSnapshot,
                RankName=line.AffiliateRankNameSnapshot??"",Status="PENDING",CreatedAt=DateTimeOffset.UtcNow};
            // Evidence may be restored after a real partial refund. Preserve the original
            // capped amount and replay only original-linked pending adjustments, never
            // credit the already-refunded quantity again.
            var completed=await(from lineRefund in store.Set<RefundLine>() join refund in store.Set<Refund>() on lineRefund.RefundId equals refund.Id
                where lineRefund.OrderItemId==line.Id&&refund.Status=="COMPLETED"
                orderby refund.CompletedAt,refund.Id select new{RefundId=refund.Id,lineRefund.Quantity}).ToArrayAsync(ct);
            if(completed.Sum(r=>r.Quantity)>line.Quantity){missingOriginal=true;continue;}
            var previousQuantity=0;
            foreach(var returned in completed){
                var amount=MarketplaceMoneyRules.QuantityRefund(commission.CommissionAmount,line.Quantity,previousQuantity,returned.Quantity);
                previousQuantity+=returned.Quantity;commission.ReversedAmount+=amount;
            }
            if(commission.ReversedAmount==commission.CommissionAmount)commission.Status="REVERSED";
            var remaining=commission.CommissionAmount-commission.ReversedAmount;
            store.Set<AffiliateCommission>().Add(commission);wallet.PendingBalance+=remaining;
            Ledger(wallet,"PENDING_CREDIT",remaining,wallet.PendingBalance,"Commission",commission.Id);
        }
        if(missingOriginal)await ReviewAffiliateSnapshotAsync(order.Id,ct);
        wallet.UpdatedAt=DateTimeOffset.UtcNow;
        // Affiliate accrual has its own unique per-line key and runs before ORDER_EARN checks,
        // so verified legacy snapshots can later be retried without repeating shop/reward credit.
        await store.SaveChangesAsync(ct);
    }

    private async Task ReviewAffiliateSnapshotAsync(Guid orderId,CancellationToken ct)
    {
        if(!await store.Set<AfterSalesEvent>().AnyAsync(e=>e.OrderId==orderId&&e.Action=="AFFILIATE_ORIGINAL_SNAPSHOT_REVIEW",ct))
            store.Set<AfterSalesEvent>().Add(new(){OrderId=orderId,Action="AFFILIATE_ORIGINAL_SNAPSHOT_REVIEW",Reason="Thiếu hoặc chưa khớp nguồn, tỷ lệ, hạn mức hoa hồng và phân bổ hoàn trả gốc. Cần chứng từ gốc; không dùng cấu hình hiện tại để tính thay."});
    }

    private sealed class CommissionCandidate
    {
        public Guid Id { get; init; }
        public DateTimeOffset EarnedAt { get; init; }
    }

    private IQueryable<CommissionCandidate> ReleaseCandidates(DateTimeOffset now)
    {
        var disputed=MarketplaceLedger.DisputedOrderIds(store);
        var paid=CarrierCollectionRules.EarnedPayments(store);
        var delivered=from d in SellerWalletRules.DeliveryRecords(store) group d by d.OrderId into g
            select new{OrderId=g.Key,At=g.Max(d=>d.DeliveredAt)};
        return from commission in store.Set<AffiliateCommission>()
            join item in store.Set<OrderItem>() on commission.OrderItemId equals item.Id
            join order in store.Set<Order>() on item.OrderId equals order.Id
            join delivery in delivered on order.Id equals delivery.OrderId
            join payment in paid on order.Id equals payment.Payment.OrderId
            join profile in store.Set<AffiliateProfile>() on commission.AffiliateProfileId equals profile.Id
            join owner in store.Set<User>() on profile.UserId equals owner.Id
            join account in store.Set<Account>() on owner.AccountId equals account.Id
            join wallet in store.Set<AffiliateWallet>() on profile.Id equals wallet.AffiliateProfileId
            where commission.Status=="PENDING"&&commission.CommissionAmount>commission.ReversedAmount
                &&wallet.PendingBalance>=commission.CommissionAmount-commission.ReversedAmount
                &&profile.Status=="ACTIVE"&&account.Status==1&&!order.FinanceReviewRequired&&!PlatformFeeRules.ProvisionalFundingOrderIds(store).Contains(order.Id)
                &&(order.Status=="COMPLETED"||order.Status=="DELIVERED")&&!disputed.Contains(order.Id)&&delivery.At!=null
                &&!store.Set<Shipment>().Any(s=>s.OrderId==order.Id&&s.Status!="CANCELLED"&&s.Status!="cancel"&&s.Status!="delivered"&&s.Status!="DELIVERED")
            let deadline=delivery.At!.Value.AddDays(SellerWalletRules.HoldDays)
            let paidAt=payment.CollectedAt>payment.Payment.PaidAt?payment.CollectedAt:payment.Payment.PaidAt
            let paidDeadline=paidAt>deadline?paidAt!.Value:deadline
            let refundClosed=(from refund in store.Set<Refund>() join p in store.Set<Payment>() on refund.PaymentId equals p.Id
                where p.OrderId==order.Id select refund.ClosedAt).Max()
            let complaintClosed=store.Set<OrderComplaint>().Where(c=>c.OrderId==order.Id).Max(c=>c.ResolvedAt)
            let refundDeadline=refundClosed>paidDeadline?refundClosed!.Value:paidDeadline
            let eligibleAt=complaintClosed>refundDeadline?complaintClosed!.Value:refundDeadline
            where eligibleAt<=now
            select new CommissionCandidate{Id=commission.Id,EarnedAt=eligibleAt};
    }

    private async Task ReleaseCommissionAsync(CommissionCandidate candidate,Guid? actor,CancellationToken ct)
    {
        var commission=await store.Set<AffiliateCommission>().SingleAsync(c=>c.Id==candidate.Id,ct);
        var wallet=await store.Set<AffiliateWallet>().SingleAsync(w=>w.AffiliateProfileId==commission.AffiliateProfileId,ct);
        var amount=commission.CommissionAmount-commission.ReversedAmount;
        if(commission.Status!="PENDING"||amount<=0||wallet.PendingBalance<amount)throw new BusinessException("Hoa hồng hoặc số dư chờ về vừa thay đổi. Cần đối chiếu lại.",409);
        wallet.PendingBalance-=amount;wallet.UpdatedAt=DateTimeOffset.UtcNow;
        commission.Status="APPROVED";commission.ApprovedAt=DateTimeOffset.UtcNow;
        Ledger(wallet,"PENDING_DEBIT",-amount,wallet.PendingBalance,"Commission",commission.Id);
        WalletLedger.CreditAvailable(store,wallet,amount,"Commission",commission.Id);
        store.Set<AuditLog>().Add(new(){AccountId=actor,EntityType="AffiliateCommission",EntityId=commission.Id,
            Action=actor==null?"AUTO_RELEASE_COMMISSION":"APPROVE_COMMISSION",CreatedAt=DateTimeOffset.UtcNow,
            Details=System.Text.Json.JsonSerializer.Serialize(new{EligibleAt=candidate.EarnedAt,ReleasedAt=commission.ApprovedAt})});
    }

    public async Task<bool> ReleaseOneCommissionAsync(CancellationToken ct)
    {
        await using var tx=await store.BeginTransactionAsync(ct);
        var candidate=await ReleaseCandidates(DateTimeOffset.UtcNow).OrderBy(c=>c.EarnedAt).ThenBy(c=>c.Id).FirstOrDefaultAsync(ct);
        if(candidate==null)return false;
        await ReleaseCommissionAsync(candidate,null,ct);await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);return true;
    }
}
