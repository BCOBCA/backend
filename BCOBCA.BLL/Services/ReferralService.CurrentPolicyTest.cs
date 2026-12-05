using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class ReferralService
{
    public async Task<ReferralPolicyDto> ApplyPolicyToCurrentPeriodAsync(Guid actor, Guid id, int expectedRevision, CancellationToken ct)
    {
        await RequireAdmin(actor, ct);
        await using var tx = await store.BeginTransactionAsync(ct);
        var policy = await store.Set<ReferralPolicy>().SingleOrDefaultAsync(p => p.Id == id, ct) ?? throw new BusinessException("Không tìm thấy chính sách", 404);
        if (policy.Status != "DRAFT" || policy.Revision != expectedRevision) throw new BusinessException("Bản nháp đã thay đổi; vui lòng tải lại", 409);
        if (string.IsNullOrWhiteSpace(policy.Announcement)) throw new BusinessException("Cần nội dung thông báo thay đổi chính sách");
        var now = DateTimeOffset.UtcNow;
        var key = policy.PeriodType == ReferralProgramRules.AnnualRank ? ReferralProgramRules.Year(now) : ReferralProgramRules.Month(now);
        var range = ReferralProgramRules.Range(key, policy.PeriodType);
        var period = await store.Set<ReferralPeriod>().SingleOrDefaultAsync(p => p.PeriodType == policy.PeriodType && p.Month == key, ct);
        if (period is not null && (period.Status == "CLOSED" || period.ClosedAt != null
            || await store.Set<ReferralResult>().AnyAsync(r => r.PeriodId == period.Id, ct)
            || await store.Set<ReferralRewardGrant>().AnyAsync(g => g.PeriodId == period.Id, ct)))
            throw new BusinessException("Kỳ hiện tại đã chốt hoặc có phần thưởng đã xác lập; không thể áp dụng thử.", 409);
        ReferralPeriod? parent = null;
        if (policy.PeriodType == ReferralProgramRules.MonthlyTop)
        {
            parent = await store.Set<ReferralPeriod>().SingleOrDefaultAsync(p => p.PeriodType == ReferralProgramRules.AnnualRank && p.Month == ReferralProgramRules.Year(now) && p.Status == "PUBLISHED", ct);
            if (parent is null) throw new BusinessException("Áp dụng chính sách Rank năm hiện tại trước khi thử Top tháng.", 409);
            if (period?.ParentAnnualId is { } originalParent && originalParent != parent.Id) throw new BusinessException("Kỳ tháng có dữ liệu liên kết năm khác; cần đối chiếu trước khi thay đổi.", 409);
        }
        var hydrated = await Hydrate(Read<ReferralConfigurationDto>(policy.ConfigurationJson), ct, policy.PeriodType, true);
        ReferralProgramRules.Validate(hydrated.Config, policy.PeriodType, true);
        var previous = await store.Set<ReferralPolicy>().SingleOrDefaultAsync(p => p.PeriodType == policy.PeriodType && p.Status == "ACTIVE", ct);
        var previousPeriodPolicy = period?.PolicyId;
        if (previous is not null) { previous.Status = "REPLACED"; previous.Revision++; await store.SaveChangesAsync(ct); }
        // Use the actual test activation time: old policy versions retain their original
        // boundary and remain unique. Normal scheduled publication still requires a boundary.
        policy.EffectiveFrom = now; policy.PublishedAt = now; policy.ActivatedAt = now; policy.Status = "ACTIVE"; policy.Revision++;
        policy.ConfigurationJson = Write(hydrated.Config with { Budget = policy.PeriodType == ReferralProgramRules.MonthlyTop ? ReferralProgramRules.MaximumLiability(hydrated.Config) : hydrated.Config.Budget });
        policy.VoucherSnapshotsJson = Write(hydrated.Snapshots);
        if (period is null)
        {
            period = new() { PeriodType = policy.PeriodType, Month = key, StartsAt = range.Start, EndsAt = range.End };
            store.Set<ReferralPeriod>().Add(period);
        }
        period.PolicyId = policy.Id; period.PolicyVersion = policy.Version; period.ParentAnnualId = parent?.Id;
        period.ConfigurationJson = policy.ConfigurationJson; period.VoucherSnapshotsJson = policy.VoucherSnapshotsJson;
        period.Status = "PUBLISHED"; period.PublishedAt ??= now; period.Revision++;
        Audit(actor, "TEST_APPLY_CURRENT_REFERRAL_POLICY", policy.Id, new { policy.Version, PeriodId = period.Id, PreviousPolicyId = previous?.Id, PreviousPeriodPolicyId = previousPeriodPolicy, PreservedEligibilityGate = period.PublishedAt });
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return PolicyDto(policy);
    }
}
