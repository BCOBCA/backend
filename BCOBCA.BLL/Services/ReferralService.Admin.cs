using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class ReferralService
{
    private sealed record VoucherRewardSnapshot(string Description, string DiscountType, decimal DiscountValue, decimal? MaxDiscount, decimal MinOrderAmount, int MinLevel, IReadOnlyList<VoucherTarget> Targets, bool IsInline = false);
    private static Guid RewardKey(ReferralRewardDto reward) => reward.IsInline ? reward.DefinitionId ?? throw new BusinessException("Thiếu định danh cấu hình thưởng", 409) : reward.VoucherId;
    private async Task<(ReferralRewardDto Reward, VoucherRewardSnapshot Snapshot)> HydrateReward(ReferralRewardDto reward, CancellationToken ct)
    {
        if (reward.IsInline)
        {
            static bool Money(decimal value) => value >= 0 && value <= 999999999999m && decimal.Round(value, 2) == value;
            if (string.IsNullOrWhiteSpace(reward.Name) || reward.Name.Length > 1000 || reward.DiscountType is not ("FIXED" or "SHIPPING" or "PERCENT")
                || !Money(reward.DiscountValue) || reward.DiscountValue <= 0 || !Money(reward.MinOrderAmount) || reward.MinLevel is < 1 or > 10
                || reward.DiscountType == "PERCENT" && (reward.DiscountValue > 100 || reward.MaxDiscount is null or <= 0 || !Money(reward.MaxDiscount.Value)))
                throw new BusinessException("Thông tin phần thưởng nhập trực tiếp không hợp lệ.");
            var faceValue = reward.DiscountType == "PERCENT" ? reward.MaxDiscount!.Value : reward.DiscountValue;
            var definition = reward with { VoucherId = Guid.Empty, DefinitionId = Guid.NewGuid(), Name = reward.Name.Trim(), Value = faceValue };
            return (definition, new(definition.Name!, definition.DiscountType!, definition.DiscountValue, definition.MaxDiscount, definition.MinOrderAmount, definition.MinLevel, [], true));
        }
        var voucher = await store.Set<Voucher>().AsNoTracking().SingleOrDefaultAsync(v => v.Id == reward.VoucherId && v.StoreId == null && v.RewardOwnerUserId == null && (v.Status == "ACTIVE" || v.Status == "MEMBER_OFFER" || v.Status == ReferralRewardDefaults.TemplateStatus), ct) ?? throw new BusinessException("Phần thưởng phải là voucher sàn hợp lệ");
        var value = voucher.DiscountType switch { "FIXED" or "SHIPPING" => voucher.DiscountValue, "PERCENT" when voucher.MaxDiscount is > 0 => voucher.MaxDiscount.Value, _ => throw new BusinessException("Voucher thưởng cần giá trị tối đa xác định để bảo đảm ngân sách") };
        if (value <= 0 || value > 999999999999m) throw new BusinessException("Giá trị voucher thưởng không hợp lệ");
        return (reward with { Name = voucher.Description == "" ? voucher.Code : voucher.Description, Value = value, MinOrderAmount = voucher.MinOrderAmount, DiscountType = voucher.DiscountType, DiscountValue = voucher.DiscountValue, MaxDiscount = voucher.MaxDiscount, MinLevel = voucher.MinLevel }, new(voucher.Description, voucher.DiscountType, voucher.DiscountValue, voucher.MaxDiscount, voucher.MinOrderAmount, voucher.MinLevel,
            await store.Set<VoucherTarget>().AsNoTracking().Where(t => t.VoucherId == voucher.Id).ToArrayAsync(ct)));
    }
    private async Task<(ReferralConfigurationDto Config, Dictionary<Guid, VoucherRewardSnapshot> Snapshots)> Hydrate(ReferralConfigurationDto input, CancellationToken ct, string periodType = ReferralProgramRules.LegacyMonthly, bool preserveTerms = false)
    {
        if (!preserveTerms && periodType == ReferralProgramRules.MonthlyTop)
            input = input with { TopRewards = input.TopRewards.Select(t => t with { MinSuccessfulReferrals = 1, Reward = t.Reward with { MinSuccessfulReferrals = 1 } }).ToArray() };
        ReferralProgramRules.Validate(input, periodType);
        var snapshots = new Dictionary<Guid, VoucherRewardSnapshot>(); var ranks = new List<ReferralRankDto>(); var tops = new List<ReferralTopRewardDto>();
        foreach (var rank in input.Ranks.OrderBy(r => r.Rank))
        {
            var reward = rank.Reward;
            if (reward is not null) { var hydrated = await HydrateReward(reward, ct); reward = hydrated.Reward; snapshots[RewardKey(reward)] = hydrated.Snapshot; }
            var bundle = new List<ReferralRewardDto>();
            if (rank.Rewards is not null) foreach (var item in rank.Rewards)
            {
                var hydrated = await HydrateReward(item, ct);
                if (!preserveTerms && periodType == ReferralProgramRules.AnnualRank)
                    hydrated = (hydrated.Reward with { MinOrderAmount = hydrated.Reward.Value * 2 }, hydrated.Snapshot with { MinOrderAmount = hydrated.Reward.Value * 2 });
                bundle.Add(hydrated.Reward); snapshots[RewardKey(hydrated.Reward)] = hydrated.Snapshot;
            }
            ranks.Add(rank with { Reward = reward, Rewards = rank.Rewards is null ? null : bundle });
        }
        foreach (var top in input.TopRewards.OrderBy(t => t.FromPosition))
        {
            var primary = top.Rewards is { Count: > 0 } ? top.Rewards[0] : top.Reward;
            var hydrated = await HydrateReward(primary, ct);
            if (!preserveTerms && periodType == ReferralProgramRules.MonthlyTop) hydrated = (hydrated.Reward with { MinOrderAmount = 0 }, hydrated.Snapshot with { MinOrderAmount = 0 });
            snapshots[RewardKey(hydrated.Reward)] = hydrated.Snapshot;
            var bundle = new List<ReferralRewardDto>();
            if (top.Rewards is not null) foreach (var item in top.Rewards)
            {
                var bundled = await HydrateReward(item, ct); bundle.Add(bundled.Reward); snapshots[RewardKey(bundled.Reward)] = bundled.Snapshot;
            }
            tops.Add(top with { Id = top.Id == Guid.Empty ? Guid.NewGuid() : top.Id, Reward = bundle.Count > 0 ? bundle[0] : hydrated.Reward, Rewards = top.Rewards is null ? null : bundle });
        }
        return (input with { Ranks = ranks, TopRewards = tops }, snapshots);
    }
    public async Task<PageResult<object>> PeriodsAsync(Guid actor, CatalogQuery query, CancellationToken ct, string? periodType = null)
    {
        await RequireAdmin(actor, ct);
        if (periodType is not null) ReferralProgramRules.ValidatePeriodType(periodType);
        var result = await Page(store.Set<ReferralPeriod>().AsNoTracking().Where(p => periodType == null || p.PeriodType == periodType).OrderByDescending(p => p.StartsAt).ThenBy(p => p.PeriodType).ThenBy(p => p.Id), query, ct);
        return new(result.Items.Select(p => { var c = Config(p); return (object)new { p.Id, p.Month, p.PeriodType, p.Status, c.Budget, c.MinOrderAmount, c.MaximumParticipants, p.Revision, p.PublishedAt, p.ClosedAt }; }).ToArray(), result.Page, result.PageSize, result.TotalItems);
    }
    public async Task<Guid> CreatePeriodAsync(Guid actor, string month, CancellationToken ct, string periodType = ReferralProgramRules.LegacyMonthly)
    {
        await RequireAdmin(actor, ct); var range = ReferralProgramRules.Range(month, periodType);
        if (range.End <= DateTimeOffset.UtcNow) throw new BusinessException("Không thể tạo chương trình cho tháng đã kết thúc", 409);
        await using var tx = await store.BeginTransactionAsync(ct);
        var existing = await store.Set<ReferralPeriod>().SingleOrDefaultAsync(p => p.Month == month && p.PeriodType == periodType, ct);
        if (existing is not null) return existing.Id;
        var defaults = periodType == ReferralProgramRules.LegacyMonthly ? await Defaults(ct) : await NewDefaults(periodType, ct);
        await store.SaveChangesAsync(ct);
        if (periodType != ReferralProgramRules.LegacyMonthly) defaults = (await Hydrate(defaults, ct, periodType)).Config;
        var period = new ReferralPeriod { Month = month, PeriodType = periodType, StartsAt = range.Start, EndsAt = range.End, ConfigurationJson = Write(defaults) };
        store.Set<ReferralPeriod>().Add(period); Audit(actor, "CREATE_REFERRAL_PERIOD", period.Id, new { month });
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct); return period.Id;
    }
    public async Task<object> PeriodDetailAsync(Guid actor, Guid id, CancellationToken ct)
    {
        await RequireAdmin(actor, ct); var p = await Period(id, ct); var cfg = Config(p); var program = await Program(p, ct);
        var grants = await store.Set<ReferralRewardGrant>().AsNoTracking().Where(g => g.PeriodId == id).ToArrayAsync(ct);
        var entries = await Entries(p, ct);
        decimal EntryRankValue(ReferralEntryDto entry) => entry.RankRewards is not null ? RewardValue(entry.RankRewards) : entry.RankReward?.Value * entry.RankReward?.Quantity ?? 0;
        var expected = p.Status == "CLOSED" ? grants.Sum(g => RewardValue(GrantRewards(g))) : entries.Sum(e => EntryRankValue(e) + (e.TopRewards is { Count: > 0 } items ? RewardValue(items) : e.TopReward?.Value * e.TopReward?.Quantity ?? 0));
        var vouchers = await store.Set<Voucher>().AsNoTracking().Where(v => v.ReferralRewardGrantId != null && store.Set<ReferralRewardGrant>().Any(g => g.Id == v.ReferralRewardGrantId && g.PeriodId == id)).ToArrayAsync(ct);
        var voucherIds = vouchers.Select(v => v.Id).ToArray(); var now = DateTimeOffset.UtcNow;
        var used = await store.Set<VoucherUsage>().Where(u => voucherIds.Contains(u.VoucherId) && u.Status == "APPLIED").SumAsync(u => (decimal?)u.DiscountAmount, ct) ?? 0;
        var usedIds = await store.Set<VoucherUsage>().Where(u => voucherIds.Contains(u.VoucherId) && u.Status == "APPLIED").Select(u => u.VoucherId).Distinct().ToArrayAsync(ct);
        decimal Face(Voucher v) => v.DiscountType == "PERCENT" ? v.MaxDiscount ?? 0 : v.DiscountValue;
        var totalReferrals = await store.Set<AffiliateReferral>().CountAsync(ct);
        var pendingReferrals = await store.Set<AffiliateReferral>().CountAsync(r => r.Status == "PENDING", ct);
        var uniqueReferrers = await store.Set<AffiliateReferral>().Select(r => r.ReferrerUserId).Distinct().CountAsync(ct);
        var rankCounts = cfg.Ranks.Select(rank => new { rank.Rank, rank.Name, Count = entries.Count(e => e.Rank == rank.Rank) }).ToArray();
        return new { program.Id, program.Month, program.PeriodType, program.LeaderboardLimit, program.ParentAnnualId, program.Status, program.StartsAt, program.EndsAt, program.MinOrderAmount, program.Budget, program.MaximumParticipants, program.ParticipantCount, program.Ranks, program.TopRewards, program.PublishedAt, program.Revision,
            Stats = new { TotalReferrals = totalReferrals, QualifiedReferrals = entries.Sum(e => e.SuccessfulReferrals), PendingReferrals = pendingReferrals, UniqueReferrers = uniqueReferrers, RankCounts = rankCounts,
                RankBudget = p.PeriodType == ReferralProgramRules.AnnualRank ? entries.Sum(EntryRankValue) : cfg.MaximumParticipants * cfg.Ranks.Select(r => ReferralProgramRules.RewardItems(r).Sum(item => item.Value * item.Quantity)).DefaultIfEmpty().Max(),
                TopBudget = cfg.TopRewards.Sum(t => (t.ToPosition - t.FromPosition + 1) * RewardValue(ReferralProgramRules.RewardItems(t))), ExpectedVoucherValue = expected, IssuedValue = vouchers.Sum(Face), UsedValue = used,
                UnusedValue = vouchers.Where(v => v.Status == "ACTIVE" && v.ExpiresAt > now && !usedIds.Contains(v.Id)).Sum(Face), RevokedValue = vouchers.Where(v => v.Status == "REVOKED").Sum(Face),
                ExpiredValue = vouchers.Where(v => v.ExpiresAt <= now && !usedIds.Contains(v.Id)).Sum(Face) } };
    }
    public async Task ConfigureAsync(Guid actor, Guid id, ReferralConfigurationRequest input, CancellationToken ct)
    {
        await RequireAdmin(actor, ct); await using var tx = await store.BeginTransactionAsync(ct);
        var p = await Period(id, ct);
        if (p.Status != "DRAFT" || p.Revision != input.ExpectedRevision) throw new BusinessException("Chỉ sửa bản nháp chưa thay đổi. Vui lòng tải lại", 409);
        var previous = Config(p);
        var requested = new ReferralConfigurationDto(0, input.Budget, input.MaximumParticipants, input.Ranks, input.TopRewards);
        if (p.PeriodType == ReferralProgramRules.MonthlyTop)
        {
            var parent = await AnnualParent(p, false, ct); p.ParentAnnualId = parent.Id;
            requested = requested with { MinOrderAmount = Config(parent).MinOrderAmount };
        }
        var hydrated = await Hydrate(requested, ct, p.PeriodType);
        p.ConfigurationJson = Write(hydrated.Config); p.VoucherSnapshotsJson = Write(hydrated.Snapshots); p.Revision++;
        Audit(actor, "CONFIGURE_REFERRAL_PERIOD", id, new { p.Revision, Previous = previous, Current = hydrated.Config });
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
    public async Task PublishAsync(Guid actor, Guid id, CancellationToken ct)
    {
        await RequireAdmin(actor, ct); await using var tx = await store.BeginTransactionAsync(ct);
        var p = await Period(id, ct); if (p.Status == "PUBLISHED") return;
        if (p.Status != "DRAFT" || p.EndsAt <= DateTimeOffset.UtcNow) throw new BusinessException("Kỳ không thể công bố", 409);
        var requested = Config(p);
        if (p.PeriodType == ReferralProgramRules.MonthlyTop)
        {
            var parent = await AnnualParent(p, true, ct); p.ParentAnnualId = parent.Id;
            requested = requested with { MinOrderAmount = Config(parent).MinOrderAmount };
        }
        ReferralProgramRules.Validate(requested, p.PeriodType, true);
        var hydrated = await Hydrate(requested, ct, p.PeriodType);
        if (!hydrated.Config.Ranks.Any(r => ReferralProgramRules.RewardItems(r).Count != 0) && hydrated.Config.TopRewards.Count == 0) throw new BusinessException("Cần cấu hình phần thưởng trước khi công bố", 409);
        if (p.PeriodType != ReferralProgramRules.AnnualRank && ReferralProgramRules.MaximumLiability(hydrated.Config) > hydrated.Config.Budget) throw new BusinessException("Ngân sách chưa đủ bảo đảm thưởng hạng và Top đã cam kết", 409);
        p.ConfigurationJson = Write(hydrated.Config); p.VoucherSnapshotsJson = Write(hydrated.Snapshots); p.Status = "PUBLISHED"; p.PublishedAt = DateTimeOffset.UtcNow; p.Revision++;
        Audit(actor, "PUBLISH_REFERRAL_PERIOD", id, new { p.Revision, BudgetMode = p.PeriodType == ReferralProgramRules.AnnualRank ? "FORECAST" : "GUARANTEED_MAXIMUM", MaximumLiability = p.PeriodType == ReferralProgramRules.AnnualRank ? (decimal?)null : ReferralProgramRules.MaximumLiability(hydrated.Config), Configuration = hydrated.Config });
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
    public async Task<ReferralLeaderboardDto> ResultsAsync(Guid actor, Guid id, CatalogQuery query, CancellationToken ct)
    {
        await RequireAdmin(actor, ct); return await LeaderboardPage(await Period(id, ct), null, query, ct);
    }
    public async Task<PageResult<object>> AdminReferralsAsync(Guid actor, Guid? periodId, CatalogQuery query, CancellationToken ct)
    {
        await RequireAdmin(actor, ct);
        var selectedPeriod = periodId is { } selectedId ? await Period(selectedId, ct) : null;
        var referrals = store.Set<AffiliateReferral>().AsNoTracking();
        if (selectedPeriod is not null)
            referrals = selectedPeriod.PeriodType == ReferralProgramRules.MonthlyTop
                ? referrals.Where(r => r.QualifiedPeriodId == selectedPeriod.ParentAnnualId && r.QualifiedAt != null
                    && selectedPeriod.StartsAt <= r.QualifiedAt && r.QualifiedAt < selectedPeriod.EndsAt)
                : referrals.Where(r => r.QualifiedPeriodId == selectedPeriod.Id);
        var source = from r in referrals join u in store.Set<User>() on r.ReferredUserId equals u.Id join owner in store.Set<User>() on r.ReferrerUserId equals owner.Id
            join period in store.Set<ReferralPeriod>() on r.QualifiedPeriodId equals period.Id into periods from p in periods.DefaultIfEmpty()
            where query.Status == null || r.Status == query.Status orderby r.CreatedAt descending, r.Id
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
        const string reviewError = "Kiểm tra điều chỉnh kết quả; xem lý do trong lịch sử xử lý lượt giới thiệu.";
        var affectedPeriods = await store.Set<ReferralPeriod>().Where(p => p.Status == "CLOSED"
            && (p.PeriodType == "LEGACY_MONTHLY" && p.Id == r.QualifiedPeriodId
                || r.QualifiedAt != null && r.QualifiedPeriodId != null && (p.PeriodType == "ANNUAL_RANK" && p.Id == r.QualifiedPeriodId
                    || p.PeriodType == "MONTHLY_TOP" && p.ParentAnnualId == r.QualifiedPeriodId)
                    && p.StartsAt <= r.QualifiedAt && r.QualifiedAt < p.EndsAt)).ToArrayAsync(ct);
        foreach (var period in affectedPeriods)
        {
            var blockers = store.Set<AffiliateReferral>().Where(other => other.Id != r.Id && other.ReferrerUserId == r.ReferrerUserId && (other.Status == "HELD" || other.Status == "INVALID"));
            blockers = period.PeriodType == "LEGACY_MONTHLY" ? blockers.Where(other => other.QualifiedPeriodId == period.Id)
                : blockers.Where(other => other.QualifiedPeriodId == (period.PeriodType == "MONTHLY_TOP" ? period.ParentAnnualId : period.Id)
                    && other.QualifiedAt != null && period.StartsAt <= other.QualifiedAt && other.QualifiedAt < period.EndsAt);
            var restoring = input.Status == "QUALIFIED" && !await blockers.AnyAsync(ct);
            var grants = await store.Set<ReferralRewardGrant>().Where(g => g.PeriodId == period.Id && g.UserId == r.ReferrerUserId && g.Status != "REVOKED").ToArrayAsync(ct);
            foreach (var grant in grants)
            {
                var restoreVouchers = false;
                var legacyHold = false;
                if (restoring)
                {
                    // Restore only a hold established by this workflow, preserving manual states/errors.
                    if (grant.Status == "REVIEW_REQUIRED" && grant.Error == reviewError)
                    {
                        var hold = await store.Set<AuditLog>().Where(a => a.EntityId == grant.Id && a.Action == "HOLD_REFERRAL_REWARD").OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id).FirstOrDefaultAsync(ct);
                        var original = hold?.Details is { } details ? Read<ReferralGrantHoldSnapshot>(details) : null;
                        if (original is not null && original.PreviousStatus is not (null or "" or "REVIEW_REQUIRED")) { grant.Status = original.PreviousStatus; grant.Error = original.PreviousError; }
                        else { grant.Status = grant.IssuedAt != null ? "ISSUED" : grant.Attempts >= 3 ? "FAILED" : "PENDING"; grant.Error = null; legacyHold = hold is null; }
                        restoreVouchers = true;
                        Audit(actor, "RESTORE_REFERRAL_REWARD", grant.Id, new { ReferralId = r.Id, grant.PeriodId, grant.Status });
                    }
                }
                else if (grant.Status != "REVIEW_REQUIRED")
                {
                    Audit(actor, "HOLD_REFERRAL_REWARD", grant.Id, new ReferralGrantHoldSnapshot(grant.Status, grant.Error));
                    grant.Status = "REVIEW_REQUIRED"; grant.Error = reviewError;
                }
                foreach (var voucher in await store.Set<Voucher>().Where(v => v.ReferralRewardGrantId == grant.Id).ToArrayAsync(ct))
                {
                    if (restoreVouchers && voucher.Status == "REFERRAL_HOLD")
                    {
                        var hold = await store.Set<AuditLog>().Where(a => a.EntityId == voucher.Id && a.Action == "HOLD_REFERRAL_VOUCHER").OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id).FirstOrDefaultAsync(ct);
                        var original = hold?.Details is { } details ? Read<ReferralVoucherHoldSnapshot>(details) : null;
                        if (original is not null && original.PreviousStatus == "ACTIVE" && voucher.DisabledAt == original.HeldAt && voucher.DisabledByAccountId == original.HeldBy && voucher.DisabledReason == original.HeldReason)
                        { voucher.Status = original.PreviousStatus; voucher.DisabledAt = original.PreviousDisabledAt; voucher.DisabledByAccountId = original.PreviousDisabledByAccountId; voucher.DisabledReason = original.PreviousDisabledReason; }
                        else if (legacyHold && hold is null) { voucher.Status = "ACTIVE"; voucher.DisabledAt = null; voucher.DisabledByAccountId = null; voucher.DisabledReason = null; }
                    }
                    else if (!restoring && voucher.Status == "ACTIVE")
                    {
                        var heldAt = DateTimeOffset.FromUnixTimeMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                        Audit(actor, "HOLD_REFERRAL_VOUCHER", voucher.Id, new ReferralVoucherHoldSnapshot(voucher.Status, voucher.DisabledAt, voucher.DisabledByAccountId, voucher.DisabledReason, heldAt, actor, r.ReviewReason));
                        voucher.Status = "REFERRAL_HOLD"; voucher.DisabledAt = heldAt; voucher.DisabledByAccountId = actor; voucher.DisabledReason = r.ReviewReason;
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
        if (grant.ApprovedAt == null || grant.ApprovedByAccountId == null) throw new BusinessException("C?n qu?n tr? vi?n duy?t trao th??ng tr??c khi th? l?i", 409);
        if (grant.Status != "FAILED") throw new BusinessException("Chỉ thử lại nhóm thưởng bị lỗi", 409);
        grant.Status = "PENDING"; grant.Error = null; Audit(actor, "RETRY_REFERRAL_REWARD", id, new { grant.Attempts });
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
}
