using BCOBCA.BLL.Common;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Fact]
    public async Task PolicyPresetsCreateInlineReusableDraftsWithoutCreatingVouchersOrActivatingRewards()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var service = new ReferralService(f.Repo, ProductProgramConfig());
            var originalVoucherCount = await db.Vouchers.CountAsync();
            var drafts = await service.CreatePolicyPresetsAsync(f.Admin.Id, default);
            Assert.Equal(2, drafts.Count); Assert.All(drafts, p => Assert.Equal("DRAFT", p.Status));
            var annual = drafts.Single(p => p.PeriodType == ReferralProgramRules.AnnualRank);
            var month = drafts.Single(p => p.PeriodType == ReferralProgramRules.MonthlyTop);
            Assert.Equal(500000, month.Configuration.TopRewards[0].Reward.Value);
            Assert.Equal(50000, month.Configuration.TopRewards[^1].Reward.Value);
            Assert.Equal(5, annual.Configuration.Ranks.Count);
            Assert.Equal(600, annual.Configuration.Ranks[^1].MinSuccessfulReferrals);
            Assert.Equal(14, annual.Configuration.Ranks[^1].Rewards!.Sum(r => r.Quantity));
            Assert.All(annual.Configuration.Ranks.SelectMany(r => r.Rewards!), r => Assert.Equal(r.Value * 2, r.MinOrderAmount));
            Assert.All(month.Configuration.TopRewards, top => Assert.Equal(0, top.Reward.MinOrderAmount));
            var templates = await db.Set<Voucher>().Where(v => v.Status == ReferralRewardDefaults.TemplateStatus).ToArrayAsync();
            Assert.Empty(templates); Assert.Equal(originalVoucherCount, await db.Vouchers.CountAsync());
            Assert.All(annual.Configuration.Ranks.SelectMany(r => r.Rewards!), r => { Assert.True(r.IsInline); Assert.NotNull(r.DefinitionId); });
            Assert.Empty(await db.Set<ReferralPeriod>().ToArrayAsync()); Assert.Empty(await db.Set<ReferralRewardGrant>().ToArrayAsync());
            Assert.Empty(await db.Set<Notification>().Where(n => n.TargetType == "ReferralPolicy").ToArrayAsync());
            await service.SavePolicyAsync(f.Admin.Id, month.Id, new(month.PeriodType, month.Name, month.EffectiveFrom, month.Configuration with { MinOrderAmount = 12345 }, "Edited draft", ExpectedRevision: month.Revision), default);
            db.ChangeTracker.Clear();
            var repeated = await service.CreatePolicyPresetsAsync(f.Admin.Id, default);
            Assert.Equal(drafts.Select(p => p.Id).Order(), repeated.Select(p => p.Id).Order());
            Assert.Equal(12345, repeated.Single(p => p.Id == month.Id).Configuration.MinOrderAmount);
            Assert.Equal(originalVoucherCount, await db.Vouchers.CountAsync());
        });
    }

    [Fact]
    public async Task PolicyPresetsRequireAdminAndPreservePublishedPeriods()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var (service, yearId, template) = await NewReferralYearAsync(db, f);
            var monthId = await NewReferralTopMonthAsync(service, f, template);
            await Assert.ThrowsAsync<BusinessException>(() => service.CreatePolicyPresetsAsync(f.BuyerAccount.Id, default));
            var before = await db.Set<ReferralPeriod>().AsNoTracking().ToDictionaryAsync(p => p.Id, p => p.ConfigurationJson);
            var drafts = await service.CreatePolicyPresetsAsync(f.Admin.Id, default);
            var year = await db.Set<ReferralPeriod>().AsNoTracking().SingleAsync(p => p.Id == yearId);
            var month = await db.Set<ReferralPeriod>().AsNoTracking().SingleAsync(p => p.Id == monthId);
            Assert.Equal(before[yearId], year.ConfigurationJson); Assert.Equal(before[monthId], month.ConfigurationJson);
            Assert.True(drafts.Single(p => p.PeriodType == ReferralProgramRules.AnnualRank).EffectiveFrom >= year.EndsAt);
            Assert.True(drafts.Single(p => p.PeriodType == ReferralProgramRules.MonthlyTop).EffectiveFrom >= month.EndsAt);
            Assert.All(drafts, p => Assert.Equal("DRAFT", p.Status));
        });
    }
}
