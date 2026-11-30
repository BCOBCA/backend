using BCOBCA.BLL.Common;
using Xunit;

namespace BCOBCA.Tests;

public sealed class MarketplaceMoneyRulesTests
{
    [Fact]
    public void PartialQuantityRefundsConserveOriginalDiscountedMoney()
    {
        var first = MarketplaceMoneyRules.QuantityRefund(100m,3,0,1);
        var second = MarketplaceMoneyRules.QuantityRefund(100m,3,1,1);
        var last = MarketplaceMoneyRules.QuantityRefund(100m,3,2,1);
        Assert.Equal(100m,first+second+last);
        Assert.Equal(33.34m,second);
        Assert.Throws<BusinessException>(() => MarketplaceMoneyRules.QuantityRefund(100m,3,2,2));
        Assert.Throws<BusinessException>(() => MarketplaceMoneyRules.QuantityRefund(100m,3,0,0));
    }
    [Fact]
    public void CarrierCodIsRemittedGrossAndFeesRemainPayableSeparately()
    {
        var batch = MarketplaceMoneyRules.CarrierCash(10000000m,1500000m,8500000m);
        Assert.Equal(0m,batch.Offset);Assert.Equal(10000000m,batch.ExpectedCash);Assert.Equal(-1500000m,batch.Difference);Assert.Equal(1500000m,batch.UnpaidFees);
        var debt = MarketplaceMoneyRules.CarrierCash(100000m,150000m,0m);
        Assert.Equal(0m,debt.Offset);Assert.Equal(150000m,debt.UnpaidFees);Assert.Equal(100000m,debt.ExpectedCash);
        Assert.NotEqual(0m,MarketplaceMoneyRules.CarrierCash(100000m,10000m,80000m).Difference);
    }
    [Theory]
    [InlineData(20000,50000,0,30000)]
    [InlineData(475000,30000,445000,0)]
    public void NegativeAvailableIsExposedAsDebt(decimal credits,decimal debits,decimal available,decimal debt)
    {
        var balance = MarketplaceMoneyRules.Balance(credits-debits);
        Assert.Equal(available,balance.Available);Assert.Equal(debt,balance.Debt);
    }
}
