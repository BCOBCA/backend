using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using Xunit;

namespace BCOBCA.Tests;

public sealed class ReferralAnnualRulesTests
{
    [Theory]
    [InlineData(new int[] { 800, 700, 650, 620, 610, 600 }, new int[] { 5, 4, 3, 2, 1, 0 })]
    [InlineData(new int[] { 599, 299, 149, 49, 9 }, new int[] { 4, 3, 2, 1, 0 })]
    [InlineData(new int[] { 600 }, new int[] { 5 })]
    [InlineData(new int[] { 10, 10 }, new int[] { 1, 0 })]
    public void AnnualRanksAssignOnePersonPerRankInStandingOrder(int[] counts, int[] expected)
    {
        Assert.Equal(expected, ReferralProgramRules.AnnualPlacements(ReferralRewardDefaults.Annual(), counts).Select(r => r.Rank));
    }

    [Fact]
    public void AnnualRangeResetsAtVietnamNewYearAndMonthlyTopHasItsOwnRange()
    {
        var year = ReferralProgramRules.Range("2026", "ANNUAL_RANK");
        Assert.Equal(new DateTimeOffset(2025, 12, 31, 17, 0, 0, TimeSpan.Zero), year.Start);
        Assert.Equal(new DateTimeOffset(2026, 12, 31, 17, 0, 0, TimeSpan.Zero), year.End);
        Assert.Equal(year.End, ReferralProgramRules.Range("2027", "ANNUAL_RANK").Start);
        Assert.Equal(year.End, ReferralProgramRules.Range("2026-12", "MONTHLY_TOP").End);
        Assert.Throws<BusinessException>(() => ReferralProgramRules.Range("2026-12", "ANNUAL_RANK"));
        Assert.Throws<BusinessException>(() => ReferralProgramRules.Range("2026", "MONTHLY_TOP"));
    }

    [Fact]
    public void MonthlyTopRequiresCoverageOfFiftyAndCannotHaveRankRewards()
    {
        var reward = new ReferralRewardDto(Guid.NewGuid(), "Voucher", 1000, 1, 30, 1);
        var top = new ReferralTopRewardDto(Guid.NewGuid(), "Top1–50", 1, 50, 1, reward);
        var monthly = new ReferralConfigurationDto(0, 50000, 0, [], [top]);
        ReferralProgramRules.Validate(monthly, "MONTHLY_TOP", true);
        Assert.Equal(50000, ReferralProgramRules.MaximumLiability(monthly));
        Assert.Throws<BusinessException>(() => ReferralProgramRules.Validate(monthly with { TopRewards = [top with { ToPosition = 51 }] }, "MONTHLY_TOP", true));
        Assert.Throws<BusinessException>(() => ReferralProgramRules.Validate(monthly with { TopRewards = [top with { FromPosition = 2 }] }, "MONTHLY_TOP", true));
        Assert.Throws<BusinessException>(() => ReferralProgramRules.Validate(monthly with { Ranks = [new(1,"Rank",0,"medal","#000",reward)] }, "MONTHLY_TOP"));
        ReferralProgramRules.Validate(monthly with { TopRewards = [] }, "MONTHLY_TOP");
    }

    [Fact]
    public void AnnualRanksHaveIndependentLiabilityAndNoMonthlyTopAwards()
    {
        var reward = new ReferralRewardDto(Guid.NewGuid(), "Annual voucher", 2000, 2, 30, 1);
        var ranks = Enumerable.Range(1, 5).Select(i => new ReferralRankDto(i,"Rank"+i,i,"medal","#000",null,[reward with { MinSuccessfulReferrals = i }])).ToArray();
        var annual = new ReferralConfigurationDto(10000, 0, 0, ranks, []);
        ReferralProgramRules.Validate(annual, "ANNUAL_RANK", true);
        Assert.Equal(0, ReferralProgramRules.MaximumLiability(annual));
        Assert.Equal(0, ReferralProgramRules.Rank(annual, 0).Rank);
        Assert.Equal(5, ReferralProgramRules.Rank(annual, 5).Rank);
        Assert.Equal(4000, ReferralProgramRules.RewardItems(ReferralProgramRules.Rank(annual, 5)).Sum(r => r.Value * r.Quantity));
        Assert.Throws<BusinessException>(() => ReferralProgramRules.Validate(annual with { TopRewards = [new(Guid.NewGuid(),"Top",1,1,1,reward)] }, "ANNUAL_RANK"));
    }
}
