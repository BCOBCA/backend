using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class ReferralService
{
    private sealed record VoucherRewardSnapshot(string Description, string DiscountType, decimal DiscountValue, decimal? MaxDiscount, decimal MinOrderAmount, int MinLevel, IReadOnlyList<VoucherTarget> Targets);
    private async Task<(ReferralRewardDto Reward, VoucherRewardSnapshot Snapshot)> HydrateReward(ReferralRewardDto reward, CancellationToken ct)
    {
        var voucher = await store.Set<Voucher>().AsNoTracking().SingleOrDefaultAsync(v => v.Id == reward.VoucherId && v.StoreId == null && v.RewardOwnerUserId == null && (v.Status == "ACTIVE" || v.Status == "MEMBER_OFFER"), ct) ?? throw new BusinessException("Phần thưởng phải là voucher sàn hợp lệ");
        var value = voucher.DiscountType switch { "FIXED" or "SHIPPING" => voucher.DiscountValue, "PERCENT" when voucher.MaxDiscount is > 0 => voucher.MaxDiscount.Value, _ => throw new BusinessException("Voucher thưởng cần giá trị tối đa xác định để bảo đảm ngân sách") };
        if (value <= 0 || value > 999999999999m) throw new BusinessException("Giá trị voucher thưởng không hợp lệ");
        return (reward with { Name = voucher.Description == "" ? voucher.Code : voucher.Description, Value = value, MinOrderAmount = voucher.MinOrderAmount, DiscountType = voucher.DiscountType, DiscountValue = voucher.DiscountValue, MaxDiscount = voucher.MaxDiscount, MinLevel = voucher.MinLevel }, new(voucher.Description, voucher.DiscountType, voucher.DiscountValue, voucher.MaxDiscount, voucher.MinOrderAmount, voucher.MinLevel,
            await store.Set<VoucherTarget>().AsNoTracking().Where(t => t.VoucherId == voucher.Id).ToArrayAsync(ct)));
    }
    private async Task<(ReferralConfigurationDto Config, Dictionary<Guid, VoucherRewardSnapshot> Snapshots)> Hydrate(ReferralConfigurationDto input, CancellationToken ct)
    {
        ReferralProgramRules.Validate(input);
        var snapshots = new Dictionary<Guid, VoucherRewardSnapshot>(); var ranks = new List<ReferralRankDto>(); var tops = new List<ReferralTopRewardDto>();
        foreach (var rank in input.Ranks.OrderBy(r => r.Rank))
        {
            var reward = rank.Reward;
            if (reward is not null) { var hydrated = await HydrateReward(reward, ct); reward = hydrated.Reward; snapshots[reward.VoucherId] = hydrated.Snapshot; }
            ranks.Add(rank with { Reward = reward });
        }
        foreach (var top in input.TopRewards.OrderBy(t => t.FromPosition))
        {
            var hydrated = await HydrateReward(top.Reward, ct); snapshots[hydrated.Reward.VoucherId] = hydrated.Snapshot;
            tops.Add(top with { Id = top.Id == Guid.Empty ? Guid.NewGuid() : top.Id, Reward = hydrated.Reward });
        }
        return (input with { Ranks = ranks, TopRewards = tops }, snapshots);
    }
    public async Task<PageResult<object>> PeriodsAsync(Guid actor, CatalogQuery query, CancellationToken ct)
    {
        await RequireAdmin(actor, ct);
        var result = await Page(store.Set<ReferralPeriod>().AsNoTracking().OrderByDescending(p => p.Month), query, ct);
        return new(result.Items.Select(p => { var c = Config(p); return (object)new { p.Id, p.Month, p.Status, c.Budget, c.MinOrderAmount, c.MaximumParticipants, p.Revision, p.PublishedAt, p.ClosedAt }; }).ToArray(), result.Page, result.PageSize, result.TotalItems);
    }
    public async Task<Guid> CreatePeriodAsync(Guid actor, string month, CancellationToken ct)
    {
        await RequireAdmin(actor, ct); var range = ReferralProgramRules.Range(month);
        if (range.End <= DateTimeOffset.UtcNow) throw new BusinessException("Không thể tạo chương trình cho tháng đã kết thúc", 409);
        await using var tx = await store.BeginTransactionAsync(ct);
        var existing = await store.Set<ReferralPeriod>().SingleOrDefaultAsync(p => p.Month == month, ct);
        if (existing is not null) return existing.Id;
        var period = new ReferralPeriod { Month = month, StartsAt = range.Start, EndsAt = range.End, ConfigurationJson = Write(await Defaults(ct)) };
        store.Set<ReferralPeriod>().Add(period); Audit(actor, "CREATE_REFERRAL_PERIOD", period.Id, new { month });
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct); return period.Id;
    }
    public async Task<object> PeriodDetailAsync(Guid actor, Guid id, CancellationToken ct)
    {
        await RequireAdmin(actor, ct); var p = await Period(id, ct); var cfg = Config(p); var program = await Program(p, ct);
        var grants = await store.Set<ReferralRewardGrant>().AsNoTracking().Where(g => g.PeriodId == id).ToArrayAsync(ct);
        var expected = grants.Sum(g => { var r = Read<ReferralRewardDto>(g.RewardJson); return r.Value * r.Quantity; });
        if (p.Status != "CLOSED") expected = (await Entries(p, ct)).Sum(e => { var rewards = ReferralProgramRules.Rewards(cfg, e.SuccessfulReferrals, e.Position); return (rewards.Rank?.Value * rewards.Rank?.Quantity ?? 0) + (rewards.Top?.Value * rewards.Top?.Quantity ?? 0); });
        var vouchers = await store.Set<Voucher>().AsNoTracking().Where(v => v.ReferralRewardGrantId != null && store.Set<ReferralRewardGrant>().Any(g => g.Id == v.ReferralRewardGrantId && g.PeriodId == id)).ToArrayAsync(ct);
        var voucherIds = vouchers.Select(v => v.Id).ToArray(); var now = DateTimeOffset.UtcNow;
        var used = await store.Set<VoucherUsage>().Where(u => voucherIds.Contains(u.VoucherId) && u.Status == "APPLIED").SumAsync(u => (decimal?)u.DiscountAmount, ct) ?? 0;
        var usedIds = await store.Set<VoucherUsage>().Where(u => voucherIds.Contains(u.VoucherId) && u.Status == "APPLIED").Select(u => u.VoucherId).Distinct().ToArrayAsync(ct);
        decimal Face(Voucher v) => v.DiscountType == "PERCENT" ? v.MaxDiscount ?? 0 : v.DiscountValue;
        return new { program.Id, program.Month, program.Status, program.StartsAt, program.EndsAt, program.MinOrderAmount, program.Budget, program.MaximumParticipants, program.ParticipantCount, program.Ranks, program.TopRewards, program.PublishedAt, program.Revision,
            Stats = new { RankBudget = cfg.MaximumParticipants * cfg.Ranks.Select(r => r.Reward is null ? 0 : r.Reward.Value * r.Reward.Quantity).DefaultIfEmpty().Max(), TopBudget = cfg.TopRewards.Sum(t => (t.ToPosition - t.FromPosition + 1) * t.Reward.Value * t.Reward.Quantity), ExpectedVoucherValue = expected, IssuedValue = vouchers.Sum(Face), UsedValue = used, ExpiredValue = vouchers.Where(v => v.ExpiresAt <= now && !usedIds.Contains(v.Id)).Sum(Face) } };
    }
    public async Task ConfigureAsync(Guid actor, Guid id, ReferralConfigurationRequest input, CancellationToken ct)
    {
        await RequireAdmin(actor, ct); await using var tx = await store.BeginTransactionAsync(ct);
        var p = await Period(id, ct);
        if (p.Status != "DRAFT" || p.Revision != input.ExpectedRevision) throw new BusinessException("Chỉ sửa bản nháp chưa thay đổi. Vui lòng tải lại", 409);
        var previous = Config(p);
        var hydrated = await Hydrate(new(input.MinOrderAmount, input.Budget, input.MaximumParticipants, input.Ranks, input.TopRewards), ct);
        p.ConfigurationJson = Write(hydrated.Config); p.VoucherSnapshotsJson = Write(hydrated.Snapshots); p.Revision++;
        Audit(actor, "CONFIGURE_REFERRAL_PERIOD", id, new { p.Revision, Previous = previous, Current = hydrated.Config });
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
    public async Task PublishAsync(Guid actor, Guid id, CancellationToken ct)
    {
        await RequireAdmin(actor, ct); await using var tx = await store.BeginTransactionAsync(ct);
        var p = await Period(id, ct); if (p.Status == "PUBLISHED") return;
        if (p.Status != "DRAFT" || p.EndsAt <= DateTimeOffset.UtcNow) throw new BusinessException("Kỳ không thể công bố", 409);
        var hydrated = await Hydrate(Config(p), ct);
        if (!hydrated.Config.Ranks.Any(r => r.Reward != null) && hydrated.Config.TopRewards.Count == 0) throw new BusinessException("Cần cấu hình phần thưởng trước khi công bố", 409);
        if (ReferralProgramRules.MaximumLiability(hydrated.Config) > hydrated.Config.Budget) throw new BusinessException("Ngân sách chưa đủ bảo đảm thưởng hạng và Top đã cam kết", 409);
        p.ConfigurationJson = Write(hydrated.Config); p.VoucherSnapshotsJson = Write(hydrated.Snapshots); p.Status = "PUBLISHED"; p.PublishedAt = DateTimeOffset.UtcNow; p.Revision++;
        Audit(actor, "PUBLISH_REFERRAL_PERIOD", id, new { p.Revision, MaximumLiability = ReferralProgramRules.MaximumLiability(hydrated.Config), Configuration = hydrated.Config });
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
    public async Task<ReferralLeaderboardDto> ResultsAsync(Guid actor, Guid id, CatalogQuery query, CancellationToken ct)
    {
        await RequireAdmin(actor, ct); return await LeaderboardPage(await Period(id, ct), null, query, ct);
    }
    public async Task<PageResult<object>> AdminReferralsAsync(Guid actor, Guid? periodId, CatalogQuery query, CancellationToken ct)
    {
        await RequireAdmin(actor, ct);
        var source = from r in store.Set<AffiliateReferral>().AsNoTracking() join u in store.Set<User>() on r.ReferredUserId equals u.Id join owner in store.Set<User>() on r.ReferrerUserId equals owner.Id
            join period in store.Set<ReferralPeriod>() on r.QualifiedPeriodId equals period.Id into periods from p in periods.DefaultIfEmpty()
            where (periodId == null || r.QualifiedPeriodId == periodId) && (query.Status == null || r.Status == query.Status) orderby r.CreatedAt descending, r.Id
            select new { r.Id, DisplayName = u.Nickname == "" ? "Thành viên " + u.ReferralCode : u.Nickname, ReferrerName = owner.Nickname == "" ? "Thành viên " + owner.ReferralCode : owner.Nickname, r.Status, r.CreatedAt, r.QualifiedAt, Month = p == null ? null : p.Month, Reason = r.ReviewReason };
        var result = await Page(source, query, ct);
        return new(result.Items.Cast<object>().ToArray(), result.Page, result.PageSize, result.TotalItems);
    }
    public async Task ReviewAsync(Guid actor, Guid id, ReferralReviewRequest input, CancellationToken ct)
    {
        await RequireAdmin(actor, ct);
        if (input.Status is not ("INVALID" or "HELD" or "PENDING" or "QUALIFIED") || string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 1000) throw new BusinessException("Trạng thái và lý do xử lý không hợp lệ");
        await using var tx = await store.BeginTransactionAsync(ct);
        var r = await store.Set<AffiliateReferral>().SingleOrDefaultAsync(r => r.Id == id, ct) ?? throw new BusinessException("Không tìm thấy lượt giới thiệu", 404);
        if (input.Status == "PENDING" && r.QualifiedAt != null) throw new BusinessException("Lượt đã đủ điều kiện không được ghi nhận lại", 409);
        if (input.Status == "QUALIFIED" && r.QualifiedAt == null) throw new BusinessException("Chỉ khôi phục lượt đã có bằng chứng đủ điều kiện", 409);
        var previous = r.Status; r.Status = input.Status; r.ReviewReason = input.Reason.Trim(); r.ReviewedAt = DateTimeOffset.UtcNow;
        if (r.QualifiedPeriodId is { } periodId)
        {
            var p = await Period(periodId, ct);
            if (p.Status == "CLOSED")
            {
                // Preserve original results. Freeze/revoke unspent reward entitlements pending manual review;
                // no automatic cross-program wallet debit for a spent referral voucher.
                var grants = await store.Set<ReferralRewardGrant>().Where(g => g.PeriodId == periodId && g.UserId == r.ReferrerUserId && g.Status != "REVOKED").ToArrayAsync(ct);
                foreach (var grant in grants)
                {
                    var restoring = input.Status == "QUALIFIED" && !await store.Set<AffiliateReferral>().AnyAsync(other => other.Id != r.Id && other.ReferrerUserId == r.ReferrerUserId && other.QualifiedPeriodId == periodId && (other.Status == "HELD" || other.Status == "INVALID"), ct);
                    grant.Status = restoring ? grant.IssuedAt != null ? "ISSUED" : grant.Attempts >= 3 ? "FAILED" : "PENDING" : "REVIEW_REQUIRED";
                    grant.Error = restoring ? null : "Kiểm tra điều chỉnh kết quả; xem lý do trong lịch sử xử lý lượt giới thiệu.";
                    foreach (var voucher in await store.Set<Voucher>().Where(v => v.ReferralRewardGrantId == grant.Id).ToArrayAsync(ct))
                    {
                        if (restoring && voucher.Status == "REFERRAL_HOLD") { voucher.Status = "ACTIVE"; voucher.DisabledAt = null; voucher.DisabledByAccountId = null; voucher.DisabledReason = null; }
                        else if (!restoring && voucher.Status == "ACTIVE") { voucher.Status = "REFERRAL_HOLD"; voucher.DisabledAt = DateTimeOffset.UtcNow; voucher.DisabledByAccountId = actor; voucher.DisabledReason = r.ReviewReason; }
                    }
                }
            }
        }
        Audit(actor, "REVIEW_REFERRAL", id, new { PreviousStatus = previous, input.Status, r.ReviewReason });
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
    public async Task RetryGrantAsync(Guid actor, Guid id, CancellationToken ct)
    {
        await RequireAdmin(actor, ct); await using var tx = await store.BeginTransactionAsync(ct);
        var grant = await store.Set<ReferralRewardGrant>().SingleOrDefaultAsync(g => g.Id == id, ct) ?? throw new BusinessException("Không tìm thấy nhóm thưởng", 404);
        if (grant.Status == "ISSUED") return;
        if (grant.Status != "FAILED") throw new BusinessException("Chỉ thử lại nhóm thưởng bị lỗi", 409);
        grant.Status = "PENDING"; grant.Error = null; Audit(actor, "RETRY_REFERRAL_REWARD", id, new { grant.Attempts });
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
}
