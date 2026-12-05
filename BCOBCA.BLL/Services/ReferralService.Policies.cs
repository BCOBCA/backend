using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class ReferralService
{
    private static ReferralPolicyDto PolicyDto(ReferralPolicy p) => new(p.Id, p.Name, p.PeriodType, p.Version, p.Status, p.EffectiveFrom, p.Revision, Read<ReferralConfigurationDto>(p.ConfigurationJson), p.Announcement, p.CreatedAt);
    public async Task<ReferralPoliciesDto> PoliciesAsync(Guid actor, CancellationToken ct)
    {
        await RequireAdmin(actor, ct);
        var rows = await store.Set<ReferralPolicy>().AsNoTracking().OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Version).ToArrayAsync(ct);
        return new(rows.Where(p => p.Status == "ACTIVE" && p.PeriodType == ReferralProgramRules.MonthlyTop).Select(PolicyDto).SingleOrDefault(),
            rows.Where(p => p.Status == "ACTIVE" && p.PeriodType == ReferralProgramRules.AnnualRank).Select(PolicyDto).SingleOrDefault(),
            rows.Where(p => p.Status == "SCHEDULED").Select(PolicyDto).ToArray(), rows.Select(PolicyDto).ToArray());
    }
    private static void ValidatePolicyInput(ReferralPolicyRequest input)
    {
        if (input.PeriodType is not (ReferralProgramRules.MonthlyTop or ReferralProgramRules.AnnualRank) || string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 200 || input.Announcement is null || input.Announcement.Length > 4000 || input.Configuration is null)
            throw new BusinessException("Thông tin chính sách không hợp lệ");
        ReferralProgramRules.Validate(input.Configuration, input.PeriodType);
        if (input.Configuration.TopRewards.Any(t => t.Reward is null)) throw new BusinessException("C?n voucher tham chi?u cho nh?m th??ng");
        var key = input.PeriodType == ReferralProgramRules.AnnualRank ? ReferralProgramRules.Year(input.EffectiveFrom) : ReferralProgramRules.Month(input.EffectiveFrom);
        if (ReferralProgramRules.Range(key, input.PeriodType).Start != input.EffectiveFrom) throw new BusinessException("Hiệu lực phải bắt đầu từ đầu kỳ theo giờ Việt Nam");
    }
    public async Task<ReferralPolicyDto> SavePolicyAsync(Guid actor, Guid? id, ReferralPolicyRequest input, CancellationToken ct)
    {
        await RequireAdmin(actor, ct); ValidatePolicyInput(input);
        await using var tx = await store.BeginTransactionAsync(ct);
        ReferralPolicy p;
        if (id is { } existing)
        {
            p = await store.Set<ReferralPolicy>().SingleOrDefaultAsync(p => p.Id == existing, ct) ?? throw new BusinessException("Không tìm thấy chính sách", 404);
            if (p.Status != "DRAFT" || p.Revision != input.ExpectedRevision || p.PeriodType != input.PeriodType) throw new BusinessException("Bản nháp đã thay đổi; vui lòng tải lại", 409);
            p.Revision++;
        }
        else
        {
            if (input.SourcePolicyId is { } source && !await store.Set<ReferralPolicy>().AnyAsync(p => p.Id == source && p.PeriodType == input.PeriodType, ct)) throw new BusinessException("Chính sách nguồn không hợp lệ");
            p = new() { PeriodType = input.PeriodType, Version = (await store.Set<ReferralPolicy>().Where(p => p.PeriodType == input.PeriodType).MaxAsync(p => (int?)p.Version, ct) ?? 0) + 1, CreatedBy = actor };
            store.Set<ReferralPolicy>().Add(p);
        }
        var hydrated = await Hydrate(input.Configuration, ct, p.PeriodType, true);
        p.Name = input.Name.Trim(); p.EffectiveFrom = input.EffectiveFrom.ToUniversalTime(); p.ConfigurationJson = Write(hydrated.Config); p.VoucherSnapshotsJson = Write(hydrated.Snapshots); p.Announcement = input.Announcement.Trim();
        Audit(actor, "SAVE_REFERRAL_POLICY", p.Id, new { p.Revision, p.Version, p.EffectiveFrom, Configuration = hydrated.Config });
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct); return PolicyDto(p);
    }
    public async Task<ReferralPolicyDto> ChangePolicyStatusAsync(Guid actor, Guid id, int expectedRevision, bool publication, CancellationToken ct)
    {
        await RequireAdmin(actor, ct);
        if (publication)
        {
            var draft = await store.Set<ReferralPolicy>().AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, ct);
            if (draft is not null)
            {
                var now = DateTimeOffset.UtcNow;
                var key = draft.PeriodType == ReferralProgramRules.AnnualRank ? ReferralProgramRules.Year(now) : ReferralProgramRules.Month(now);
                var start = ReferralProgramRules.Range(key, draft.PeriodType).Start;
                // Current-period publication temporarily follows the same immediate-test
                // path as the explicit action; it updates the open snapshot, not just a date.
                if (draft.EffectiveFrom >= start && draft.EffectiveFrom <= now)
                    return await ApplyPolicyToCurrentPeriodAsync(actor, id, expectedRevision, ct);
            }
        }
        await using var tx = await store.BeginTransactionAsync(ct);
        var p = await store.Set<ReferralPolicy>().SingleOrDefaultAsync(p => p.Id == id, ct) ?? throw new BusinessException("Không tìm thấy chính sách", 404);
        if (p.Revision != expectedRevision || (publication ? p.Status != "DRAFT" : p.Status is not ("DRAFT" or "SCHEDULED"))) throw new BusinessException("Trạng thái hoặc phiên bản đã thay đổi", 409);
        if (publication)
        {
            var now = DateTimeOffset.UtcNow;
            var currentKey = p.PeriodType == ReferralProgramRules.AnnualRank ? ReferralProgramRules.Year(now) : ReferralProgramRules.Month(now);
            if (p.EffectiveFrom < ReferralProgramRules.Range(currentKey, p.PeriodType).Start) throw new BusinessException("Không thể thay đổi chính sách của kỳ đã qua", 409);
            if (p.PeriodType == ReferralProgramRules.MonthlyTop && !await HasAnnualQualificationPolicy(p.EffectiveFrom, ct))
                throw new BusinessException("Cần công bố chính sách Rank năm tương ứng trước khi áp dụng Top tháng. Chính sách năm xác định điều kiện ghi nhận lượt hợp lệ.", 409);
            if (string.IsNullOrWhiteSpace(p.Announcement)) throw new BusinessException("Cần nội dung thông báo thay đổi chính sách");
            var hydrated = await Hydrate(Read<ReferralConfigurationDto>(p.ConfigurationJson), ct, p.PeriodType, true);
            ReferralProgramRules.Validate(hydrated.Config, p.PeriodType, true);
            if (await store.Set<ReferralPolicy>().AnyAsync(x => x.Id != id && x.PeriodType == p.PeriodType && x.EffectiveFrom == p.EffectiveFrom && x.Status != "DRAFT" && x.Status != "CANCELLED", ct)) throw new BusinessException("Đã có chính sách tại thời điểm này", 409);
            if (await store.Set<ReferralPeriod>().AnyAsync(x => x.PeriodType == p.PeriodType && x.StartsAt >= p.EffectiveFrom && x.Status != "DRAFT", ct)) throw new BusinessException("Kỳ đã công bố không thể thay đổi chính sách", 409);
            p.ConfigurationJson = Write(hydrated.Config with { Budget = p.PeriodType == ReferralProgramRules.MonthlyTop ? ReferralProgramRules.MaximumLiability(hydrated.Config) : hydrated.Config.Budget });
            p.VoucherSnapshotsJson = Write(hydrated.Snapshots); p.PublishedAt = now; p.Status = "SCHEDULED";
        }
        else p.Status = "CANCELLED";
        p.Revision++; Audit(actor, publication ? "PUBLISH_REFERRAL_POLICY" : "CANCEL_REFERRAL_POLICY", id, new { p.Version, p.EffectiveFrom, p.Announcement });
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct); return PolicyDto(p);
    }
    // Each invocation performs a bounded transition; serializable transactions and unique indexes
    // make competing workers retry safely using their next fresh dependency-injection scope.
    public async Task<bool> EnsurePolicyRuntimeAsync(CancellationToken ct)
    {
        await using var tx = await store.BeginTransactionAsync(ct); var now = DateTimeOffset.UtcNow;
        foreach (var type in new[] { ReferralProgramRules.AnnualRank, ReferralProgramRules.MonthlyTop })
        {
            if (!await store.Set<ReferralPolicy>().AnyAsync(p => p.PeriodType == type && p.PublishedAt != null && p.Status != "CANCELLED", ct))
            {
                var legacy = await store.Set<ReferralPeriod>().Where(p => p.PeriodType == type && p.PublishedAt != null && p.PublishedAt <= now && p.StartsAt <= now).OrderByDescending(p => p.StartsAt).FirstOrDefaultAsync(ct);
                if (legacy is not null)
                {
                    var key = type == ReferralProgramRules.AnnualRank ? ReferralProgramRules.Year(now) : ReferralProgramRules.Month(now);
                    var policy = new ReferralPolicy { Name = "Chính sách giới thiệu " + (type == ReferralProgramRules.AnnualRank ? "năm" : "tháng"), PeriodType = type, Version = (await store.Set<ReferralPolicy>().Where(p => p.PeriodType == type).MaxAsync(p => (int?)p.Version, ct) ?? 0) + 1, Status = "SCHEDULED", EffectiveFrom = ReferralProgramRules.Range(key, type).Start,
                        ConfigurationJson = legacy.ConfigurationJson, VoucherSnapshotsJson = legacy.VoucherSnapshotsJson, PublishedAt = now, Announcement = "Tiếp tục chính sách đã công bố; không ghi nhận hồi tố." };
                    store.Set<ReferralPolicy>().Add(policy); Audit(null, "BOOTSTRAP_REFERRAL_POLICY", policy.Id, new { SourcePeriodId = legacy.Id });
                    await store.SaveChangesAsync(ct); await tx.CommitAsync(ct); return true;
                }
            }
        }
        var annualPolicies = store.Set<ReferralPolicy>().Where(p => p.PeriodType == ReferralProgramRules.AnnualRank && p.PublishedAt != null && p.Status != "CANCELLED");
        var annualPeriods = store.Set<ReferralPeriod>().Where(p => p.PeriodType == ReferralProgramRules.AnnualRank && p.Status != "DRAFT");
        var due = await store.Set<ReferralPolicy>().Where(p => p.Status == "SCHEDULED" && p.EffectiveFrom <= now
            && (p.PeriodType != ReferralProgramRules.MonthlyTop || annualPolicies.Any(a => a.EffectiveFrom <= p.EffectiveFrom)
                || annualPeriods.Any(a => a.StartsAt <= p.EffectiveFrom && a.EndsAt > p.EffectiveFrom)))
            .OrderBy(p => p.EffectiveFrom).ThenBy(p => p.PeriodType).FirstOrDefaultAsync(ct);
        if (due is not null)
        {
            var previous = await store.Set<ReferralPolicy>().SingleOrDefaultAsync(p => p.PeriodType == due.PeriodType && p.Status == "ACTIVE", ct);
            if (previous is not null) { previous.Status = "REPLACED"; previous.Revision++; await store.SaveChangesAsync(ct); }
            due.Status = "ACTIVE"; due.ActivatedAt = now; due.Revision++; Audit(null, "ACTIVATE_REFERRAL_POLICY", due.Id, new { due.Version, due.EffectiveFrom });
            await store.SaveChangesAsync(ct); await tx.CommitAsync(ct); return true;
        }
        // Old versions remain eligible for catch-up of periods that were missed during downtime.
        foreach (var type in new[] { ReferralProgramRules.AnnualRank, ReferralProgramRules.MonthlyTop })
        {
            var policies = await store.Set<ReferralPolicy>().Where(p => p.PeriodType == type && p.PublishedAt != null && (p.Status == "ACTIVE" || p.Status == "REPLACED")).OrderBy(p => p.EffectiveFrom).ToArrayAsync(ct);
            if (policies.Length == 0) continue;
            var cursor = policies[0].EffectiveFrom;
            // At most 1200 boundary probes per tick, bounded even with malformed legacy data.
            for (var probe = 0; probe < 1200 && cursor <= now; probe++)
            {
                var key = type == ReferralProgramRules.AnnualRank ? ReferralProgramRules.Year(cursor) : ReferralProgramRules.Month(cursor);
                var range = ReferralProgramRules.Range(key, type);
                var period = await store.Set<ReferralPeriod>().SingleOrDefaultAsync(p => p.PeriodType == type && p.Month == key, ct);
                if (period is null || period.Status == "DRAFT")
                {
                    var policy = policies.Last(p => p.EffectiveFrom <= cursor);
                    var parent = type == ReferralProgramRules.MonthlyTop ? await store.Set<ReferralPeriod>().SingleOrDefaultAsync(p => p.PeriodType == ReferralProgramRules.AnnualRank && p.Month == key.Substring(0, 4) && p.Status != "DRAFT", ct) : null;
                    if (type == ReferralProgramRules.MonthlyTop && parent is null) { cursor = range.End; continue; }
                    if (period is null) { period = new() { Month = key, PeriodType = type, StartsAt = range.Start, EndsAt = range.End }; store.Set<ReferralPeriod>().Add(period); }
                    period.PolicyId = policy.Id; period.PolicyVersion = policy.Version; period.ParentAnnualId = parent?.Id;
                    period.ConfigurationJson = policy.ConfigurationJson; period.VoucherSnapshotsJson = policy.VoucherSnapshotsJson;
                    period.Status = "PUBLISHED"; period.PublishedAt = policy.PublishedAt > range.Start ? policy.PublishedAt : range.Start; period.Revision++;
                    Audit(null, "AUTO_PUBLISH_REFERRAL_PERIOD", period.Id, new { policy.Id, policy.Version, key });
                    await store.SaveChangesAsync(ct); await tx.CommitAsync(ct); return true;
                }
                cursor = range.End;
            }
        }
        // Deliver at most 200 notifications per transaction. Existence checks are protected by
        // serializable isolation; restart after failures never duplicates committed deliveries.
        var published = await store.Set<ReferralPolicy>().Where(p => p.PublishedAt != null && p.Status != "CANCELLED").OrderBy(p => p.CreatedAt).ToArrayAsync(ct);
        foreach (var policy in published)
        foreach (var activated in new[] { false, true })
        {
            if (activated && policy.ActivatedAt is null) continue;
            // Activation is only announced after a usable period actually exists. Older
            // monthly policies may already be ACTIVE despite a missing annual parent.
            if (activated && !await store.Set<ReferralPeriod>().AnyAsync(p => p.PeriodType == policy.PeriodType && p.Status != "DRAFT"
                && (p.PolicyId == policy.Id || p.PolicyId == null && p.StartsAt == policy.EffectiveFrom && p.ConfigurationJson == policy.ConfigurationJson), ct)) continue;
            var eventType = activated ? "REFERRAL_POLICY_ACTIVE" : "REFERRAL_POLICY_PUBLISHED";
            var accounts = await store.Set<Account>().Where(a => a.Status == 1 && !a.IsDeleted && a.CreatedAt <= (activated ? policy.ActivatedAt : policy.PublishedAt)
                && !store.Set<Notification>().Any(n => n.RecipientAccountId == a.Id && n.TargetId == policy.Id && n.Type == eventType)).OrderBy(a => a.Id).Select(a => a.Id).Take(200).ToArrayAsync(ct);
            foreach (var account in accounts) store.Set<Notification>().Add(new() { RecipientAccountId = account, Type = eventType, Title = activated ? "Chính sách giới thiệu có hiệu lực" : "Chính sách giới thiệu mới", Body = $"{policy.Name} v{policy.Version}: {policy.Announcement}. Áp dụng từ {policy.EffectiveFrom.ToOffset(TimeSpan.FromHours(7)):dd/MM/yyyy}.", TargetType = "ReferralPolicy", TargetId = policy.Id, CreatedAt = now });
            if (accounts.Length > 0) { await store.SaveChangesAsync(ct); await tx.CommitAsync(ct); return true; }
        }
        return false;
    }

    private async Task<bool> HasAnnualQualificationPolicy(DateTimeOffset at, CancellationToken ct)
        => await store.Set<ReferralPolicy>().AnyAsync(p => p.PeriodType == ReferralProgramRules.AnnualRank && p.PublishedAt != null && p.Status != "CANCELLED" && p.EffectiveFrom <= at, ct)
            || await store.Set<ReferralPeriod>().AnyAsync(p => p.PeriodType == ReferralProgramRules.AnnualRank && p.Status != "DRAFT" && p.StartsAt <= at && p.EndsAt > at, ct);
}
