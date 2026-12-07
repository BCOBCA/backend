using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class ReferralService
{
    private sealed record ReferralGrantHoldSnapshot(string PreviousStatus, string? PreviousError);
    private sealed record ReferralVoucherHoldSnapshot(string PreviousStatus, DateTimeOffset? PreviousDisabledAt, Guid? PreviousDisabledByAccountId,
        string? PreviousDisabledReason, DateTimeOffset HeldAt, Guid HeldBy, string HeldReason);
    public async Task<ReferralHistorySummaryDto> HistorySummaryAsync(Guid userId, CancellationToken ct)
    {
        var counts = await store.Set<AffiliateReferral>().AsNoTracking().Where(r => r.ReferrerUserId == userId)
            .GroupBy(r => r.Status).Select(g => new { Status = g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Status, x => x.Count, ct);
        return new(counts.Values.Sum(), counts.GetValueOrDefault("PENDING"), counts.GetValueOrDefault("QUALIFIED"), counts.GetValueOrDefault("INVALID"), counts.GetValueOrDefault("HELD"));
    }

    private static ReferralGrantDto GrantDto(ReferralRewardGrant grant, string month, string displayName, bool admin, ReferralResult? snapshot, IReadOnlyList<ReferralVoucherUnitDto> units, string? periodType = null)
    {
        var rewards = GrantRewards(grant);
        var reward = rewards.Count == 1 ? rewards[0] : null;
        var bundle = grant.RewardJson.TrimStart().StartsWith('[');
        var entry = snapshot is null ? null : Read<ReferralEntryDto>(snapshot.SnapshotJson);
        return new(grant.Id, month, grant.Type, grant.Status, bundle ? "Bộ voucher thưởng hạng" : reward?.Name ?? "Voucher", reward?.Value ?? 0,
            rewards.Sum(r => r.Quantity), grant.ExpiresAt, reward?.VoucherId ?? grant.VoucherTemplateId ?? Guid.Empty,
            grant.UserId, admin ? grant.Error : null, grant.Attempts, displayName, entry?.Rank, snapshot?.Position, snapshot?.SuccessfulReferrals, units,
            periodType ?? (grant.Type switch { "ANNUAL_RANK" => "ANNUAL_RANK", "MONTHLY_TOP" => "MONTHLY_TOP", _ => "LEGACY_MONTHLY" }),
            rewards, rewards.Sum(r => r.Value * r.Quantity), grant.IssuedAt, ApprovedAt: grant.ApprovedAt, ApprovedByAccountId: admin ? grant.ApprovedByAccountId : null);
    }

    private async Task<Dictionary<Guid, IReadOnlyList<ReferralVoucherUnitDto>>> RewardVoucherUnits(IReadOnlyList<ReferralRewardGrant> grants, CancellationToken ct, Guid[]? selectedVoucherIds = null)
    {
        var ids = grants.Select(g => g.Id).ToArray();
        if (ids.Length == 0) return [];
        // Tie both voucher ownership and claim/usage ownership to the grant owner, never to a caller-supplied user identifier.
        var vouchers = await (from voucher in store.Set<Voucher>().AsNoTracking()
            join grant in store.Set<ReferralRewardGrant>() on voucher.ReferralRewardGrantId equals grant.Id
            where ids.Contains(grant.Id) && voucher.RewardOwnerUserId == grant.UserId && (selectedVoucherIds == null || selectedVoucherIds.Contains(voucher.Id))
            select new { Voucher = voucher, grant.UserId }).ToArrayAsync(ct);
        var voucherIds = vouchers.Select(v => v.Voucher.Id).ToArray();
        var claims = await store.Set<UserVoucher>().AsNoTracking().Where(v => voucherIds.Contains(v.VoucherId)).ToArrayAsync(ct);
        var usages = await store.Set<VoucherUsage>().AsNoTracking().Where(v => voucherIds.Contains(v.VoucherId) && v.Status == "APPLIED").ToArrayAsync(ct);
        var now = DateTimeOffset.UtcNow;
        return vouchers.GroupBy(v => v.Voucher.ReferralRewardGrantId!.Value).ToDictionary(g => g.Key, g => (IReadOnlyList<ReferralVoucherUnitDto>)g.OrderBy(v => v.Voucher.RewardUnitIndex).ThenBy(v => v.Voucher.Id).Select(row =>
        {
            var voucher = row.Voucher; var grant = grants.Single(g => g.Id == voucher.ReferralRewardGrantId);
            var claim = claims.FirstOrDefault(c => c.VoucherId == voucher.Id && c.UserId == row.UserId);
            var applied = usages.Where(u => u.VoucherId == voucher.Id && u.UserId == row.UserId).OrderByDescending(u => u.CreatedAt).FirstOrDefault();
            var used = applied is not null || claim?.Status == "USED";
            var status = used ? "USED"
                : grant.Status == "REVOKED" || voucher.Status == "REVOKED" || claim?.Status == "REVOKED" ? "REVOKED"
                : grant.Status == "REVIEW_REQUIRED" || voucher.Status == "REFERRAL_HOLD" || claim?.Status == "HELD" ? "HELD"
                : voucher.ExpiresAt <= now ? "EXPIRED"
                : voucher.Status != "ACTIVE" || claim is null || claim.Status != "AVAILABLE" ? "UNAVAILABLE"
                : voucher.StartsAt > now ? "UPCOMING" : "AVAILABLE";
            var reward = GrantRewards(grant).FirstOrDefault(r => r.VoucherId == (voucher.RewardTemplateId ?? grant.VoucherTemplateId));
            var value = voucher.DiscountType is "FIXED" or "SHIPPING" ? voucher.DiscountValue : voucher.MaxDiscount ?? reward?.Value ?? 0;
            return new ReferralVoucherUnitDto(voucher.Id, voucher.Code, status, voucher.ExpiresAt, used ? claim?.UsedAt ?? applied?.CreatedAt : null,
                value, voucher.DiscountType, voucher.DiscountValue, voucher.MaxDiscount, voucher.MinOrderAmount);
        }).ToArray());
    }

    public async Task<PageResult<ReferralReceivedVoucherDto>> ReceivedVouchersAsync(Guid userId, CatalogQuery query, CancellationToken ct, string periodType = ReferralProgramRules.MonthlyTop)
    {
        ReferralProgramRules.ValidatePeriodType(periodType);
        var source = from voucher in store.Set<Voucher>().AsNoTracking()
            join grant in store.Set<ReferralRewardGrant>() on voucher.ReferralRewardGrantId equals grant.Id
            join period in store.Set<ReferralPeriod>() on grant.PeriodId equals period.Id
            join result in store.Set<ReferralResult>() on grant.ResultId equals result.Id
            where voucher.RewardOwnerUserId == userId && grant.UserId == userId && result.UserId == userId
                && result.PeriodId == period.Id && period.Status == "CLOSED" && period.PeriodType == periodType && grant.IssuedAt != null
            orderby grant.IssuedAt descending, voucher.Id
            select new { Voucher = voucher, Grant = grant, Period = period, Result = result };
        var page = await Page(source, query, ct);
        var grants = page.Items.Select(row => row.Grant).DistinctBy(g => g.Id).ToArray();
        var units = await RewardVoucherUnits(grants, ct, page.Items.Select(row => row.Voucher.Id).ToArray());
        return new(page.Items.Select(row => new ReferralReceivedVoucherDto(row.Grant.IssuedAt!.Value, row.Period.Month, row.Period.PeriodType,
            row.Grant.Type, row.Result.Position, Read<ReferralEntryDto>(row.Result.SnapshotJson).RankName, row.Voucher.Description,
            units[row.Grant.Id].Single(v => v.Id == row.Voucher.Id))).ToArray(), page.Page, page.PageSize, page.TotalItems);
    }

    public async Task<PageResult<ReferralRewardMonthDto>> RewardHistoryAsync(Guid userId, CatalogQuery query, CancellationToken ct)
    {
        var source = from result in store.Set<ReferralResult>().AsNoTracking() join period in store.Set<ReferralPeriod>() on result.PeriodId equals period.Id
            where result.UserId == userId && period.Status == "CLOSED"
            orderby period.EndsAt descending, period.Month descending, period.PeriodType, period.Id select new { Result = result, Period = period };
        var page = await Page(source, query, ct);
        var periodIds = page.Items.Select(x => x.Period.Id).ToArray();
        var grants = await store.Set<ReferralRewardGrant>().AsNoTracking().Where(g => g.UserId == userId && periodIds.Contains(g.PeriodId)).OrderBy(g => g.Type).ThenBy(g => g.Id).ToArrayAsync(ct);
        var units = await RewardVoucherUnits(grants, ct);
        var rows = page.Items.Select(row =>
        {
            var entry = Read<ReferralEntryDto>(row.Result.SnapshotJson);
            var group = grants.Where(g => g.PeriodId == row.Period.Id).Select(g => GrantDto(g, row.Period.Month, entry.DisplayName, false, row.Result, units.GetValueOrDefault(g.Id) ?? [], row.Period.PeriodType) with { PolicyVersion = row.Period.PolicyVersion }).ToArray();
            IReadOnlyList<ReferralRewardDto> rankRewards = row.Period.PeriodType == "MONTHLY_TOP" ? [] : entry.RankRewards ?? (entry.RankReward is { } original ? [original]
                : grants.Where(g => g.PeriodId == row.Period.Id && g.Type == "ANNUAL_RANK").SelectMany(GrantRewards).ToArray());
            var rankReward = row.Period.PeriodType is "MONTHLY_TOP" or "ANNUAL_RANK" ? null : entry.RankReward;
            var topReward = row.Period.PeriodType == "ANNUAL_RANK" ? null : entry.TopReward;
            return new ReferralRewardMonthDto(row.Period.Month, row.Period.Status, entry.Rank, entry.RankName, entry.RankIcon, entry.RankColor, row.Result.Position,
                row.Result.SuccessfulReferrals, rankReward, topReward, rankRewards.Sum(r => r.Value * r.Quantity) + (entry.TopRewards is { } bundle ? RewardValue(bundle) : topReward?.Value * topReward?.Quantity ?? 0), group, row.Period.PeriodType, rankRewards, entry.TopRewards);
        }).ToArray();
        return new(rows, page.Page, page.PageSize, page.TotalItems);
    }
}
