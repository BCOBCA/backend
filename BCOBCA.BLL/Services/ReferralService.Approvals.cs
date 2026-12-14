using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class ReferralService
{
    public async Task<IReadOnlyList<ReferralAwardPeriodDto>> AwardPeriodsAsync(Guid actor, string? periodType, string? month, CancellationToken ct)
    {
        await RequireAdmin(actor, ct);
        if (periodType is not null) ReferralProgramRules.ValidatePeriodType(periodType);
        if (month is { Length: > 7 }) throw new BusinessException("Kỳ thưởng không hợp lệ");
        return await store.Set<ReferralPeriod>().AsNoTracking().Where(p => p.Status == "CLOSED" && (periodType == null || p.PeriodType == periodType) && (month == null || p.Month == month))
            .OrderByDescending(p => p.EndsAt).ThenBy(p => p.Id).Take(120).Select(p => new ReferralAwardPeriodDto(p.Id, p.Month, p.PeriodType, p.Status, p.Revision, p.PolicyVersion)).ToArrayAsync(ct);
    }
    private async Task<ReferralAwardPreviewDto> AwardPreview(ReferralPeriod period, CancellationToken ct)
    {
        if (period.Status != "CLOSED") throw new BusinessException("Chỉ xem và duyệt trao thưởng cho kỳ đã chốt", 409);
        var grants = await store.Set<ReferralRewardGrant>().AsNoTracking().Where(g => g.PeriodId == period.Id).OrderBy(g => g.UserId).ThenBy(g => g.Type).ThenBy(g => g.Id).ToArrayAsync(ct);
        var results = await store.Set<ReferralResult>().AsNoTracking().Where(r => r.PeriodId == period.Id).ToDictionaryAsync(r => r.Id, ct);
        var userIds = grants.Select(g => g.UserId).Distinct().ToArray();
        var users = await store.Set<User>().IgnoreQueryFilters().AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, ct);
        var rows = grants.Select(g => GrantDto(g, period.Month, users.TryGetValue(g.UserId, out var user) ? DisplayName(user) : "Chưa ghi nhận", true, results.GetValueOrDefault(g.ResultId), [], period.PeriodType) with { PolicyVersion = period.PolicyVersion }).ToArray();
        return new(period.Id, period.Month, period.PeriodType, period.Revision, period.Status, grants.Length, userIds.Length, grants.Sum(g => RewardValue(GrantRewards(g))),
            grants.Count(g => g.ApprovedAt != null && g.ApprovedByAccountId != null), grants.Count(g => (g.Status is "AWAITING_APPROVAL" or "PENDING" or "FAILED") && g.ApprovedAt == null), rows);
    }
    public async Task<ReferralAwardPreviewDto> AwardPreviewAsync(Guid actor, Guid periodId, CancellationToken ct)
    {
        await RequireAdmin(actor, ct);
        await using var tx = await store.BeginTransactionAsync(ct);
        return await AwardPreview(await Period(periodId, ct), ct);
    }
    public async Task<ReferralAwardPreviewDto> ApproveAwardsAsync(Guid actor, ReferralAwardApprovalRequest input, CancellationToken ct)
    {
        await RequireAdmin(actor, ct);
        if (input.ExpectedRevision < 1 || input.ExpectedGrantCount < 1 || input.ExpectedTotalValue < 0) throw new BusinessException("Xác nhận trao thưởng không hợp lệ");
        await using var tx = await store.BeginTransactionAsync(ct);
        await RequireAdmin(actor, ct);
        var period = await Period(input.PeriodId, ct);
        if (await GuardAfterSalesAwardsAsync(period,ct))
        {
            await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);
            throw new BusinessException("Cần đối soát hậu mãi của đơn xét giới thiệu trước khi duyệt thưởng.",409);
        }
        await RestoreUnchangedAfterSalesAwardsAsync(period,ct);
        var preview = await AwardPreview(period, ct);
        if (preview.GrantCount != input.ExpectedGrantCount || preview.TotalValue != input.ExpectedTotalValue) throw new BusinessException("Danh sách hoặc giá trị thưởng đã thay đổi; vui lòng kiểm tra lại", 409);
        var grants = await store.Set<ReferralRewardGrant>().Where(g => g.PeriodId == period.Id).ToArrayAsync(ct);
        var pending = grants.Where(g => (g.Status is "AWAITING_APPROVAL" or "PENDING" or "FAILED") && g.ApprovedAt == null && g.ApprovedByAccountId == null).ToArray();
        if (grants.Any(g => g.Status == "REVIEW_REQUIRED")) throw new BusinessException("C?n ho?n t?t ki?m tra c?c ph?n th??ng ?ang b? gi? tr??c khi duy?t", 409);
        if (pending.Length == 0) return preview; // Safe repeated confirmation never reissues or retries failures.
        if (period.Revision != input.ExpectedRevision) throw new BusinessException("Kỳ thưởng đã thay đổi; vui lòng kiểm tra lại", 409);
        if (grants.Any(g => g.Status == "REVIEW_REQUIRED")) throw new BusinessException("Cần hoàn tất kiểm tra các phần thưởng đang bị giữ trước khi duyệt", 409);
        var ids = pending.Select(g => g.ResultId).ToArray();
        var results = await store.Set<ReferralResult>().Where(r => ids.Contains(r.Id) && r.PeriodId == period.Id && r.SuccessfulReferrals > 0).ToDictionaryAsync(r => r.Id, ct);
        if (pending.Any(g => !results.TryGetValue(g.ResultId, out var result) || result.UserId != g.UserId)) throw new BusinessException("Phần thưởng không khớp kết quả đã chốt", 409);
        var now = DateTimeOffset.UtcNow;
        foreach (var grant in pending) { grant.ApprovedAt = now; grant.ApprovedByAccountId = actor; grant.Status = "PENDING"; grant.Error = null; }
        period.Revision++;
        Audit(actor, "APPROVE_REFERRAL_AWARDS", period.Id, new { PreviousRevision = input.ExpectedRevision, period.Revision, input.ExpectedGrantCount, input.ExpectedTotalValue, GrantIds = pending.Select(g => g.Id).ToArray(), ApprovedAt = now });
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return await AwardPreview(period, ct);
    }
}
