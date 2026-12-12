using BCOBCA.BLL.Common;
using Xunit;

namespace BCOBCA.Tests;

public sealed class PlatformWalletRulesTests
{
    [Theory]
    [InlineData("FIXED", 20000, null, 100, 2000000)]
    [InlineData("PERCENT", 10, 50000, 100, 5000000)]
    [InlineData("SHIPPING", 30000, 20000, 100, 2000000)]
    public void BudgetUsesMaximumExposure(string kind, int value, int? maximum, int count, int expected)
        => Assert.Equal(expected, PlatformWalletRules.VoucherBudget(kind, value, maximum, count));

    [Fact]
    public void UnlimitedAndUncappedPercentageCannotBeIssued()
    {
        Assert.Throws<BusinessException>(() => PlatformWalletRules.VoucherBudget("FIXED", 20000, null, null));
        Assert.Throws<BusinessException>(() => PlatformWalletRules.VoucherBudget("PERCENT", 20, null, 100));
        Assert.Throws<BusinessException>(() => PlatformWalletRules.Amount(0.5m));
    }

    [Fact]
    public void ExpiryReleasesUnusedCapacityButKeepsOpenOrderExposure()
    {
        Assert.Equal(1820000, PlatformWalletRules.RequiredVoucherHold(20000, 100, 10, 20000, true));
        Assert.Equal(20000, PlatformWalletRules.RequiredVoucherHold(20000, 100, 10, 20000, false));
        Assert.Equal(0, PlatformWalletRules.RequiredVoucherHold(20000, 100, 10, 0, false));
    }
}
