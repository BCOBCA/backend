using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Fact]
    public async Task ReferralInlineDefinitionsStoreDistinctFrozenTermsWithoutCreatingCatalogVouchers()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var service = new ReferralService(f.Repo, ProductProgramConfig());
            var originalVoucherCount = await db.Vouchers.CountAsync();
            var key = ReferralProgramRules.Month(DateTimeOffset.UtcNow); var range = ReferralProgramRules.Range(key,ReferralProgramRules.MonthlyTop);
            var fixedReward = new ReferralRewardDto(Guid.Empty,"Nhận 20k",999999,2,30,1,0,"FIXED",20000,IsInline: true);
            var percentReward = new ReferralRewardDto(Guid.Empty,"Giảm 10%",999999,1,60,1,100000,"PERCENT",10,30000,IsInline: true);
            var top = new ReferralTopRewardDto(Guid.NewGuid(),"Top 1–50",1,50,1,fixedReward with { DiscountValue = 10000,Name = "Obsolete compatibility value" },[fixedReward,percentReward]);
            var draft = await service.SavePolicyAsync(f.Admin.Id,null,new(ReferralProgramRules.MonthlyTop,"Inline",range.Start,new(0,0,0,[],[top]),"Inline configured"),default);
            var rewards = draft.Configuration.TopRewards.Single().Rewards!;
            Assert.Equal(new decimal[] { 20000,30000 },rewards.Select(r => r.Value));
            Assert.All(rewards,r => { Assert.True(r.IsInline); Assert.Equal(Guid.Empty,r.VoucherId); Assert.NotNull(r.DefinitionId); });
            Assert.Equal(2,rewards.Select(r => r.DefinitionId).Distinct().Count());
            Assert.Equal(rewards[0],draft.Configuration.TopRewards.Single().Reward);
            var annual = (await service.CreatePolicyPresetsAsync(f.Admin.Id,default)).Single(p => p.PeriodType == ReferralProgramRules.AnnualRank);
            await service.ApplyPolicyToCurrentPeriodAsync(f.Admin.Id,annual.Id,annual.Revision,default);
            await service.ApplyPolicyToCurrentPeriodAsync(f.Admin.Id,draft.Id,draft.Revision,default);
            var program = await service.ProgramAsync(null,default,ReferralProgramRules.MonthlyTop);
            var detail = System.Text.Json.JsonSerializer.SerializeToElement(await service.PeriodDetailAsync(f.Admin.Id,program.Id!.Value,default),new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
            Assert.Equal(3500000,detail.GetProperty("stats").GetProperty("topBudget").GetDecimal());
            Assert.Equal(originalVoucherCount,await db.Vouchers.CountAsync());
            Assert.False(db.Database.HasPendingModelChanges());
        });
    }

    [Fact]
    public async Task ReferralInlineDefinitionsRejectInvalidConditionsWithoutCreatingVouchers()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(); var service = new ReferralService(f.Repo,ProductProgramConfig());
            var reward = new ReferralRewardDto(Guid.Empty,"Bad percent",0,1,30,1,0,"PERCENT",10,0,IsInline: true);
            var originalVoucherCount = await db.Vouchers.CountAsync();
            var top = new ReferralTopRewardDto(Guid.NewGuid(),"Top 1–50",1,50,1,reward);
            var range = ReferralProgramRules.Range(ReferralProgramRules.Month(DateTimeOffset.UtcNow),ReferralProgramRules.MonthlyTop);
            await Assert.ThrowsAsync<BusinessException>(() => service.SavePolicyAsync(f.Admin.Id,null,new(ReferralProgramRules.MonthlyTop,"Invalid",range.Start,new(0,0,0,[],[top]),"Invalid definition"),default));
            Assert.Equal(originalVoucherCount,await db.Vouchers.CountAsync());
        });
    }
}
