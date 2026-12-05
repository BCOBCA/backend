using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Fact]
    public async Task ReferralTemplateSearchPaginatesAndFiltersOnServerWithoutLoadingOwnedVouchers()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            for (var i = 0; i < 65; i++) db.Add(new Voucher { Code = $"SEARCH-{i:D3}", Description = "Search batch", Status = ReferralRewardDefaults.TemplateStatus, DiscountType = "FIXED", DiscountValue = 20000, ExpiresAt = DateTimeOffset.UtcNow.AddYears(1) });
            db.Add(new Voucher { Code = "SEARCH-OWNED", Description = "Search batch", RewardOwnerUserId = f.Buyer.Id, Status = "ACTIVE", DiscountType = "FIXED", DiscountValue = 20000, ExpiresAt = DateTimeOffset.UtcNow.AddYears(1) });
            db.Add(new Voucher { Code = "SEARCH-PUBLIC", Description = "Public batch", Status = "ACTIVE", DiscountType = "FIXED", DiscountValue = 20000, StartsAt = DateTimeOffset.UtcNow.AddDays(-1), ExpiresAt = DateTimeOffset.UtcNow.AddYears(1) });
            db.Add(new Voucher { Code = "SEARCH-EXPIRED", Description = "Public batch", Status = "ACTIVE", DiscountType = "FIXED", DiscountValue = 20000, StartsAt = DateTimeOffset.UtcNow.AddDays(-2), ExpiresAt = DateTimeOffset.UtcNow.AddDays(-1) });
            db.Add(new Voucher { Code = "SEARCH-LITERAL", Description = "Literal 50%_off", Status = ReferralRewardDefaults.TemplateStatus, DiscountType = "FIXED", DiscountValue = 20000, ExpiresAt = DateTimeOffset.UtcNow.AddYears(1) });
            await db.SaveChangesAsync(); var service = new ReferralService(f.Repo, ProductProgramConfig());
            var first = await service.SearchRewardTemplatesAsync(f.Admin.Id, new(Search: "search batch"), true, default);
            var second = await service.SearchRewardTemplatesAsync(f.Admin.Id, new(Page: 2, Search: "search batch"), true, default);
            Assert.Equal(65, first.TotalItems); Assert.Equal(20, first.Items.Count); Assert.Equal(20, second.Items.Count);
            Assert.Empty(first.Items.Select(v => v.Id).Intersect(second.Items.Select(v => v.Id)));
            var capped = await service.SearchRewardTemplatesAsync(f.Admin.Id, new(PageSize: 10000, Search: "Search batch"), true, default);
            Assert.Equal(50, capped.PageSize); Assert.Equal(50, capped.Items.Count);
            Assert.Empty((await service.SearchRewardTemplatesAsync(f.Admin.Id, new(Search: "public batch"), true, default)).Items);
            Assert.Single((await service.SearchRewardTemplatesAsync(f.Admin.Id, new(Search: "public batch"), false, default)).Items);
            Assert.Single((await service.SearchRewardTemplatesAsync(f.Admin.Id, new(Search: "%_off"), true, default)).Items);
            await Assert.ThrowsAsync<BusinessException>(() => service.SearchRewardTemplatesAsync(f.BuyerAccount.Id, new(), true, default));
        });
    }

    [Fact]
    public async Task ReferralCurrentTestImmediatelyChangesOpenRewardsAndPreservesQualificationAndClosedHistory()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var service = new ReferralService(f.Repo, ProductProgramConfig());
            var presets = await service.CreatePolicyPresetsAsync(f.Admin.Id, default);
            var annual = presets.Single(p => p.PeriodType == ReferralProgramRules.AnnualRank); var monthly = presets.Single(p => p.PeriodType == ReferralProgramRules.MonthlyTop);
            await service.ApplyPolicyToCurrentPeriodAsync(f.Admin.Id, annual.Id, annual.Revision, default);
            await service.ApplyPolicyToCurrentPeriodAsync(f.Admin.Id, monthly.Id, monthly.Revision, default); db.ChangeTracker.Clear();
            var current = await service.ProgramAsync(null, default, ReferralProgramRules.MonthlyTop);
            var owner = await AddProductAffiliate(db, "CURRENT-TEST");
            db.Add(new AffiliateReferral { ReferrerUserId = owner.User.Id, ReferredUserId = f.Buyer.Id, ReferralCode = owner.User.ReferralCode, Status = "QUALIFIED", QualifiedPeriodId = current.ParentAnnualId, QualifiedAt = DateTimeOffset.UtcNow, QualifiedOrderAmount = 200000 });
            var pastRange = ReferralProgramRules.Range(ReferralProgramRules.Month(current.StartsAt.AddMonths(-1)), ReferralProgramRules.MonthlyTop);
            var past = new ReferralPeriod { PeriodType = ReferralProgramRules.MonthlyTop, Month = ReferralProgramRules.Month(pastRange.Start), StartsAt = pastRange.Start, EndsAt = pastRange.End, Status = "CLOSED", ConfigurationJson = "{}" };
            db.Add(past); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var original = await db.Set<ReferralPeriod>().AsNoTracking().SingleAsync(p => p.Id == current.Id);
            var oldPolicy = await db.Set<ReferralPolicy>().AsNoTracking().SingleAsync(p => p.Id == monthly.Id);
            var revised = current.TopRewards.Select((top,i) => i == 0 ? top with { Reward = current.TopRewards[1].Reward, Rewards = null } : top).ToArray();
            var next = await service.SavePolicyAsync(f.Admin.Id, null, new(ReferralProgramRules.MonthlyTop, "Immediate changed reward", current.StartsAt, new(0, 0, 0, [], revised), "Test new Top 1", monthly.Id), default);
            var applied = await service.ChangePolicyStatusAsync(f.Admin.Id, next.Id, next.Revision, true, default);
            Assert.Equal("ACTIVE",applied.Status); db.ChangeTracker.Clear();
            var updated = await service.ProgramAsync(null, default, ReferralProgramRules.MonthlyTop);
            Assert.Equal(current.Id, updated.Id); Assert.Equal(400000, updated.TopRewards[0].Reward.Value); Assert.Equal(1, updated.ParticipantCount);
            var persisted = await db.Set<ReferralPeriod>().AsNoTracking().SingleAsync(p => p.Id == current.Id);
            Assert.Equal(original.PublishedAt, persisted.PublishedAt); Assert.Equal(next.Id, persisted.PolicyId);
            Assert.Equal(oldPolicy.ConfigurationJson, (await db.Set<ReferralPolicy>().AsNoTracking().SingleAsync(p => p.Id == monthly.Id)).ConfigurationJson);
            Assert.Equal("{}", (await db.Set<ReferralPeriod>().AsNoTracking().SingleAsync(p => p.Id == past.Id)).ConfigurationJson);
            Assert.Empty(await db.Set<ReferralRewardGrant>().ToArrayAsync());
        });
    }

    [Fact]
    public async Task ReferralCurrentTestRejectsMissingParentStaleRevisionAndClosedPeriods()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var service = new ReferralService(f.Repo, ProductProgramConfig()); var presets = await service.CreatePolicyPresetsAsync(f.Admin.Id, default);
            var annual = presets.Single(p => p.PeriodType == ReferralProgramRules.AnnualRank); var monthly = presets.Single(p => p.PeriodType == ReferralProgramRules.MonthlyTop);
            await Assert.ThrowsAsync<BusinessException>(() => service.ApplyPolicyToCurrentPeriodAsync(f.Admin.Id, monthly.Id, monthly.Revision, default)); db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(() => service.ApplyPolicyToCurrentPeriodAsync(f.BuyerAccount.Id, annual.Id, annual.Revision, default));
            await Assert.ThrowsAsync<BusinessException>(() => service.ApplyPolicyToCurrentPeriodAsync(f.Admin.Id, annual.Id, annual.Revision+1, default));
            var appliedAnnual = await service.ChangePolicyStatusAsync(f.Admin.Id, annual.Id, annual.Revision, true, default);
            Assert.Equal("ACTIVE",appliedAnnual.Status); db.ChangeTracker.Clear();
            var past = await service.SavePolicyAsync(f.Admin.Id,null,new(ReferralProgramRules.AnnualRank,"Past annual",annual.EffectiveFrom.AddYears(-1),annual.Configuration,"Past date"),default);
            await Assert.ThrowsAsync<BusinessException>(() => service.ChangePolicyStatusAsync(f.Admin.Id,past.Id,past.Revision,true,default)); db.ChangeTracker.Clear();
            var period = await db.Set<ReferralPeriod>().SingleAsync(p => p.PeriodType == ReferralProgramRules.AnnualRank); period.Status = "CLOSED"; period.ClosedAt = DateTimeOffset.UtcNow; await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var replacement = (await service.CreatePolicyPresetsAsync(f.Admin.Id, default)).Single(p => p.PeriodType == ReferralProgramRules.AnnualRank);
            await Assert.ThrowsAsync<BusinessException>(() => service.ApplyPolicyToCurrentPeriodAsync(f.Admin.Id, replacement.Id, replacement.Revision, default)); db.ChangeTracker.Clear();
            Assert.Equal("DRAFT", (await db.Set<ReferralPolicy>().SingleAsync(p => p.Id == replacement.Id)).Status);
            Assert.Equal(annual.Id, (await db.Set<ReferralPeriod>().SingleAsync()).PolicyId);
            var future = await service.ChangePolicyStatusAsync(f.Admin.Id,replacement.Id,replacement.Revision,true,default);
            Assert.Equal("SCHEDULED",future.Status);
        });
    }
}
