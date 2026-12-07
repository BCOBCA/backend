using BCOBCA.BLL.Common;
using Xunit;
using Microsoft.Extensions.Configuration;

namespace BCOBCA.Tests;

public sealed class AffiliateV2RulesTests
{
    [Fact]
    public void OneDongAffiliateBasisHasNoMinimumOrderThreshold()
    {
        var amounts = AffiliateV2Rules.Calculate(1m, 0m, .1m, .05m);
        Assert.Equal(1m, amounts.BaseAmount);
        Assert.Equal(.1m, amounts.ShopAmount);
        Assert.Equal(.05m, amounts.PlatformAmount);
    }
    [Fact]
    public void ProductProgramIsOpenByDefaultAndRespectsExplicitLegacyCutovers()
    {
        var empty = new ConfigurationBuilder().Build();
        Assert.True(AffiliateV2Rules.Active(empty, DateTimeOffset.UtcNow));
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Affiliate:V2:EffectiveAt"] = "2027-01-01T00:00:00Z" }).Build();
        Assert.False(AffiliateV2Rules.Active(config, new DateTimeOffset(2026, 12, 31, 23, 59, 59, TimeSpan.Zero)));
        Assert.True(AffiliateV2Rules.Active(config, new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero)));
    }
    [Fact]
    public void VoucherFundingAndShopCostBalanceTheRequestedExample()
    {
        var quote = AffiliateV2Rules.Calculate(850000m, 50000m, .10m, .05m);
        Assert.Equal(900000m, quote.BaseAmount);
        Assert.Equal(90000m, quote.ShopAmount);
        Assert.Equal(45000m, quote.PlatformAmount);
        Assert.Equal(135000m, quote.TotalAmount);
        Assert.Equal(765000m, quote.BaseAmount - 45000m - quote.ShopAmount);
        Assert.Equal(850000m + 50000m + quote.PlatformAmount,
            765000m + quote.TotalAmount + 45000m);
    }

    [Theory]
    [InlineData(0, 0)] [InlineData(.1501, 0)] [InlineData(.1, .1001)] [InlineData(-.1, 0)]
    public void InvalidShopOrPlatformRatesAreRejected(decimal shop, decimal platform)
        => Assert.Throws<BusinessException>(() => AffiliateV2Rules.Calculate(100m, 0m, shop, platform));

    [Fact]
    public void CommissionDoesNotDeductPlatformVoucherOrShippingAndRoundsEachSource()
    {
        var quote = AffiliateV2Rules.Calculate(89.99m, 10m, .15m, .1m, 5m);
        Assert.Equal(99.99m, quote.BaseAmount);
        Assert.Equal(15m, quote.ShopAmount);
        Assert.Equal(5m, quote.PlatformAmount);
    }

    [Fact]
    public void RefundRemaindersNeverExceedOriginalSourceAmounts()
    {
        var shop = AffiliateV2Rules.Refund(10m, 3, 0, 1);
        var second = AffiliateV2Rules.Refund(10m, 3, 1, 1);
        var third = AffiliateV2Rules.Refund(10m, 3, 2, 1);
        Assert.Equal(10m, shop + second + third);
    }
}
