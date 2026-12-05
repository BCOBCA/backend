using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
namespace BCOBCA.BLL.Services;

public sealed partial class ReferralService
{
    private static CatalogQuery ManagementPaging(ReferralManagementQuery q)
    {
        if (q.Search?.Length > 200 || q.Rank is < 0 or > 5) throw new BusinessException("Bộ lọc không hợp lệ");
        return new(Math.Clamp(q.Page, 1, 1000000), Math.Clamp(q.PageSize, 1, 100), q.Search, Status: q.Status);
    }
    private IQueryable<AffiliateReferral> RegisteredIn(DateTimeOffset start, DateTimeOffset end) => store.Set<AffiliateReferral>().AsNoTracking().Where(r => r.CreatedAt >= start && r.CreatedAt < end);
    public async Task<ReferralOverviewDto> ManagementOverviewAsync(Guid actor, int? year, CancellationToken ct)
    {
        await RequireAdmin(actor, ct);
        var selected = year ?? int.Parse(ReferralProgramRules.Year(DateTimeOffset.UtcNow));
        var range = ReferralProgramRules.Range(selected.ToString(), ReferralProgramRules.AnnualRank);
        async Task<int[]> Counts(DateTimeOffset start, DateTimeOffset end) { var rows = RegisteredIn(start, end); return [await rows.Select(r => r.ReferrerUserId).Distinct().CountAsync(ct), await rows.CountAsync(ct), await rows.CountAsync(r => r.Status == "QUALIFIED", ct), await rows.CountAsync(r => r.Status == "PENDING" || r.Status == "HELD", ct)]; }
        var values = await Counts(range.Start, range.End);
        int[] prior = [0, 0, 0, 0];
        if (selected > 2000)
        {
            var previous = ReferralProgramRules.Range((selected - 1).ToString(), ReferralProgramRules.AnnualRank);
            prior = await Counts(previous.Start, previous.End);
        }
        var metrics = new[] { ("participants", "Người tham gia giới thiệu"), ("total", "Tổng lượt giới thiệu"), ("qualified", "Lượt giới thiệu hợp lệ"), ("pending", "Chưa đủ điều kiện") }.Select((m, i) => new ReferralMetricDto(m.Item1, m.Item2, values[i], ReferralManagementRules.Change(values[i], prior[i]))).ToArray();
        var grouped = await RegisteredIn(range.Start, range.End).GroupBy(r => r.CreatedAt.AddHours(7).Month).Select(g => new { Month = g.Key, Total = g.Count(), Qualified = g.Count(r => r.Status == "QUALIFIED") }).ToArrayAsync(ct);
        var months = Enumerable.Range(1, 12).Select(m => new ReferralMonthCountDto(m, grouped.FirstOrDefault(g => g.Month == m)?.Total ?? 0, grouped.FirstOrDefault(g => g.Month == m)?.Qualified ?? 0)).ToArray();
        var policies = await PoliciesAsync(actor, ct);
        string[] actions = ["CLOSE_REFERRAL_PERIOD", "ISSUE_REFERRAL_REWARD", "REFERRAL_REWARD_ISSUANCE_FAILED", "PUBLISH_REFERRAL_POLICY", "ACTIVATE_REFERRAL_POLICY", "RETRY_REFERRAL_REWARD"];
        var logs = await store.Set<AuditLog>().AsNoTracking().Where(a => actions.Contains(a.Action) && a.CreatedAt >= range.Start && a.CreatedAt < range.End).OrderByDescending(a => a.CreatedAt).ThenBy(a => a.Id).Take(20).ToArrayAsync(ct);
        var now = DateTimeOffset.UtcNow; var currentMonth = ReferralProgramRules.Range(ReferralProgramRules.Month(now)); var currentYear = ReferralProgramRules.Range(ReferralProgramRules.Year(now), ReferralProgramRules.AnnualRank);
        return new(selected, $"Năm {selected} · theo ngày đăng ký; hợp lệ theo trạng thái hiện tại", metrics, months, policies.ActiveMonthly, policies.ActiveAnnual, policies.Scheduled, currentMonth.End, currentYear.End, logs.Select(a => new ReferralActivityDto(a.Id, a.Action, ActivityTitle(a.Action), "", a.CreatedAt)).ToArray());
    }
    private static string ActivityTitle(string action) => action switch { "CLOSE_REFERRAL_PERIOD" => "Tổng kết kỳ giới thiệu", "ISSUE_REFERRAL_REWARD" => "Hoàn thành phát thưởng", "REFERRAL_REWARD_ISSUANCE_FAILED" => "Phát thưởng thất bại", "PUBLISH_REFERRAL_POLICY" => "Công bố chính sách mới", "ACTIVATE_REFERRAL_POLICY" => "Chính sách có hiệu lực", _ => "Xử lý phát thưởng" };
    private async Task<ReferralPeriod?> ManagementPeriod(ReferralManagementQuery q, CancellationToken ct)
    {
        if (q.PeriodType is not (ReferralProgramRules.MonthlyTop or ReferralProgramRules.AnnualRank)) throw new BusinessException("Loại kỳ không hợp lệ");
        var month = SelectMonth(q.Month, q.PeriodType);
        var current = await store.Set<ReferralPeriod>().AsNoTracking().SingleOrDefaultAsync(p => p.PeriodType == q.PeriodType && p.Month == month && p.Status != "DRAFT", ct);
        if (current != null || q.PeriodType != ReferralProgramRules.MonthlyTop) return current;
        return await store.Set<ReferralPeriod>().AsNoTracking().SingleOrDefaultAsync(p => p.PeriodType == ReferralProgramRules.LegacyMonthly && p.Month == month && p.Status != "DRAFT", ct);
    }
    private IQueryable<Standing> ManagementStandings(ReferralPeriod period)
    {
        var qualified = Standings(period);
        var registered = RegisteredIn(period.StartsAt, period.EndsAt);
        var other = from u in store.Set<User>().AsNoTracking()
                    join a in store.Set<Account>() on u.AccountId equals a.Id
                    where !u.IsDeleted && !a.IsDeleted && a.Status == 1 && registered.Any(r => r.ReferrerUserId == u.Id) && !qualified.Any(s => s.UserId == u.Id)
                    select new Standing { UserId = u.Id, Nickname = u.Nickname, Code = u.ReferralCode, AvatarUrl = u.AvatarUrl, Count = 0, At = period.EndsAt, IsParticipating = false };
        return qualified.Concat(other);
    }
    public async Task<PageResult<ReferralManagementEntryDto>> ManagementLeaderboardAsync(Guid actor, ReferralManagementQuery q, CancellationToken ct)
    {
        await RequireAdmin(actor, ct); var (page, size) = CatalogService.Paging(ManagementPaging(q)); var period = await ManagementPeriod(q, ct);
        if (period is null) return new([], page, size, 0);
        var cfg = Config(period);
        // Frozen results preserve the actual allocation, including annual limited rank slots.
        IQueryable<ReferralResult> snapshots = store.Set<ReferralResult>().AsNoTracking().Where(r => r.PeriodId == period.Id);
        var search = q.Search?.Trim().ToLower();
        var users = from u in store.Set<User>().AsNoTracking() join a in store.Set<Account>() on u.AccountId equals a.Id select new { User = u, Account = a };
        var eligibleUsers = users.Where(x => search == null || search == "" || x.User.FullName.ToLower().Contains(search) || x.User.Nickname.ToLower().Contains(search) || x.User.ReferralCode.ToLower().Contains(search) || x.Account.Id.ToString().Contains(search)).Select(x => x.User.Id);
        IReadOnlyList<ReferralEntryDto> entries; int total;
        if (period.Status == "CLOSED")
        {
            var source = snapshots.Where(r => eligibleUsers.Contains(r.UserId));
            if (q.TopOnly) source = source.Where(r => r.Position <= ReferralProgramRules.TopLimit);
            // Rank lives in the immutable result JSON; PostgreSQL JSON extraction keeps filtering/paging server-side.
            if (q.Rank is { } rank) source = source.Where(r => EF.Functions.JsonContains(r.SnapshotJson, $"{{\"rank\":{rank}}}"));
            total = await source.CountAsync(ct); entries = (await source.OrderBy(r => r.Position).ThenBy(r => r.UserId).Skip((page - 1) * size).Take(size).Select(r => r.SnapshotJson).ToArrayAsync(ct)).Select(Read<ReferralEntryDto>).ToArray();
        }
        else
        {
            var standings = ManagementStandings(period); var filtered = standings.Where(s => eligibleUsers.Contains(s.UserId));
            // Annual placement depends on all higher positions, so derive each page row's global position from the same ordering.
            var ranked = filtered.Select(s => new { Standing = s, Position = 1 + standings.Count(x => x.Count > s.Count || x.Count == s.Count && (x.At < s.At || x.At == s.At && x.UserId.CompareTo(s.UserId) < 0)) });
            if (q.TopOnly) ranked = ranked.Where(x => x.Position <= ReferralProgramRules.TopLimit && x.Standing.Count > 0);
            var winners = await standings.OrderByDescending(s => s.Count).ThenBy(s => s.At).ThenBy(s => s.UserId).Take(cfg.Ranks.Count).ToArrayAsync(ct);
            var allocations = ReferralProgramRules.AnnualPlacements(cfg, winners.Select(s => s.Count).ToArray());
            var assigned = winners.Select((s, i) => new { s.UserId, Rank = allocations[i] }).Where(x => x.Rank.Rank > 0).ToDictionary(x => x.UserId, x => x.Rank);
            if (q.Rank is { } rank)
            {
                var selectedIds = assigned.Where(x => x.Value.Rank == rank).Select(x => x.Key).ToArray();
                var assignedIds = assigned.Keys.ToArray();
                ranked = rank == 0 ? ranked.Where(x => !assignedIds.Contains(x.Standing.UserId)) : ranked.Where(x => selectedIds.Contains(x.Standing.UserId));
            }
            total = await ranked.CountAsync(ct); var rows = await ranked.OrderBy(x => x.Position).Skip((page - 1) * size).Take(size).ToArrayAsync(ct);
            var unranked = new ReferralRankDto(0, "Chưa được xếp hạng", 0, "medal", "#777985", null, []);
            entries = rows.Select(x => Entry(x.Standing, cfg, x.Position, period.PeriodType, period.PeriodType == ReferralProgramRules.AnnualRank ? assigned.GetValueOrDefault(x.Standing.UserId) ?? unranked : null)).ToArray();
        }
        var ids = entries.Select(e => e.UserId).ToArray(); var identities = await users.Where(x => ids.Contains(x.User.Id)).ToDictionaryAsync(x => x.User.Id, ct);
        var counts = await RegisteredIn(period.StartsAt, period.EndsAt).Where(r => ids.Contains(r.ReferrerUserId)).GroupBy(r => r.ReferrerUserId).Select(g => new { Id = g.Key, Total = g.Count(), Pending = g.Count(r => r.Status == "PENDING" || r.Status == "HELD") }).ToDictionaryAsync(x => x.Id, ct);
        return new(entries.Select(e => { var identity = identities.GetValueOrDefault(e.UserId); var count = counts.GetValueOrDefault(e.UserId); var next = period.Status == "CLOSED" ? null : cfg.Ranks.OrderBy(r => r.Rank).FirstOrDefault(r => r.Rank > e.Rank); IReadOnlyList<ReferralRewardDto> rewards = period.PeriodType == ReferralProgramRules.LegacyMonthly ? (e.RankReward is {} legacyRank ? new[] { legacyRank } : []).Concat(e.TopReward is {} legacyTop ? new[] { legacyTop } : []).ToArray() : period.PeriodType == ReferralProgramRules.MonthlyTop ? e.TopRewards ?? (e.TopReward is { } top ? [top] : []) : e.RankRewards ?? (e.RankReward is { } reward ? [reward] : []); return new ReferralManagementEntryDto(e.UserId, e.DisplayName, identity?.User.FullName ?? e.DisplayName, identity?.Account.Id.ToString() ?? "", e.AvatarUrl, identity?.User.ReferralCode ?? "", e.SuccessfulReferrals > 0 ? e.Position : (int?)null, count?.Total ?? 0, e.SuccessfulReferrals, count?.Pending ?? 0, e.Rank, e.RankName, e.RankIcon, e.RankColor, next?.Name, Math.Max(0, (next?.MinSuccessfulReferrals ?? e.SuccessfulReferrals) - e.SuccessfulReferrals), next is null ? 100 : Math.Min(100, decimal.Round(e.SuccessfulReferrals * 100m / Math.Max(1, next.MinSuccessfulReferrals), 1)), rewards, rewards.Sum(r => r.Value * r.Quantity), period.PolicyVersion, period.PeriodType); }).ToArray(), page, size, total);
    }
}
