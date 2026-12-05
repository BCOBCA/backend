using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class ReferralService
{
    public async Task<IReadOnlyList<ReferralPolicyDto>> CreatePolicyPresetsAsync(Guid actor, CancellationToken ct)
    {
        await RequireAdmin(actor, ct);
        await using var tx = await store.BeginTransactionAsync(ct);
        var result = new List<ReferralPolicyDto>();
        var now = DateTimeOffset.UtcNow;
        foreach (var type in new[] { ReferralProgramRules.AnnualRank, ReferralProgramRules.MonthlyTop })
        {
            var name = type == ReferralProgramRules.AnnualRank ? "Chính sách Rank cuối năm" : "Chính sách Top 50 hàng tháng";
            var draft = await store.Set<ReferralPolicy>().Where(p => p.PeriodType == type && p.Name == name && p.Status == "DRAFT").OrderByDescending(p => p.Version).FirstOrDefaultAsync(ct);
            if (draft is not null) { result.Add(PolicyDto(draft)); continue; }
            static ReferralRewardDto Inline(ReferralRewardDto reward) => reward with { IsInline = true, VoucherId = Guid.Empty, DefinitionId = null };
            var defaults = type == ReferralProgramRules.AnnualRank ? ReferralRewardDefaults.Annual() : ReferralRewardDefaults.Monthly();
            var config = defaults with
            {
                Ranks = defaults.Ranks.Select(rank => rank with { Reward = rank.Reward is { } reward ? Inline(reward) : null, Rewards = rank.Rewards?.Select(Inline).ToArray() }).ToArray(),
                TopRewards = defaults.TopRewards.Select(top => top with { Reward = Inline(top.Reward), Rewards = top.Rewards?.Select(Inline).ToArray() }).ToArray()
            };
            var hydrated = await Hydrate(config, ct, type, true);
            var key = type == ReferralProgramRules.AnnualRank ? ReferralProgramRules.Year(now) : ReferralProgramRules.Month(now);
            var range = ReferralProgramRules.Range(key, type);
            var published = await store.Set<ReferralPolicy>().AnyAsync(p => p.PeriodType == type && p.PublishedAt != null && p.Status != "CANCELLED", ct);
            var latestPolicy = await store.Set<ReferralPolicy>().Where(p => p.PeriodType == type && p.PublishedAt != null && p.Status != "CANCELLED").MaxAsync(p => (DateTimeOffset?)p.EffectiveFrom, ct);
            var latestPeriod = await store.Set<ReferralPeriod>().Where(p => p.PeriodType == type && p.Status != "DRAFT").MaxAsync(p => (DateTimeOffset?)p.EndsAt, ct);
            var effective = published ? range.End : range.Start;
            if (latestPolicy is { } scheduled && scheduled >= effective) effective = type == ReferralProgramRules.AnnualRank ? scheduled.AddYears(1) : scheduled.AddMonths(1);
            if (latestPeriod is { } periodEnd && periodEnd > effective) effective = periodEnd;
            var policy = new ReferralPolicy
            {
                Name = name, PeriodType = type, CreatedBy = actor,
                Version = (await store.Set<ReferralPolicy>().Where(p => p.PeriodType == type).MaxAsync(p => (int?)p.Version, ct) ?? 0) + 1,
                EffectiveFrom = effective, ConfigurationJson = Write(hydrated.Config), VoucherSnapshotsJson = Write(hydrated.Snapshots),
                Announcement = type == ReferralProgramRules.AnnualRank ? "Áp dụng bộ voucher thưởng theo 5 hạng Đồng, Bạc, Vàng, Bạch kim và Kim cương." : "Áp dụng bộ voucher thưởng cho Top 50 lượt giới thiệu hợp lệ hàng tháng."
            };
            store.Set<ReferralPolicy>().Add(policy);
            Audit(actor, "CREATE_REFERRAL_POLICY_PRESET", policy.Id, new { policy.Version, policy.PeriodType, policy.EffectiveFrom });
            await store.SaveChangesAsync(ct);
            result.Add(PolicyDto(policy));
        }
        await tx.CommitAsync(ct);
        return result;
    }
}
