using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using Xunit;

namespace BCOBCA.Tests;

public sealed class ReferralProgramRulesTests
{
    private static ReferralConfigurationDto Configuration => new(0, 1000000, 100,
        Enumerable.Range(1, 5).Select((rank, i) => new ReferralRankDto(rank, new[] { "Đồng", "Bạc", "Vàng", "Bạch kim", "Kim cương" }[i], new[] { 0, 10, 30, 60, 100 }[i], "medal", "#D32630", null)).ToArray(), []);

    [Fact]
    public void VietnamMidnightBelongsToNextCalendarMonth()
    {
        Assert.Equal("2027-01", ReferralProgramRules.Month(new DateTimeOffset(2026, 12, 31, 17, 0, 0, TimeSpan.Zero)));
        var range = ReferralProgramRules.Range("2027-01");
        Assert.Equal(new DateTimeOffset(2026, 12, 31, 17, 0, 0, TimeSpan.Zero), range.Start);
        Assert.Equal(new DateTimeOffset(2027, 1, 31, 17, 0, 0, TimeSpan.Zero), range.End);
        Assert.Throws<BusinessException>(() => ReferralProgramRules.Range("2026-13"));
    }

    [Fact]
    public void RankAndTopRewardsStackIndependentlyButNotLowerRanks()
    {
        var reward = new ReferralRewardDto(Guid.NewGuid(), "Voucher", 1000, 2, 30, 1);
        var config = Configuration with { Ranks = Configuration.Ranks.Select(r => r with { Reward = r.Rank >= 2 ? reward : null }).ToArray(), TopRewards = [new(Guid.NewGuid(), "Top", 1, 3, 1, reward)] };
        Assert.Null(ReferralProgramRules.Rewards(config, 0, null).Top);
        Assert.Null(ReferralProgramRules.Rewards(config, 0, null).Rank);
        Assert.Equal((reward, reward), ReferralProgramRules.Rewards(config, 30, 1));
        Assert.Equal((reward, (ReferralRewardDto?)null), ReferralProgramRules.Rewards(config, 30, 10));
        Assert.Equal(((ReferralRewardDto?)null, reward), ReferralProgramRules.Rewards(config, 1, 1));
    }

    [Fact]
    public void OverlappingTopRangesAndUnsafeConfigurationAreRejected()
    {
        var reward = new ReferralRewardDto(Guid.NewGuid(), "Voucher", 1000, 1, 30, 1);
        Assert.Throws<BusinessException>(() => ReferralProgramRules.Validate(Configuration with { TopRewards = [new(Guid.NewGuid(), "A", 1, 3, 1, reward), new(Guid.NewGuid(), "B", 3, 10, 1, reward)] }));
        Assert.Throws<BusinessException>(() => ReferralProgramRules.Validate(Configuration with { MaximumParticipants = 0 }));
        Assert.Throws<BusinessException>(() => ReferralProgramRules.Validate(Configuration with { Ranks = Configuration.Ranks.Take(4).ToArray() }));
        Assert.Throws<BusinessException>(() => ReferralProgramRules.Validate(Configuration with { Ranks = [null!, .. Configuration.Ranks.Skip(1)] }));
        Assert.Throws<BusinessException>(() => ReferralProgramRules.Validate(Configuration with { TopRewards = [null!] }));
        ReferralProgramRules.Validate(Configuration);
    }

    [Fact]
    public void PublicationReservesWorstCaseRankAndTopLiability()
    {
        var reward = new ReferralRewardDto(Guid.NewGuid(), "Voucher", 1000, 2, 30, 1);
        var config = Configuration with { Ranks = Configuration.Ranks.Select(r => r with { Reward = r.Rank == 5 ? reward : null }).ToArray(), TopRewards = [new(Guid.NewGuid(), "Top", 1, 3, 1, reward)] };
        Assert.Equal(206000m, ReferralProgramRules.MaximumLiability(config));
    }
}
