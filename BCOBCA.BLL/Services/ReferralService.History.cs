using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class ReferralService
{
    public async Task<ReferralHistorySummaryDto> HistorySummaryAsync(Guid userId, CancellationToken ct)
    {
        var counts = await store.Set<AffiliateReferral>().AsNoTracking().Where(r => r.ReferrerUserId == userId)
            .GroupBy(r => r.Status).Select(g => new { Status = g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Status, x => x.Count, ct);
        return new(counts.Values.Sum(), counts.GetValueOrDefault("PENDING"), counts.GetValueOrDefault("QUALIFIED"), counts.GetValueOrDefault("INVALID"), counts.GetValueOrDefault("HELD"));
    }

    private static ReferralGrantDto GrantDto(ReferralRewardGrant grant, string month, string displayName, bool admin, ReferralResult? snapshot, IReadOnlyList<ReferralVoucherUnitDto> units)
    {
        var reward = Read<ReferralRewardDto>(grant.RewardJson);
        var entry = snapshot is null ? null : Read<ReferralEntryDto>(snapshot.SnapshotJson);
        return new(grant.Id, month, grant.Type, grant.Status, reward.Name ?? "Voucher", reward.Value, reward.Quantity, grant.ExpiresAt, reward.VoucherId,
            grant.UserId, admin ? grant.Error : null, grant.Attempts, displayName, entry?.Rank, snapshot?.Position, snapshot?.SuccessfulReferrals, units);
    }

    private async Task<Dictionary<Guid, IReadOnlyList<ReferralVoucherUnitDto>>> RewardVoucherUnits(IReadOnlyList<ReferralRewardGrant> grants, CancellationToken ct)
    {
        var ids = grants.Select(g => g.Id).ToArray();
        if (ids.Length == 0) return [];
        // Tie both voucher ownership and claim/usage ownership to the grant owner, never to a caller-supplied user identifier.
        var vouchers = await (from voucher in store.Set<Voucher>().AsNoTracking()
            join grant in store.Set<ReferralRewardGrant>() on voucher.ReferralRewardGrantId equals grant.Id
            where ids.Contains(grant.Id) && voucher.RewardOwnerUserId == grant.UserId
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
            var value = voucher.DiscountType == "FIXED" ? voucher.DiscountValue : voucher.MaxDiscount ?? Read<ReferralRewardDto>(grant.RewardJson).Value;
            return new ReferralVoucherUnitDto(voucher.Id, voucher.Code, status, voucher.ExpiresAt, used ? claim?.UsedAt ?? applied?.CreatedAt : null,
                value, voucher.DiscountType, voucher.DiscountValue, voucher.MaxDiscount, voucher.MinOrderAmount);
        }).ToArray());
    }

    public async Task<PageResult<ReferralRewardMonthDto>> RewardHistoryAsync(Guid userId, CatalogQuery query, CancellationToken ct)
    {
        var source = from result in store.Set<ReferralResult>().AsNoTracking() join period in store.Set<ReferralPeriod>() on result.PeriodId equals period.Id
            where result.UserId == userId && period.Status == "CLOSED"
            orderby period.Month descending select new { Result = result, Period = period };
        var page = await Page(source, query, ct);
        var periodIds = page.Items.Select(x => x.Period.Id).ToArray();
        var grants = await store.Set<ReferralRewardGrant>().AsNoTracking().Where(g => g.UserId == userId && periodIds.Contains(g.PeriodId)).OrderBy(g => g.Type).ThenBy(g => g.Id).ToArrayAsync(ct);
        var units = await RewardVoucherUnits(grants, ct);
        var rows = page.Items.Select(row =>
        {
            var entry = Read<ReferralEntryDto>(row.Result.SnapshotJson);
            var group = grants.Where(g => g.PeriodId == row.Period.Id).Select(g => GrantDto(g, row.Period.Month, entry.DisplayName, false, row.Result, units.GetValueOrDefault(g.Id) ?? [])).ToArray();
            return new ReferralRewardMonthDto(row.Period.Month, row.Period.Status, entry.Rank, entry.RankName, entry.RankIcon, entry.RankColor, row.Result.Position,
                row.Result.SuccessfulReferrals, entry.RankReward, entry.TopReward, (entry.RankReward?.Value * entry.RankReward?.Quantity ?? 0) + (entry.TopReward?.Value * entry.TopReward?.Quantity ?? 0), group);
        }).ToArray();
        return new(rows, page.Page, page.PageSize, page.TotalItems);
    }
}
