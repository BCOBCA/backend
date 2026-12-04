using System.Text.Json;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace BCOBCA.BLL.Services;

public sealed partial class ReferralService(ICommerceStore store, IConfiguration configuration)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static string Write<T>(T value) => JsonSerializer.Serialize(value, Json);
    private static T Read<T>(string value) => JsonSerializer.Deserialize<T>(value, Json) ?? throw new BusinessException("Cấu hình giới thiệu không hợp lệ", 409);
    private static ReferralConfigurationDto Config(ReferralPeriod period) => Read<ReferralConfigurationDto>(period.ConfigurationJson);
    private async Task RequireAdmin(Guid accountId, CancellationToken ct)
    {
        if (!await store.Set<Account>().AnyAsync(a => a.Id == accountId && a.Status == 1 && (a.Role == "Admin" || a.Role == "SuperAdmin"), ct)) throw new BusinessException("Không có quyền quản trị", 403);
    }
    private void Audit(Guid? accountId, string action, Guid id, object details) => store.Set<AuditLog>().Add(new() { AccountId = accountId, Action = action, EntityType = "ReferralProgram", EntityId = id, Details = Write(details), CreatedAt = DateTimeOffset.UtcNow });
    private static string SelectMonth(string? month)
    {
        var selected = month ?? ReferralProgramRules.Month(DateTimeOffset.UtcNow);
        var range = ReferralProgramRules.Range(selected);
        if (range.Start > DateTimeOffset.UtcNow) throw new BusinessException("Không thể xem tháng chưa diễn ra");
        return selected;
    }
    private async Task<ReferralPeriod> Period(Guid id, CancellationToken ct) => await store.Set<ReferralPeriod>().SingleOrDefaultAsync(p => p.Id == id, ct) ?? throw new BusinessException("Không tìm thấy kỳ giới thiệu", 404);
    private async Task<ReferralConfigurationDto> Defaults(CancellationToken ct)
    {
        var ranks = await store.Set<AffiliateRank>().AsNoTracking().OrderBy(r => r.Rank).Select(r => new ReferralRankDto(r.Rank, r.Name, r.MinSuccessfulReferrals, "medal", "#D32630", null)).ToArrayAsync(ct);
        return new(0, 0, 1000, ranks, []);
    }
    private async Task<ReferralProgramDto> Program(ReferralPeriod p, CancellationToken ct)
    {
        var cfg = Config(p);
        return new(p.Id, p.Month, p.Status, p.StartsAt, p.EndsAt, cfg.MinOrderAmount, cfg.Budget, cfg.MaximumParticipants, await store.Set<ReferralParticipant>().CountAsync(x => x.PeriodId == p.Id, ct), cfg.Ranks, cfg.TopRewards, p.PublishedAt, p.Revision);
    }
    public async Task<ReferralProgramDto> ProgramAsync(string? month, CancellationToken ct)
    {
        var selected = SelectMonth(month);
        var p = await store.Set<ReferralPeriod>().AsNoTracking().SingleOrDefaultAsync(p => p.Month == selected && p.Status != "DRAFT", ct);
        if (p is not null) return await Program(p, ct);
        var range = ReferralProgramRules.Range(selected);
        return new(null, selected, "UNPUBLISHED", range.Start, range.End, 0, 0, 0, 0, (await Defaults(ct)).Ranks, [], null);
    }
    private async Task<IReadOnlyList<ReferralEntryDto>> Entries(ReferralPeriod p, CancellationToken ct)
    {
        if (p.Status == "CLOSED") return (await store.Set<ReferralResult>().AsNoTracking().Where(r => r.PeriodId == p.Id).OrderBy(r => r.Position).Select(r => r.SnapshotJson).ToArrayAsync(ct)).Select(Read<ReferralEntryDto>).ToArray();
        var cfg = Config(p);
        var counts = await store.Set<AffiliateReferral>().AsNoTracking().Where(r => r.QualifiedPeriodId == p.Id && r.Status == "QUALIFIED" && r.QualifiedAt != null
            && store.Set<ReferralParticipant>().Any(x => x.PeriodId == p.Id && x.UserId == r.ReferrerUserId))
            .GroupBy(r => r.ReferrerUserId).Select(g => new { UserId = g.Key, Count = g.Count(), At = g.Max(r => r.QualifiedAt) }).ToArrayAsync(ct);
        var ids = counts.Select(r => r.UserId).ToArray();
        var users = await (from u in store.Set<User>().AsNoTracking() join a in store.Set<Account>() on u.AccountId equals a.Id where ids.Contains(u.Id) && !u.IsDeleted && a.Status == 1 select u).ToDictionaryAsync(u => u.Id, ct);
        return counts.Where(c => users.ContainsKey(c.UserId)).OrderByDescending(c => c.Count).ThenBy(c => c.At).ThenBy(c => c.UserId).Select((c, index) =>
        {
            var user = users[c.UserId]; var rank = ReferralProgramRules.Rank(cfg, c.Count);
            var reward = ReferralProgramRules.Rewards(cfg, c.Count, index + 1);
            return new ReferralEntryDto(user.Id, DisplayName(user), user.AvatarUrl, index + 1, c.Count, rank.Rank, rank.Name, rank.Icon, rank.Color, reward.Top, reward.Rank);
        }).ToArray();
    }
    private static string DisplayName(User user) => string.IsNullOrWhiteSpace(user.Nickname) ? "Thành viên " + user.ReferralCode[..Math.Min(user.ReferralCode.Length, 6)] : user.Nickname;
    private sealed class Standing
    {
        public Guid UserId { get; init; }
        public string Nickname { get; init; } = "";
        public string Code { get; init; } = "";
        public string AvatarUrl { get; init; } = "";
        public int Count { get; init; }
        public DateTimeOffset At { get; init; }
    }
    private IQueryable<Standing> Standings(Guid periodId)
    {
        var counts = store.Set<AffiliateReferral>().AsNoTracking().Where(r => r.QualifiedPeriodId == periodId && r.Status == "QUALIFIED" && r.QualifiedAt != null
            && store.Set<ReferralParticipant>().Any(p => p.PeriodId == periodId && p.UserId == r.ReferrerUserId))
            .GroupBy(r => r.ReferrerUserId).Select(g => new { UserId = g.Key, Count = g.Count(), At = g.Max(r => r.QualifiedAt)!.Value });
        return from count in counts join user in store.Set<User>() on count.UserId equals user.Id join account in store.Set<Account>() on user.AccountId equals account.Id
            where !user.IsDeleted && account.Status == 1
            select new Standing { UserId = user.Id, Nickname = user.Nickname, Code = user.ReferralCode, AvatarUrl = user.AvatarUrl, Count = count.Count, At = count.At };
    }
    private static ReferralEntryDto Entry(Standing standing, ReferralConfigurationDto cfg, int position)
    {
        var rank = ReferralProgramRules.Rank(cfg, standing.Count); var reward = ReferralProgramRules.Rewards(cfg, standing.Count, position);
        return new(standing.UserId, string.IsNullOrWhiteSpace(standing.Nickname) ? "Thành viên " + standing.Code[..Math.Min(standing.Code.Length, 6)] : standing.Nickname, standing.AvatarUrl, position, standing.Count, rank.Rank, rank.Name, rank.Icon, rank.Color, reward.Top, reward.Rank);
    }
    private async Task<ReferralEntryDto?> MyEntry(ReferralPeriod period, Guid userId, CancellationToken ct)
    {
        if (period.Status == "CLOSED")
        {
            var snapshot = await store.Set<ReferralResult>().AsNoTracking().Where(r => r.PeriodId == period.Id && r.UserId == userId).Select(r => r.SnapshotJson).SingleOrDefaultAsync(ct);
            return snapshot is null ? null : Read<ReferralEntryDto>(snapshot);
        }
        var source = Standings(period.Id); var mine = await source.SingleOrDefaultAsync(s => s.UserId == userId, ct);
        if (mine is null) return null;
        var preceding = await source.CountAsync(s => s.Count > mine.Count || s.Count == mine.Count && (s.At < mine.At || s.At == mine.At && string.Compare(s.UserId.ToString(), mine.UserId.ToString()) < 0), ct);
        return Entry(mine, Config(period), preceding + 1);
    }
    private async Task<ReferralLeaderboardDto> LeaderboardPage(ReferralPeriod p, Guid? userId, CatalogQuery query, CancellationToken ct)
    {
        var (page, size) = CatalogService.Paging(query); int total; IReadOnlyList<ReferralEntryDto> entries;
        if (p.Status == "CLOSED")
        {
            var source = store.Set<ReferralResult>().AsNoTracking().Where(r => r.PeriodId == p.Id);
            total = await source.CountAsync(ct);
            entries = (await source.OrderBy(r => r.Position).Skip((page - 1) * size).Take(size).Select(r => r.SnapshotJson).ToArrayAsync(ct)).Select(Read<ReferralEntryDto>).ToArray();
        }
        else
        {
            var source = Standings(p.Id); total = await source.CountAsync(ct);
            var cfg = Config(p);
            entries = (await source.OrderByDescending(s => s.Count).ThenBy(s => s.At).ThenBy(s => s.UserId).Skip((page - 1) * size).Take(size).ToArrayAsync(ct)).Select((s, index) => Entry(s, cfg, (page - 1) * size + index + 1)).ToArray();
        }
        return new(entries, page, size, total, p.Month, userId is { } owner ? await MyEntry(p, owner, ct) : null);
    }
    public async Task<ReferralLeaderboardDto> LeaderboardAsync(Guid? userId, string? month, CatalogQuery query, CancellationToken ct)
    {
        var selected = SelectMonth(month); var (page, size) = CatalogService.Paging(query);
        var p = await store.Set<ReferralPeriod>().AsNoTracking().SingleOrDefaultAsync(p => p.Month == selected && p.Status != "DRAFT", ct);
        return p is null ? new([], page, size, 0, selected, null) : await LeaderboardPage(p, userId, query, ct);
    }
    public async Task<ReferralMeDto> MeAsync(Guid userId, string? month, CancellationToken ct)
    {
        var program = await ProgramAsync(month, ct); var p = program.Id is { } id ? await Period(id, ct) : null;
        var cfg = p is null ? await Defaults(ct) : Config(p);
        var mine = p is null ? null : await MyEntry(p, userId, ct);
        var count = mine?.SuccessfulReferrals ?? 0; var rank = ReferralProgramRules.Rank(cfg, count);
        var next = cfg.Ranks.OrderBy(r => r.Rank).FirstOrDefault(r => r.Rank > rank.Rank);
        var rewards = ReferralProgramRules.Rewards(cfg, count, mine?.Position);
        var pending = await store.Set<AffiliateReferral>().CountAsync(r => r.ReferrerUserId == userId && r.Status == "PENDING", ct);
        var participating = p is not null && await store.Set<ReferralParticipant>().AnyAsync(x => x.PeriodId == p.Id && x.UserId == userId, ct);
        return new(program.Month, program.Status, count, pending, mine?.Position, rank.Rank, rank.Name, rank.Icon, rank.Color, p?.Status == "CLOSED" ? null : next?.Name,
            p?.Status == "CLOSED" ? null : next?.MinSuccessfulReferrals, p?.Status == "CLOSED" ? 0 : Math.Max(0, (next?.MinSuccessfulReferrals ?? count) - count),
            rewards.Rank, rewards.Top, (rewards.Rank?.Value * rewards.Rank?.Quantity ?? 0) + (rewards.Top?.Value * rewards.Top?.Quantity ?? 0), participating);
    }
    public async Task ParticipateAsync(Guid userId, string? month, CancellationToken ct)
    {
        var selected = SelectMonth(month); var now = DateTimeOffset.UtcNow;
        await using var tx = await store.BeginTransactionAsync(ct);
        var p = await store.Set<ReferralPeriod>().SingleOrDefaultAsync(p => p.Month == selected && p.Status == "PUBLISHED" && p.StartsAt <= now && p.EndsAt > now, ct) ?? throw new BusinessException("Chương trình chưa mở tham gia", 409);
        if (await store.Set<ReferralParticipant>().AnyAsync(x => x.PeriodId == p.Id && x.UserId == userId, ct)) return;
        if (await store.Set<ReferralParticipant>().CountAsync(x => x.PeriodId == p.Id, ct) >= Config(p).MaximumParticipants) throw new BusinessException("Chương trình đã đủ số lượng người tham gia", 409);
        store.Set<ReferralParticipant>().Add(new() { PeriodId = p.Id, UserId = userId });
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
    public async Task<AffiliateInvitationDto> InvitationAsync(Guid userId, CancellationToken ct)
    {
        var root = configuration["App:PublicUrl"];
        if (!Uri.TryCreate(root, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") || uri.UserInfo != "" || uri.Query != "" || uri.Fragment != "") throw new BusinessException("Chưa cấu hình domain website chia sẻ", 503);
        var code = await store.Set<User>().Where(u => u.Id == userId).Select(u => u.ReferralCode).SingleAsync(ct);
        return new(code, root!.TrimEnd('/') + "/register?ref=" + Uri.EscapeDataString(code), await store.Set<AffiliateReferral>().CountAsync(r => r.ReferrerUserId == userId, ct), await store.Set<AffiliateReferral>().CountAsync(r => r.ReferrerUserId == userId && r.Status == "QUALIFIED", ct));
    }
    public async Task<PageResult<ReferralHistoryDto>> HistoryAsync(Guid userId, CatalogQuery query, CancellationToken ct)
    {
        if (query.Status is not (null or "" or "PENDING" or "QUALIFIED" or "INVALID" or "HELD")) throw new BusinessException("Trạng thái giới thiệu không hợp lệ");
        if (query.Status == "") query = query with { Status = null };
        var source = from r in store.Set<AffiliateReferral>().AsNoTracking() join u in store.Set<User>() on r.ReferredUserId equals u.Id
            join period in store.Set<ReferralPeriod>() on r.QualifiedPeriodId equals period.Id into periods from p in periods.DefaultIfEmpty()
            where r.ReferrerUserId == userId && (query.Status == null || r.Status == query.Status) orderby r.CreatedAt descending, r.Id
            select new ReferralHistoryDto(r.Id, u.Nickname == "" ? "Thành viên " + u.ReferralCode : u.Nickname, r.Status, r.CreatedAt, r.QualifiedAt, p == null ? null : p.Month, r.ReviewReason);
        return await Page(source, query, ct);
    }
    private static async Task<PageResult<T>> Page<T>(IQueryable<T> source, CatalogQuery query, CancellationToken ct)
    {
        var (page, size) = CatalogService.Paging(query);
        return new(await source.Skip((page - 1) * size).Take(size).ToArrayAsync(ct), page, size, await source.CountAsync(ct));
    }
    public async Task<PageResult<ReferralGrantDto>> RewardsAsync(Guid? userId, Guid? periodId, CatalogQuery query, CancellationToken ct)
    {
        var source = from g in store.Set<ReferralRewardGrant>().AsNoTracking() join p in store.Set<ReferralPeriod>() on g.PeriodId equals p.Id
            join u in store.Set<User>() on g.UserId equals u.Id
            where (userId == null || g.UserId == userId) && (periodId == null || g.PeriodId == periodId) && (query.Status == null || g.Status == query.Status)
            orderby g.CreatedAt descending, g.Id select new { Grant = g, p.Month, DisplayName = u.Nickname == "" ? "Thành viên " + u.ReferralCode : u.Nickname };
        var result = await Page(source, query, ct);
        var grants = result.Items.Select(x => x.Grant).ToArray();
        var units = await RewardVoucherUnits(grants, ct);
        var resultIds = grants.Select(g => g.ResultId).Distinct().ToArray();
        var snapshots = await store.Set<ReferralResult>().AsNoTracking().Where(r => resultIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, ct);
        return new(result.Items.Select(x => GrantDto(x.Grant, x.Month, x.DisplayName, userId is null, snapshots.GetValueOrDefault(x.Grant.ResultId), units.GetValueOrDefault(x.Grant.Id) ?? [])).ToArray(), result.Page, result.PageSize, result.TotalItems);
    }
}
