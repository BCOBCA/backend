using BCOBCA.BLL.Common;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class ReferralService
{
    private const string AfterSalesHold = "Tự động tạm giữ lượt giới thiệu: đơn xét điều kiện đang xử lý hậu mãi.";
    private const string AfterSalesAwardReview = "Đơn xét giới thiệu phát sinh hậu mãi sau ghi nhận. Cần đối chiếu lại kết quả đã chốt trước khi duyệt thưởng; không tự thay đổi voucher đã phát.";
    private sealed class QualificationHealth
    {
        public Guid Id { get; init; }
        public Guid? PeriodId { get; init; }
        public DateTimeOffset? At { get; init; }
        public string Status { get; init; } = "";
        public string Reason { get; init; } = "";
        public decimal? OriginalAmount { get; init; }
        public decimal Remaining { get; init; }
        public bool Disputed { get; init; }
        public bool Valid { get; init; }
    }
    private IQueryable<QualificationHealth> QualificationHealthRows()
    {
        var disputed = MarketplaceLedger.AfterSalesDisputedOrderIds(store);
        var paid = CarrierCollectionRules.EarnedPayments(store);
        return from referral in store.Set<AffiliateReferral>()
            join order in store.Set<Order>() on referral.QualifiedOrderId equals order.Id
            where referral.Status == "QUALIFIED" || referral.Status == "HELD" && referral.ReviewReason == AfterSalesHold
            let merchandise = store.Set<OrderItem>().Where(i => i.OrderId == order.Id).Sum(i => (decimal?)i.TotalPrice) ?? 0
            let returned = (from line in store.Set<RefundLine>() join refund in store.Set<Refund>() on line.RefundId equals refund.Id
                join item in store.Set<OrderItem>() on line.OrderItemId equals item.Id
                where item.OrderId == order.Id && refund.Status == "COMPLETED" && refund.OnlineBankReceiptId == null
                select (decimal?)line.Amount).Sum() ?? 0
            let remaining = merchandise - returned
            select new QualificationHealth { Id = referral.Id,PeriodId = referral.QualifiedPeriodId,At = referral.QualifiedAt,
                Status = referral.Status,Reason = referral.ReviewReason,OriginalAmount = referral.QualifiedOrderAmount,Remaining = remaining,
                Disputed = disputed.Contains(order.Id),Valid = remaining > 0 && !order.FinanceReviewRequired
                    && (order.Status == "DELIVERED" || order.Status == "COMPLETED")
                    && (order.PaymentStatus == "PAID" || order.PaymentStatus == "PARTIALLY_REFUNDED")
                    && paid.Any(p => p.Payment.OrderId == order.Id) };
    }
    private IQueryable<QualificationHealth> PeriodHealth(ReferralPeriod period)
    {
        var source = QualificationHealthRows();
        if (period.PeriodType == ReferralProgramRules.LegacyMonthly) return source.Where(h => h.PeriodId == period.Id);
        var parent = period.PeriodType == ReferralProgramRules.MonthlyTop ? period.ParentAnnualId : period.Id;
        return source.Where(h => h.PeriodId == parent && h.At >= period.StartsAt && h.At < period.EndsAt);
    }
    private async Task<bool> HoldAfterSalesAwardsAsync(ReferralPeriod period, Guid referralId, CancellationToken ct)
    {
        var grants = await store.Set<ReferralRewardGrant>().Where(g => g.PeriodId == period.Id
            && g.Status != "ISSUED" && g.Status != "REVOKED" && g.Status != "REVIEW_REQUIRED").ToArrayAsync(ct);
        foreach (var grant in grants)
        {
            Audit(null,"HOLD_REFERRAL_REWARD_AFTER_SALES",grant.Id,new ReferralGrantHoldSnapshot(grant.Status,grant.Error));
            grant.Status = "REVIEW_REQUIRED";grant.Error = AfterSalesAwardReview;
        }
        if (grants.Length > 0 || !await store.Set<AuditLog>().AnyAsync(a => a.EntityId == period.Id && a.Action == "REFERRAL_AFTER_SALES_REVIEW",ct))
        {
            Audit(null,"REFERRAL_AFTER_SALES_REVIEW",period.Id,new { ReferralId = referralId,GrantIds = grants.Select(g => g.Id).ToArray(),Reason = AfterSalesAwardReview });
            foreach (var actor in await store.Set<Account>().Where(a => a.Status == 1 && (a.Role == "Admin" || a.Role == "SuperAdmin")).Select(a => a.Id).ToArrayAsync(ct))
                await UserNotifications.AddAccountAsync(store,actor,"REFERRAL_REVIEW","Cần kiểm tra thưởng giới thiệu " + period.Month,AfterSalesAwardReview,"ReferralPeriod",period.Id,ct);
        }
        return grants.Length > 0;
    }
    private async Task<bool> GuardAfterSalesAwardsAsync(ReferralPeriod period, CancellationToken ct)
    {
        var minimum = Config(period).MinOrderAmount;
        var bad = await PeriodHealth(period).Where(h => h.Disputed || !h.Valid || h.Remaining < minimum || h.Status == "HELD")
            .Select(h => (Guid?)h.Id).FirstOrDefaultAsync(ct);
        if (bad == null) return false;
        await HoldAfterSalesAwardsAsync(period,bad.Value,ct);return true;
    }
    private static IQueryable<QualificationHealth> NeedingRevalidation(IQueryable<QualificationHealth> source,decimal minimum = 0)
        => source.Where(h => h.Status == "QUALIFIED" && (h.Disputed || !h.Valid || h.Remaining != h.OriginalAmount || h.Remaining < minimum)
            || h.Status == "HELD" && h.Reason == AfterSalesHold && !h.Disputed);
    private async Task<bool> RevalidateOneQualificationAsync(CancellationToken ct,Guid? periodId = null)
    {
        await using var tx = await store.BeginTransactionAsync(ct);
        var source = QualificationHealthRows();
        var minimum = 0m;
        if (periodId is { } selected)
        {
            source = source.Where(h => h.PeriodId == selected);
            minimum = Config(await Period(selected,ct)).MinOrderAmount;
        }
        var health = await NeedingRevalidation(source,minimum).OrderBy(h => h.At).ThenBy(h => h.Id).FirstOrDefaultAsync(ct);
        if (health == null) return false;
        var referral = await store.Set<AffiliateReferral>().SingleAsync(r => r.Id == health.Id,ct);
        var period = health.PeriodId == null ? null : await store.Set<ReferralPeriod>().SingleOrDefaultAsync(p => p.Id == health.PeriodId,ct);
        var valid = health.Valid && health.Remaining >= (period == null ? 0 : Config(period).MinOrderAmount);
        if (health.Disputed || !valid)
        {
            var closed = await store.Set<ReferralPeriod>().Where(p => p.Status == "CLOSED"
                && (p.Id == referral.QualifiedPeriodId || p.ParentAnnualId == referral.QualifiedPeriodId
                    && referral.QualifiedAt >= p.StartsAt && referral.QualifiedAt < p.EndsAt)).ToArrayAsync(ct);
            foreach (var affected in closed) await HoldAfterSalesAwardsAsync(affected,referral.Id,ct);
        }
        if (health.Disputed)
        {
            referral.Status = "HELD";referral.ReviewReason = AfterSalesHold;
            Audit(null,"REFERRAL_QUALIFICATION_HELD",referral.Id,new { referral.QualifiedOrderId,referral.QualifiedPeriodId,referral.QualifiedAt });
        }
        else if (!valid)
        {
            Audit(null,"REFERRAL_QUALIFICATION_INVALIDATED",referral.Id,new { referral.QualifiedOrderId,referral.QualifiedPeriodId,referral.QualifiedAt,referral.QualifiedOrderAmount,Remaining = health.Remaining });
            referral.Status = "PENDING";referral.QualifiedOrderId = null;referral.QualifiedPeriodId = null;referral.QualifiedAt = null;referral.QualifiedOrderAmount = null;
            referral.ReviewReason = "Đơn xét điều kiện đã hoàn hoặc không còn hợp lệ; tiếp tục xét đơn thành công khác.";
        }
        else
        {
            referral.Status = "QUALIFIED";referral.QualifiedOrderAmount = health.Remaining;
            if (referral.ReviewReason == AfterSalesHold) referral.ReviewReason = "";
            Audit(null,"REFERRAL_QUALIFICATION_REVALIDATED",referral.Id,new { referral.QualifiedOrderId,Remaining = health.Remaining });
        }
        await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);return true;
    }
    private async Task RestoreUnchangedAfterSalesAwardsAsync(ReferralPeriod period, CancellationToken ct)
    {
        var grants = await store.Set<ReferralRewardGrant>().Where(g => g.PeriodId == period.Id && g.Status == "REVIEW_REQUIRED" && g.Error == AfterSalesAwardReview).ToArrayAsync(ct);
        if (grants.Length == 0 || await PeriodHealth(period).AnyAsync(h => h.Disputed || !h.Valid || h.Status == "HELD",ct)) return;
        var limit = period.PeriodType == ReferralProgramRules.MonthlyTop ? ReferralProgramRules.TopLimit : int.MaxValue;
        var current = await Standings(period).OrderByDescending(s => s.Count).ThenBy(s => s.At).ThenBy(s => s.UserId).Take(limit).ToArrayAsync(ct);
        var frozen = await store.Set<ReferralResult>().Where(r => r.PeriodId == period.Id).OrderBy(r => r.Position).ToArrayAsync(ct);
        if (current.Length != frozen.Length || current.Where((s,i) => s.UserId != frozen[i].UserId || s.Count != frozen[i].SuccessfulReferrals || s.At != frozen[i].AchievedAt).Any()) return;
        foreach (var grant in grants)
        {
            // Only an explicit approval request reaches this path. Reapprove from scratch;
            // a cleared refund must never silently resume a previously approved payout.
            grant.Status = "AWAITING_APPROVAL";grant.Error = null;grant.ApprovedAt = null;grant.ApprovedByAccountId = null;
            Audit(null,"REFERRAL_AFTER_SALES_RESULTS_UNCHANGED",grant.Id,new { period.Id,period.Revision });
        }
    }
}
