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
            where referral.Status == "PENDING" && referral.QualifiedAt == null && !buyer.IsDeleted && !owner.IsDeleted && buyerAccount.Status == 1 && ownerAccount.Status == 1 && !buyerAccount.IsDeleted && !ownerAccount.IsDeleted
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
            let rawEligibleAt = referral.ReviewedAt > clearedDeadline ? referral.ReviewedAt!.Value : clearedDeadline
            let verifiedAt = store.Set<AccountActionToken>().Where(t => t.AccountId == buyerAccount.Id && t.Action == "VERIFY_EMAIL" && t.UsedAt != null).Min(t => t.UsedAt)
            from period in store.Set<ReferralPeriod>()
            let eligibleAt = period.PeriodType == ReferralProgramRules.AnnualRank && verifiedAt > rawEligibleAt ? verifiedAt!.Value : rawEligibleAt
            where period.Status == "PUBLISHED" && period.PeriodType != ReferralProgramRules.MonthlyTop && (periodId == null || period.Id == periodId) && eligibleAt >= period.StartsAt && eligibleAt < period.EndsAt && period.PublishedAt <= eligibleAt && eligibleAt <= now
                && (period.PeriodType != ReferralProgramRules.AnnualRank || buyerAccount.EmailVerified && verifiedAt != null)
            let merchandise = store.Set<OrderItem>().Where(i => i.OrderId == order.Id).Sum(i => (decimal?)i.TotalPrice) ?? 0
            let returned = (from line in store.Set<RefundLine>() join refund in store.Set<Refund>() on line.RefundId equals refund.Id join p in store.Set<Payment>() on refund.PaymentId equals p.Id where p.OrderId == order.Id && refund.Status == "COMPLETED" select (decimal?)line.Amount).Sum() ?? 0
            select new QualificationCandidate { ReferralId = referral.Id, OrderId = order.Id, PeriodId = period.Id, At = eligibleAt, RemainingAmount = merchandise - returned };
    }
    public async Task<bool> QualifyOneAsync(CancellationToken ct, Guid? periodId = null, DateTimeOffset? eligibleBeforeExclusive = null)
    {
        if (await RevalidateOneQualificationAsync(ct,periodId)) return true;
        await using var tx = await store.BeginTransactionAsync(ct);
        // Multiple orders may be eligible. Scan in eligibility order so a cancelled or fully returned
        // first order cannot consume the account's lifetime qualification.
        var now = DateTimeOffset.UtcNow;
        var periods = await store.Set<ReferralPeriod>().Where(p => p.Status == "PUBLISHED" && p.PeriodType != ReferralProgramRules.MonthlyTop && p.StartsAt <= now && (periodId == null || p.Id == periodId)).OrderBy(p => p.PeriodType == ReferralProgramRules.AnnualRank ? 0 : 1).ThenBy(p => p.StartsAt).ToArrayAsync(ct);
        foreach (var period in periods)
        {
            var minimum = Config(period).MinOrderAmount;
            var candidate = await QualificationCandidates(now, period.Id).Where(c => c.RemainingAmount >= minimum && (eligibleBeforeExclusive == null || c.At < eligibleBeforeExclusive) && c.RemainingAmount > 0).OrderBy(c => c.At).ThenBy(c => c.OrderId).ThenBy(c => c.ReferralId).FirstOrDefaultAsync(ct);
            if (candidate is null) continue;
            var referral = await store.Set<AffiliateReferral>().SingleAsync(r => r.Id == candidate.ReferralId, ct);
            referral.Status = "QUALIFIED"; referral.QualifiedAt = candidate.At; referral.QualifiedOrderId = candidate.OrderId; referral.QualifiedOrderAmount = candidate.RemainingAmount; referral.QualifiedPeriodId = candidate.PeriodId;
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
        var qualificationId = target.PeriodType == ReferralProgramRules.MonthlyTop ? target.ParentAnnualId ?? throw new BusinessException("Thiếu chương trình hạng năm gốc", 409) : id;
        for (var count = 0; count < 100; count++)
            if (!await QualifyOneAsync(ct, qualificationId, target.EndsAt)) break;
        await using var tx = await store.BeginTransactionAsync(ct); var p = await Period(id, ct);
        if (p.Status == "CLOSED") return;
        if (p.Status != "PUBLISHED" || DateTimeOffset.UtcNow < p.EndsAt) throw new BusinessException("Kỳ chưa kết thúc hoặc chưa công bố", 409);
        var cfg = Config(p);
        var qualificationMinimum = Config(await Period(qualificationId, ct)).MinOrderAmount;
        if (await NeedingRevalidation(PeriodHealth(p),qualificationMinimum).AnyAsync(ct))
            throw new BusinessException("Đang xét lại đơn hậu mãi của kỳ giới thiệu; hệ thống sẽ tiếp tục chốt sau khi hoàn tất đối soát.",409);
        if (await QualificationCandidates(DateTimeOffset.UtcNow, qualificationId).AnyAsync(c => c.At < p.EndsAt && c.RemainingAmount > 0 && c.RemainingAmount >= qualificationMinimum, ct)) throw new BusinessException("Đang xử lý lượt đủ điều kiện; hệ thống sẽ tiếp tục chốt ở lần chạy kế tiếp", 409);
        var entries = await Entries(p, ct);
        var resultUsers = entries.Select(e => e.UserId).ToArray();
        var accounts = await store.Set<User>().Where(u => resultUsers.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.AccountId, ct);
        var achieved = await QualifiedReferrals(p).Where(r => resultUsers.Contains(r.ReferrerUserId))
            .GroupBy(r => r.ReferrerUserId).Select(g => new { UserId = g.Key, At = g.Max(r => r.QualifiedAt) }).ToDictionaryAsync(g => g.UserId, g => g.At, ct);
        var templates = Read<Dictionary<Guid, VoucherRewardSnapshot>>(p.VoucherSnapshotsJson);
        decimal promised = 0;
        foreach (var entry in entries)
        {
            var result = new ReferralResult { PeriodId = p.Id, UserId = entry.UserId, Position = entry.Position, SuccessfulReferrals = entry.SuccessfulReferrals, AchievedAt = achieved[entry.UserId]!.Value, SnapshotJson = Write(entry) };
            store.Set<ReferralResult>().Add(result);
            void AddGrant(string type, IReadOnlyList<ReferralRewardDto> rewards, bool bundle)
            {
                if (rewards.Count == 0) return;
                promised += RewardValue(rewards);
                store.Set<ReferralRewardGrant>().Add(new() { PeriodId = p.Id, UserId = entry.UserId, ResultId = result.Id, VoucherTemplateId = rewards[0].IsInline ? null : rewards[0].VoucherId, Type = type,
                    RewardJson = bundle ? Write(rewards) : Write(rewards[0]), VoucherSnapshotJson = bundle ? Write(rewards.ToDictionary(RewardKey, r => templates[RewardKey(r)])) : Write(templates[RewardKey(rewards[0])]) });
            }
            if (p.PeriodType == ReferralProgramRules.AnnualRank) AddGrant("ANNUAL_RANK", entry.RankRewards ?? [], true);
            else if (entry.RankReward is { } rankReward) AddGrant("RANK", [rankReward], false);
            if (entry.TopRewards is { Count: > 0 } topRewards) AddGrant("MONTHLY_TOP", topRewards, true);
            else if (entry.TopReward is { } topReward) AddGrant(p.PeriodType == ReferralProgramRules.MonthlyTop ? "MONTHLY_TOP" : "LEADERBOARD", [topReward], false);
            var title = p.PeriodType == ReferralProgramRules.AnnualRank ? "Kết quả hạng giới thiệu năm " : "Kết quả giới thiệu tháng ";
            var body = p.PeriodType == ReferralProgramRules.MonthlyTop ? $"Bạn có {entry.SuccessfulReferrals} lượt hợp lệ, vị trí {entry.Position}. Xem kết quả Top 50 và voucher thưởng." : entry.Rank == 0 ? $"Bạn có {entry.SuccessfulReferrals} lượt hợp lệ, chưa được xếp hạng nhận voucher của năm. Mỗi hạng chỉ có một người đủ điều kiện." : $"Bạn đạt hạng {entry.RankName} với {entry.SuccessfulReferrals} lượt hợp lệ. Xem lịch sử voucher thưởng.";
            store.Set<Notification>().Add(new() { RecipientAccountId = accounts[entry.UserId], Type = "REFERRAL_RESULT", Title = title + p.Month, Body = body, TargetType = "ReferralPeriod", TargetId = p.Id, CreatedAt = DateTimeOffset.UtcNow });
        }
        if (p.PeriodType != ReferralProgramRules.AnnualRank && promised > cfg.Budget) throw new BusinessException("Nghĩa vụ phần thưởng vượt ngân sách công bố; cần đối soát", 409);
        p.Status = "CLOSED"; p.ClosedAt = DateTimeOffset.UtcNow; p.Revision++;
        Audit(actor, "CLOSE_REFERRAL_PERIOD", p.Id, new { Count = entries.Count, PromisedVoucherValue = promised });
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
    public async Task<bool> CloseOneAsync(CancellationToken ct, ISet<Guid>? attempted = null)
    {
        var now = DateTimeOffset.UtcNow;
        var excluded = attempted?.ToArray() ?? [];
        var id = await store.Set<ReferralPeriod>().Where(p => p.Status == "PUBLISHED" && p.EndsAt <= now && !excluded.Contains(p.Id)).OrderBy(p => p.EndsAt).Select(p => (Guid?)p.Id).FirstOrDefaultAsync(ct);
        if (id is null) return false;
        attempted?.Add(id.Value);
        await CloseAsync(null, id.Value, ct); return true;
    }
    public async Task<bool> IssueOneAsync(CancellationToken ct)
    {
        Guid? candidateId = null;
        try
        {
            await using var tx = await store.BeginTransactionAsync(ct);
            var grant = await store.Set<ReferralRewardGrant>().Where(g => g.Status == "PENDING" && g.ApprovedAt != null && g.ApprovedByAccountId != null).OrderBy(g => g.CreatedAt).ThenBy(g => g.Id).FirstOrDefaultAsync(ct);
            if (grant is null) return false;
            candidateId = grant.Id;
            if (await GuardAfterSalesAwardsAsync(await Period(grant.PeriodId,ct),ct))
            { await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);return true; }
            var rewards = GrantRewards(grant);
            if (rewards.Count == 0) throw new BusinessException("Bộ voucher thưởng không có dữ liệu", 409);
            var bundled = grant.RewardJson.TrimStart().StartsWith('[');
            var snapshots = bundled ? Read<Dictionary<Guid, VoucherRewardSnapshot>>(grant.VoucherSnapshotJson) : null;
            var now = DateTimeOffset.UtcNow;
            var unitIndex = 0;
            foreach (var reward in rewards)
            {
                var snapshot = bundled ? snapshots![RewardKey(reward)] : Read<VoucherRewardSnapshot>(grant.VoucherSnapshotJson);
                for (var itemIndex = 0; itemIndex < reward.Quantity; itemIndex++, unitIndex++)
                {
                    var index = unitIndex;
                    var existing = await store.Set<Voucher>().SingleOrDefaultAsync(v => v.ReferralRewardGrantId == grant.Id && v.RewardUnitIndex == index, ct);
                    if (existing is not null)
                    {
                        if (existing.RewardOwnerUserId != grant.UserId || existing.RewardTemplateId != (snapshot.IsInline ? (Guid?)null : reward.VoucherId)) throw new BusinessException("Voucher đã cấp không khớp chủ sở hữu hoặc mẫu gốc", 409);
                        continue;
                    }
                    var voucher = new Voucher { Code = "RF" + Guid.NewGuid().ToString("N").ToUpperInvariant(), Description = reward.Name ?? "Voucher", DiscountType = snapshot.DiscountType, DiscountValue = snapshot.DiscountValue, MaxDiscount = snapshot.MaxDiscount, MinOrderAmount = snapshot.MinOrderAmount, MinLevel = snapshot.MinLevel,
                        StartsAt = now, ExpiresAt = now.AddDays(reward.ValidDays), Status = "ACTIVE", PerUserLimit = 1, UsageLimit = 1, RewardOwnerUserId = grant.UserId, ReferralRewardGrantId = grant.Id, RewardUnitIndex = index, RewardTemplateId = snapshot.IsInline ? null : reward.VoucherId };
                    store.Set<Voucher>().Add(voucher); store.Set<UserVoucher>().Add(new() { UserId = grant.UserId, VoucherId = voucher.Id, Status = "AVAILABLE", ClaimedAt = now });
                    await new PlatformWalletService(store).ReserveVoucherAsync(grant.ApprovedByAccountId!.Value, voucher, ct);
                    foreach (var target in snapshot.Targets) store.Set<VoucherTarget>().Add(new() { VoucherId = voucher.Id, BrandId = target.BrandId, ProductId = target.ProductId, CategoryId = target.CategoryId });
                }
            }
            grant.Status = "ISSUED"; grant.Attempts++; grant.Error = null; grant.IssuedAt = now;
            grant.ExpiresAt = rewards.Select(r => r.ValidDays).Distinct().Count() == 1 ? now.AddDays(rewards[0].ValidDays) : null;
            var accountId = await store.Set<User>().Where(u => u.Id == grant.UserId).Select(u => u.AccountId).SingleAsync(ct);
            var period = await Period(grant.PeriodId, ct);
            var title = grant.Type is "RANK" or "ANNUAL_RANK" ? "Bạn đã nhận bộ voucher thưởng hạng" : $"Bạn đã nhận voucher thưởng Top tháng {period.Month[5..]}/{period.Month[..4]}";
            store.Set<Notification>().Add(new() { RecipientAccountId = accountId, Type = "REFERRAL_REWARD", Title = title, Body = $"{unitIndex} voucher đã có trong kho voucher của bạn. Xem giá trị và hạn sử dụng của từng mã.", TargetType = "ReferralRewardGrant", TargetId = grant.Id, CreatedAt = now });
            Audit(null, "ISSUE_REFERRAL_REWARD", grant.Id, new { Quantity = unitIndex, Value = RewardValue(rewards), ExpiresAt = grant.ExpiresAt });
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
