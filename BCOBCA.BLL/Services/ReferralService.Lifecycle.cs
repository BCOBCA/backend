using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class ReferralService
{
    private sealed class QualificationCandidate
    {
        public Guid ReferralId { get; init; }
        public Guid OrderId { get; init; }
        public Guid PeriodId { get; init; }
        public DateTimeOffset At { get; init; }
        public decimal RemainingAmount { get; init; }
    }
    private IQueryable<QualificationCandidate> QualificationCandidates(DateTimeOffset now, Guid? periodId = null)
    {
        var paid = CarrierCollectionRules.EarnedPayments(store);
        var disputed = MarketplaceLedger.AfterSalesDisputedOrderIds(store);
        var deliveries = from d in SellerWalletRules.DeliveryRecords(store) group d by d.OrderId into g select new { OrderId = g.Key, At = g.Max(x => x.DeliveredAt) };
        return from referral in store.Set<AffiliateReferral>()
            join buyer in store.Set<User>() on referral.ReferredUserId equals buyer.Id
            join buyerAccount in store.Set<Account>() on buyer.AccountId equals buyerAccount.Id
            join owner in store.Set<User>() on referral.ReferrerUserId equals owner.Id
            join ownerAccount in store.Set<Account>() on owner.AccountId equals ownerAccount.Id
            join order in store.Set<Order>() on referral.ReferredUserId equals order.UserId
            join delivery in deliveries on order.Id equals delivery.OrderId
            join payment in paid on order.Id equals payment.Payment.OrderId
            where referral.Status == "PENDING" && referral.QualifiedAt == null && !buyer.IsDeleted && !owner.IsDeleted && buyerAccount.Status == 1 && ownerAccount.Status == 1
                && referral.ReferrerUserId != referral.ReferredUserId && !order.FinanceReviewRequired
                && (order.Status == "COMPLETED" || order.Status == "DELIVERED") && (order.PaymentStatus == "PAID" || order.PaymentStatus == "PARTIALLY_REFUNDED")
                && !disputed.Contains(order.Id) && delivery.At != null
                && !store.Set<Shipment>().Any(s => s.OrderId == order.Id && s.Status != "CANCELLED" && s.Status != "cancel" && s.Status != "delivered" && s.Status != "DELIVERED")
            let deliveryDeadline = delivery.At!.Value.AddDays(7)
            let paidAt = payment.CollectedAt > payment.Payment.PaidAt ? payment.CollectedAt : payment.Payment.PaidAt
            let paidDeadline = paidAt > deliveryDeadline ? paidAt!.Value : deliveryDeadline
            let refundClosed = (from refund in store.Set<Refund>() join p in store.Set<Payment>() on refund.PaymentId equals p.Id where p.OrderId == order.Id select refund.ClosedAt).Max()
            let complaintClosed = store.Set<OrderComplaint>().Where(c => c.OrderId == order.Id).Max(c => c.ResolvedAt)
            let refundDeadline = refundClosed > paidDeadline ? refundClosed!.Value : paidDeadline
            let clearedDeadline = complaintClosed > refundDeadline ? complaintClosed!.Value : refundDeadline
            let eligibleAt = referral.ReviewedAt > clearedDeadline ? referral.ReviewedAt!.Value : clearedDeadline
            from period in store.Set<ReferralPeriod>()
            where period.Status == "PUBLISHED" && (periodId == null || period.Id == periodId) && eligibleAt >= period.StartsAt && eligibleAt < period.EndsAt && period.PublishedAt <= eligibleAt && eligibleAt <= now
            let merchandise = store.Set<OrderItem>().Where(i => i.OrderId == order.Id).Sum(i => (decimal?)i.TotalPrice) ?? 0
            let returned = (from line in store.Set<RefundLine>() join refund in store.Set<Refund>() on line.RefundId equals refund.Id join p in store.Set<Payment>() on refund.PaymentId equals p.Id where p.OrderId == order.Id && refund.Status == "COMPLETED" select (decimal?)line.Amount).Sum() ?? 0
            select new QualificationCandidate { ReferralId = referral.Id, OrderId = order.Id, PeriodId = period.Id, At = eligibleAt, RemainingAmount = merchandise - returned };
    }
    public async Task<bool> QualifyOneAsync(CancellationToken ct, Guid? periodId = null)
    {
        await using var tx = await store.BeginTransactionAsync(ct);
        // Multiple orders may be eligible. Scan in eligibility order so a cancelled or fully returned
        // first order cannot consume the account's lifetime qualification.
        var now = DateTimeOffset.UtcNow;
        var periods = await store.Set<ReferralPeriod>().Where(p => p.Status == "PUBLISHED" && p.StartsAt <= now && (periodId == null || p.Id == periodId)).OrderBy(p => p.StartsAt).ToArrayAsync(ct);
        foreach (var period in periods)
        {
            var minimum = Config(period).MinOrderAmount;
            var candidate = await QualificationCandidates(now, period.Id).Where(c => c.RemainingAmount > 0 && c.RemainingAmount >= minimum).OrderBy(c => c.At).ThenBy(c => c.OrderId).ThenBy(c => c.ReferralId).FirstOrDefaultAsync(ct);
            if (candidate is null) continue;
            var referral = await store.Set<AffiliateReferral>().SingleAsync(r => r.Id == candidate.ReferralId, ct);
            referral.Status = "QUALIFIED"; referral.QualifiedAt = candidate.At; referral.QualifiedOrderId = candidate.OrderId; referral.QualifiedPeriodId = candidate.PeriodId;
            Audit(null, "QUALIFY_REFERRAL", referral.Id, new { candidate.OrderId, candidate.PeriodId, EligibleAt = candidate.At, RemainingMerchandise = candidate.RemainingAmount });
            await store.SaveChangesAsync(ct); await tx.CommitAsync(ct); return true;
        }
        return false;
    }
    public async Task CloseAsync(Guid? actor, Guid id, CancellationToken ct)
    {
        if (actor is { } admin) await RequireAdmin(admin, ct);
        var target = await Period(id, ct);
        if (target.Status == "CLOSED") return;
        if (target.Status != "PUBLISHED" || DateTimeOffset.UtcNow < target.EndsAt) throw new BusinessException("Kỳ chưa kết thúc hoặc chưa công bố", 409);
        // Drain eligible work before freezing snapshots. Serializable closure also detects a
        // qualification or review committed concurrently and retries instead of losing a result.
        for (var count = 0; count < 100; count++)
            if (!await QualifyOneAsync(ct, id)) break;
        await using var tx = await store.BeginTransactionAsync(ct); var p = await Period(id, ct);
        if (p.Status == "CLOSED") return;
        if (p.Status != "PUBLISHED" || DateTimeOffset.UtcNow < p.EndsAt) throw new BusinessException("Kỳ chưa kết thúc hoặc chưa công bố", 409);
        var cfg = Config(p);
        if (await QualificationCandidates(DateTimeOffset.UtcNow, p.Id).AnyAsync(c => c.RemainingAmount > 0 && c.RemainingAmount >= cfg.MinOrderAmount, ct)) throw new BusinessException("Đang xử lý lượt đủ điều kiện; hệ thống sẽ tiếp tục chốt ở lần chạy kế tiếp", 409);
        var entries = await Entries(p, ct);
        var resultUsers = entries.Select(e => e.UserId).ToArray();
        var accounts = await store.Set<User>().Where(u => resultUsers.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.AccountId, ct);
        var achieved = await store.Set<AffiliateReferral>().Where(r => r.QualifiedPeriodId == p.Id && r.Status == "QUALIFIED" && resultUsers.Contains(r.ReferrerUserId))
            .GroupBy(r => r.ReferrerUserId).Select(g => new { UserId = g.Key, At = g.Max(r => r.QualifiedAt) }).ToDictionaryAsync(g => g.UserId, g => g.At, ct);
        var templates = Read<Dictionary<Guid, VoucherRewardSnapshot>>(p.VoucherSnapshotsJson);
        decimal promised = 0;
        foreach (var entry in entries)
        {
            var result = new ReferralResult { PeriodId = p.Id, UserId = entry.UserId, Position = entry.Position, SuccessfulReferrals = entry.SuccessfulReferrals, AchievedAt = achieved[entry.UserId]!.Value, SnapshotJson = Write(entry) };
            store.Set<ReferralResult>().Add(result);
            var rewards = ReferralProgramRules.Rewards(cfg, entry.SuccessfulReferrals, entry.Position);
            foreach (var (type, reward) in new[] { ("RANK", rewards.Rank), ("LEADERBOARD", rewards.Top) })
            {
                if (reward is null) continue;
                promised += reward.Value * reward.Quantity;
                store.Set<ReferralRewardGrant>().Add(new() { PeriodId = p.Id, UserId = entry.UserId, ResultId = result.Id, VoucherTemplateId = reward.VoucherId, Type = type, RewardJson = Write(reward), VoucherSnapshotJson = Write(templates[reward.VoucherId]) });
            }
            store.Set<Notification>().Add(new() { RecipientAccountId = accounts[entry.UserId], Type = "REFERRAL_RESULT", Title = "Kết quả giới thiệu tháng " + p.Month, Body = $"Bạn đạt hạng {entry.RankName}, vị trí {entry.Position} với {entry.SuccessfulReferrals} lượt thành công. Xem lịch sử voucher thưởng.", TargetType = "ReferralPeriod", TargetId = p.Id, CreatedAt = DateTimeOffset.UtcNow });
        }
        if (promised > cfg.Budget) throw new BusinessException("Nghĩa vụ phần thưởng vượt ngân sách công bố; cần đối soát", 409);
        p.Status = "CLOSED"; p.ClosedAt = DateTimeOffset.UtcNow; p.Revision++;
        var nextMonth = ReferralProgramRules.Month(p.EndsAt); var range = ReferralProgramRules.Range(nextMonth);
        if (!await store.Set<ReferralPeriod>().AnyAsync(x => x.Month == nextMonth, ct))
            store.Set<ReferralPeriod>().Add(new() { Month = nextMonth, StartsAt = range.Start, EndsAt = range.End, ConfigurationJson = Write(cfg with { Budget = 0 }), VoucherSnapshotsJson = p.VoucherSnapshotsJson });
        Audit(actor, "CLOSE_REFERRAL_PERIOD", p.Id, new { Count = entries.Count, PromisedVoucherValue = promised });
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
    public async Task<bool> CloseOneAsync(CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var id = await store.Set<ReferralPeriod>().Where(p => p.Status == "PUBLISHED" && p.EndsAt <= now).OrderBy(p => p.EndsAt).Select(p => (Guid?)p.Id).FirstOrDefaultAsync(ct);
        if (id is null) return false;
        await CloseAsync(null, id.Value, ct); return true;
    }
    public async Task<bool> IssueOneAsync(CancellationToken ct)
    {
        Guid? candidateId = null;
        try
        {
            await using var tx = await store.BeginTransactionAsync(ct);
            var grant = await store.Set<ReferralRewardGrant>().Where(g => g.Status == "PENDING").OrderBy(g => g.CreatedAt).ThenBy(g => g.Id).FirstOrDefaultAsync(ct);
            if (grant is null) return false;
            candidateId = grant.Id; var reward = Read<ReferralRewardDto>(grant.RewardJson); var snapshot = Read<VoucherRewardSnapshot>(grant.VoucherSnapshotJson);
            var now = DateTimeOffset.UtcNow; var expiry = now.AddDays(reward.ValidDays);
            for (var index = 0; index < reward.Quantity; index++)
            {
                if (await store.Set<Voucher>().AnyAsync(v => v.ReferralRewardGrantId == grant.Id && v.RewardUnitIndex == index, ct)) continue;
                var voucher = new Voucher { Code = "RF" + Guid.NewGuid().ToString("N").ToUpperInvariant(), Description = reward.Name ?? "Voucher", DiscountType = snapshot.DiscountType, DiscountValue = snapshot.DiscountValue, MaxDiscount = snapshot.MaxDiscount, MinOrderAmount = snapshot.MinOrderAmount, MinLevel = snapshot.MinLevel,
                    StartsAt = now, ExpiresAt = expiry, Status = "ACTIVE", PerUserLimit = 1, UsageLimit = 1, RewardOwnerUserId = grant.UserId, ReferralRewardGrantId = grant.Id, RewardUnitIndex = index, RewardTemplateId = reward.VoucherId };
                store.Set<Voucher>().Add(voucher); store.Set<UserVoucher>().Add(new() { UserId = grant.UserId, VoucherId = voucher.Id, Status = "AVAILABLE", ClaimedAt = now });
                foreach (var target in snapshot.Targets) store.Set<VoucherTarget>().Add(new() { VoucherId = voucher.Id, BrandId = target.BrandId, ProductId = target.ProductId, CategoryId = target.CategoryId });
            }
            grant.Status = "ISSUED"; grant.Attempts++; grant.Error = null; grant.IssuedAt = now; grant.ExpiresAt = expiry;
            var accountId = await store.Set<User>().Where(u => u.Id == grant.UserId).Select(u => u.AccountId).SingleAsync(ct);
            store.Set<Notification>().Add(new() { RecipientAccountId = accountId, Type = "REFERRAL_REWARD", Title = grant.Type == "RANK" ? "Bạn đã nhận thưởng hạng" : "Bạn đã nhận thưởng Top", Body = $"{reward.Quantity} voucher {reward.Name} đã có trong Ưu đãi của tôi.", TargetType = "ReferralRewardGrant", TargetId = grant.Id, CreatedAt = now });
            Audit(null, "ISSUE_REFERRAL_REWARD", grant.Id, new { reward.Quantity, ExpiresAt = expiry });
            await store.SaveChangesAsync(ct); await tx.CommitAsync(ct); return true;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception error) when (candidateId is not null)
        {
            // Do not save tracked objects from a rolled-back issuance transaction. The worker uses
            // a fresh scope to record failures, preserving atomic issuance and safe manual retries.
            throw new ReferralIssuanceException(candidateId.Value, error);
        }
    }
    public async Task MarkGrantFailedAsync(Guid id, CancellationToken ct)
    {
        await using var tx = await store.BeginTransactionAsync(ct);
        var grant = await store.Set<ReferralRewardGrant>().SingleAsync(g => g.Id == id, ct);
        if (grant.Status == "ISSUED" || grant.Status != "PENDING") return;
        grant.Attempts++; grant.Status = grant.Attempts < 3 ? "PENDING" : "FAILED"; grant.Error = "Cấp voucher chưa thành công. Kiểm tra nhật ký và thử lại an toàn.";
        Audit(null, "REFERRAL_REWARD_ISSUANCE_FAILED", grant.Id, new { grant.Attempts, grant.Status });
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
}

public sealed class ReferralIssuanceException(Guid grantId, Exception error) : Exception("Referral voucher issuance failed", error)
{
    public Guid GrantId { get; } = grantId;
}
