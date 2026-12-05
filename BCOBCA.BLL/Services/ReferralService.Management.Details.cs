using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
namespace BCOBCA.BLL.Services;

public sealed partial class ReferralService
{
    private async Task<bool> EvidenceAccess(Guid actor, string action, Guid target, CancellationToken ct)
    {
        await RequireAdmin(actor, ct);
        var role = await store.Set<Account>().Where(a => a.Id == actor).Select(a => a.Role).SingleAsync(ct);
        var allowed = ReferralManagementRules.CanReadEvidence(role);
        if (allowed) { Audit(actor, action, target, new { SensitiveEvidence = true }); await store.SaveChangesAsync(ct); }
        return allowed;
    }
    private async Task<ReferralManagementUserDto> ManagementUser(Guid id, CancellationToken ct) => await (from u in store.Set<User>().AsNoTracking() join a in store.Set<Account>() on u.AccountId equals a.Id where u.Id == id select new ReferralManagementUserDto(u.Id, a.Id.ToString(), u.FullName, a.Email, a.Phone, u.AvatarUrl, u.ReferralCode, u.CreatedAt, a.Status)).SingleOrDefaultAsync(ct) ?? throw new BusinessException("Không tìm thấy người dùng", 404);
    private async Task<ReferralEntryDto?> ManagementUserEntry(ReferralPeriod p, Guid userId, CancellationToken ct)
    {
        if (p.Status == "CLOSED") return await MyEntry(p, userId, ct);
        var source = ManagementStandings(p); var mine = await source.SingleOrDefaultAsync(s => s.UserId == userId, ct);
        if (mine is null) return null;
        var position = 1 + await source.CountAsync(s => s.Count > mine.Count || s.Count == mine.Count && (s.At < mine.At || s.At == mine.At && s.UserId.CompareTo(mine.UserId) < 0), ct);
        ReferralRankDto? rank = null;
        if (p.PeriodType == ReferralProgramRules.AnnualRank)
        {
            var cfg = Config(p); var leaders = await source.OrderByDescending(s => s.Count).ThenBy(s => s.At).ThenBy(s => s.UserId).Take(cfg.Ranks.Count).ToArrayAsync(ct);
            var allocated = ReferralProgramRules.AnnualPlacements(cfg, leaders.Select(s => s.Count).ToArray());
            var index = Array.FindIndex(leaders, s => s.UserId == userId);
            rank = index < 0 ? new(0, "Chưa được xếp hạng", 0, "medal", "#777985", null, []) : allocated[index];
        }
        return Entry(mine, Config(p), position, p.PeriodType, rank);
    }
    public async Task<ReferralReferrerDetailDto> ManagementReferrerAsync(Guid actor, Guid userId, string? month, int? year, CancellationToken ct)
    {
        await RequireAdmin(actor, ct); var user = await ManagementUser(userId, ct);
        var selectedMonth = SelectMonth(month, ReferralProgramRules.MonthlyTop); var selectedYear = (year ?? int.Parse(selectedMonth[..4])).ToString();
        var source = store.Set<AffiliateReferral>().AsNoTracking().Where(r => r.ReferrerUserId == userId);
        var monthly = await ManagementPeriod(new(Month: selectedMonth), ct); var annual = await ManagementPeriod(new(PeriodType: ReferralProgramRules.AnnualRank, Month: selectedYear), ct);
        var meMonthly = monthly is null ? null : await ManagementUserEntry(monthly, userId, ct); var meAnnual = annual is null ? null : await ManagementUserEntry(annual, userId, ct);
        var stats = new ReferralReferrerStatsDto(await source.CountAsync(ct), await source.CountAsync(r => r.Status == "QUALIFIED", ct), await source.CountAsync(r => r.Status == "PENDING" || r.Status == "HELD", ct), await source.CountAsync(r => r.Status == "INVALID", ct), meMonthly?.SuccessfulReferrals ?? 0, meAnnual?.SuccessfulReferrals ?? 0);
        var warnings = new List<string>(); if (await source.AnyAsync(r => r.Status == "HELD", ct)) warnings.Add("Có lượt giới thiệu đang chờ rà soát");
        return new(user, stats, meMonthly?.SuccessfulReferrals > 0 ? meMonthly.Position : null, meAnnual?.SuccessfulReferrals > 0 ? meAnnual.Position : null, meAnnual?.Rank ?? 0, meAnnual?.RankName ?? "Chưa được xếp hạng", warnings);
    }
    public async Task<PageResult<ReferralInvitedUserDto>> ManagementInvitedAsync(Guid actor, Guid userId, ReferralManagementQuery q, CancellationToken ct)
    {
        var evidence = await EvidenceAccess(actor, "READ_REFERRAL_REGISTRATION_LIST", userId, ct); await ManagementUser(userId, ct);
        if (q.From > q.To) throw new BusinessException("Khoảng ngày không hợp lệ");
        var search = q.Search?.Trim().ToLower();
        var source = ManagementEvidence(DateTimeOffset.UtcNow).Where(x => x.Referral.ReferrerUserId == userId
            && (q.Status == null || x.EligibilityStatus == q.Status) && (q.From == null || x.Referral.CreatedAt >= q.From) && (q.To == null || x.Referral.CreatedAt < q.To)
            && (search == null || search == "" || x.User.FullName.ToLower().Contains(search) || x.User.Nickname.ToLower().Contains(search) || x.User.AccountId.ToString().Contains(search)))
            .OrderByDescending(x => x.Referral.CreatedAt).ThenBy(x => x.Referral.Id);
        var page = await Page(source, ManagementPaging(q), ct);
        return new(page.Items.Select(x => Invited(x.Referral, x.User, x.First, evidence, x.EligibilityStatus)).ToArray(), page.Page, page.PageSize, page.TotalItems);
    }

    private static string? EligibilityReason(AffiliateReferral referral, Order? first, string? eligibilityStatus = null)
    {
        if (!string.IsNullOrWhiteSpace(referral.ReviewReason)) return referral.ReviewReason;
        if (referral.Status == "QUALIFIED") return null;
        if (referral.Status == "HELD") return "Lượt giới thiệu đang chờ rà soát";
        if (referral.Status == "INVALID") return "Lượt giới thiệu không hợp lệ; chưa ghi nhận lý do";
        if (eligibilityStatus == "CANCELLED_OR_RETURNED") return "Đơn hàng đầu tiên đã hủy, trả hàng hoặc hoàn tiền toàn bộ";
        if (eligibilityStatus == "PROTECTION") return "Đơn hàng đang trong thời gian bảo vệ sau giao hàng";
        if (eligibilityStatus == "SHIPPING") return "Đơn hàng đang vận chuyển";
        if (eligibilityStatus == "PROCESSING") return "Đơn hàng đang được xử lý";
        if (first is null) return "Chưa ghi nhận đơn hàng đầu tiên";
        if (first.CancelledAt != null || first.Status == "CANCELLED") return "Đơn hàng đầu tiên đã bị hủy";
        if (first.PaymentStatus != "PAID") return "Đơn hàng chưa đáp ứng điều kiện thanh toán";
        if (first.Status != "COMPLETED") return "Đơn hàng chưa hoàn tất thời gian bảo vệ";
        return "Chờ hệ thống kiểm tra xác minh tài khoản và điều kiện của chính sách";
    }
    private static ReferralInvitedUserDto Invited(AffiliateReferral r, User u, Order? first, bool evidence, string status) => new(r.Id, u.Id, string.IsNullOrWhiteSpace(u.FullName) ? DisplayName(u) : u.FullName, u.AccountId.ToString(), r.CreatedAt, first?.OrderCode, first?.Status, evidence ? r.RegistrationDeviceId : null, evidence ? r.RegistrationIpAddress : null, status, r.QualifiedAt, EligibilityReason(r, first, status), r.Status);
    public async Task<ReferralManagementDetailDto> ManagementReferralAsync(Guid actor, Guid id, CancellationToken ct)
    {
        var evidence = await EvidenceAccess(actor, "READ_REFERRAL_REGISTRATION_DETAIL", id, ct);
        var r = await store.Set<AffiliateReferral>().AsNoTracking().SingleOrDefaultAsync(r => r.Id == id, ct) ?? throw new BusinessException("Không tìm thấy lượt giới thiệu", 404);
        var u = await store.Set<User>().AsNoTracking().SingleAsync(u => u.Id == r.ReferredUserId, ct);
        var row = await ManagementEvidence(DateTimeOffset.UtcNow).SingleAsync(x => x.Referral.Id == id, ct);
        var first = row.First;
        var warnings = new List<string>(); if (r.RegistrationDeviceId == null || r.RegistrationIpAddress == null) warnings.Add("Chưa ghi nhận đầy đủ bằng chứng đăng ký");
        if (!evidence) warnings.Add("Thông tin IP và thiết bị chỉ dành cho SuperAdmin");
        var timeline = new List<ReferralTimelineDto> { new("REGISTERED", "Đăng ký qua mã giới thiệu", r.CreatedAt, null) };
        if (first != null) { timeline.Add(new("FIRST_ORDER", "Tạo đơn hàng đầu tiên", first.CreatedAt, first.OrderCode)); if (first.CompletedAt is { } complete) timeline.Add(new("ORDER_COMPLETED", "Hoàn tất đơn hàng", complete, null)); if (first.CancelledAt is { } cancel) timeline.Add(new("ORDER_CANCELLED", "Hủy đơn hàng", cancel, null)); }
        if (row.DeliveredAt is { } delivered) timeline.Add(new("ORDER_DELIVERED", "Ghi nhận giao hàng", delivered, first?.OrderCode));
        if (row.ProtectionEndsAt is { } deadline) timeline.Add(new("PROTECTION_DEADLINE", "Mốc kết thúc bảo vệ dự kiến", deadline, "Mốc thời gian từ bằng chứng giao hàng; không phải xác nhận đơn hàng đã hoàn tất"));
        var orderIds = first is null ? Array.Empty<Guid>() : new[] { first.Id };
        if (r.QualifiedOrderId is { } qualifiedOrderId && qualifiedOrderId != first?.Id)
        {
            var qualifiedOrder = await store.Set<Order>().AsNoTracking().SingleOrDefaultAsync(o => o.Id == qualifiedOrderId && o.UserId == u.Id, ct);
            if (qualifiedOrder != null)
            {
                timeline.Add(new("QUALIFIED_ORDER", "Đơn hàng thực tế dùng xét điều kiện", qualifiedOrder.CreatedAt, qualifiedOrder.OrderCode));
                orderIds = orderIds.Append(qualifiedOrder.Id).ToArray();
            }
        }
        await AppendOrderTimeline(timeline, orderIds, ct);
        var owner = await store.Set<User>().AsNoTracking().SingleAsync(x => x.Id == r.ReferrerUserId, ct);
        if (evidence && (owner.RegistrationDeviceId == null || owner.RegistrationIpAddress == null)) warnings.Add("Chưa ghi nhận đầy đủ bằng chứng đăng ký của người giới thiệu");
        if (r.ReferrerUserId == r.ReferredUserId || owner.AccountId == u.AccountId) warnings.Add("Có dấu hiệu tự giới thiệu cùng tài khoản; cần rà soát");
        if (u.ReferredByUserId != null && u.ReferredByUserId != r.ReferrerUserId || await store.Set<AffiliateReferral>().AnyAsync(x => x.ReferredUserId == u.Id && x.ReferrerUserId != r.ReferrerUserId, ct)) warnings.Add("Liên kết người giới thiệu không nhất quán hoặc có nhiều người giới thiệu; cần rà soát");
        if (evidence && r.RegistrationDeviceId != null && owner.RegistrationDeviceId == r.RegistrationDeviceId) warnings.Add("Người giới thiệu và người được mời đăng ký cùng thiết bị; cần rà soát");
        if (evidence && r.RegistrationDeviceId != null && await store.Set<User>().IgnoreQueryFilters().AnyAsync(x => x.Id != u.Id && x.RegistrationDeviceId == r.RegistrationDeviceId, ct)) warnings.Add("Nhiều tài khoản đăng ký cùng thiết bị; cần rà soát");
        if (evidence && r.RegistrationIpAddress != null && await store.Set<User>().IgnoreQueryFilters().AnyAsync(x => x.Id != u.Id && x.RegistrationIpAddress == r.RegistrationIpAddress, ct)) warnings.Add("Nhiều tài khoản đăng ký cùng IP; cần rà soát");
        if (first != null && (first.CancelledAt != null || first.Status == "CANCELLED" || row.FullyRefunded)) warnings.Add("Đơn hàng đầu tiên đã hủy hoặc hoàn tiền; đối chiếu đơn hàng thực tế dùng xét điều kiện");
        if (await store.Set<Order>().CountAsync(o => o.UserId == u.Id && (o.Status == "CANCELLED" || o.PaymentStatus == "REFUNDED"), ct) >= 2) warnings.Add("Tài khoản có nhiều đơn hàng hủy hoặc hoàn tiền; cần rà soát mẫu giao dịch");
        if (first != null && await store.Set<OrderComplaint>().AnyAsync(c => c.OrderId == first.Id && c.Status != "RESOLVED" && c.Status != "REJECTED", ct)) warnings.Add("Đơn hàng đang có khiếu nại chưa xử lý xong");
        if (r.QualifiedAt is { } qualified) timeline.Add(new("QUALIFIED", "Ghi nhận đủ điều kiện", qualified, null));
        var audits = await store.Set<AuditLog>().AsNoTracking().Where(a => a.EntityId == id && a.Action == "REVIEW_REFERRAL").OrderBy(a => a.CreatedAt).Take(100).ToArrayAsync(ct);
        timeline.AddRange(audits.Select(a => new ReferralTimelineDto("REVIEW", "Rà soát lượt giới thiệu", a.CreatedAt, a.Details)));
        if (r.ReviewedAt is { } reviewed) timeline.Add(new("CURRENT_REVIEW", "Kết quả rà soát hiện tại", reviewed, r.ReviewReason));
        return new(Invited(r, u, first, evidence, row.EligibilityStatus), await ManagementUser(r.ReferrerUserId, ct), await ManagementUser(u.Id, ct), new(r.CreatedAt, evidence ? r.RegistrationDeviceId : null, evidence ? r.RegistrationIpAddress : null, evidence ? r.RegistrationPlatform : null, evidence ? r.RegistrationOs : null, evidence), first is null ? null : new(first.Id, first.OrderCode, first.Status, first.PaymentStatus, first.TotalAmount, first.CreatedAt, first.CompletedAt, first.CancelledAt, row.DeliveredAt, row.ProtectionEndsAt), timeline.OrderBy(t => t.CreatedAt).ToArray(), warnings, EligibilityReason(r, first, row.EligibilityStatus));
    }
    public async Task<PageResult<ReferralGrantDto>> ManagementUserRewardsAsync(Guid actor, Guid userId, ReferralManagementQuery q, CancellationToken ct) { await RequireAdmin(actor, ct); await ManagementUser(userId, ct); return await RewardsAsync(userId, null, ManagementPaging(q), ct); }
    public async Task<ReferralManagementGrantsDto> ManagementGrantsAsync(Guid actor, ReferralManagementQuery q, CancellationToken ct)
    {
        await RequireAdmin(actor, ct); ReferralProgramRules.ValidatePeriodType(q.PeriodType); if (q.Month != null) ReferralProgramRules.Range(q.Month, q.PeriodType);
        var search = q.Search?.Trim().ToLower();
        var source = from g in store.Set<ReferralRewardGrant>().AsNoTracking()
                     join p in store.Set<ReferralPeriod>() on g.PeriodId equals p.Id
                     join u in store.Set<User>() on g.UserId equals u.Id
                     where (p.PeriodType == q.PeriodType || q.PeriodType == ReferralProgramRules.MonthlyTop && p.PeriodType == ReferralProgramRules.LegacyMonthly) && (q.Month == null || p.Month == q.Month) && (q.Status == null || g.Status == q.Status) && (search == null || search == "" || u.FullName.ToLower().Contains(search) || u.Nickname.ToLower().Contains(search) || u.ReferralCode.ToLower().Contains(search) || u.AccountId.ToString().Contains(search))
                     orderby g.CreatedAt descending, g.Id
                     select new { Grant = g, Period = p, User = u };
        var page = await Page(source, ManagementPaging(q), ct); var grants = page.Items.Select(x => x.Grant).ToArray(); var units = await RewardVoucherUnits(grants, ct); var ids = grants.Select(g => g.ResultId).ToArray(); var snapshots = await store.Set<ReferralResult>().AsNoTracking().Where(r => ids.Contains(r.Id)).ToDictionaryAsync(r => r.Id, ct);
        var statusCounts = await source.GroupBy(x => x.Grant.Status).Select(g => new { Status = g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Status, x => x.Count, ct);
        // Sum immutable grant bundles in bounded batches, never load an unbounded reward history.
        decimal value = 0; var count = await source.CountAsync(ct); var issued = source.Where(x => x.Grant.Status == "ISSUED"); var issuedCount = await issued.CountAsync(ct); for (var offset = 0; offset < issuedCount; offset += 500) { var batch = await issued.Skip(offset).Take(500).Select(x => x.Grant).ToArrayAsync(ct); value += batch.Sum(g => GrantRewards(g).Sum(r => r.Value * r.Quantity)); }
        var summary = new ReferralGrantSummaryDto(count, statusCounts.GetValueOrDefault("ISSUED"), statusCounts.GetValueOrDefault("PENDING") + statusCounts.GetValueOrDefault("AWAITING_APPROVAL"), statusCounts.GetValueOrDefault("FAILED"), value);
        return new(page.Items.Select(x => GrantDto(x.Grant, x.Period.Month, DisplayName(x.User), true, snapshots.GetValueOrDefault(x.Grant.ResultId), units.GetValueOrDefault(x.Grant.Id) ?? [], x.Period.PeriodType) with { PolicyVersion = x.Period.PolicyVersion }).ToArray(), page.Page, page.PageSize, page.TotalItems, summary);
    }
}
