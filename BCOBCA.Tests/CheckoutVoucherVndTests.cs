using BCOBCA.BLL.Common;
using BCOBCA.DAL.Entities;
using Xunit;

namespace BCOBCA.Tests;

public sealed class CheckoutVoucherVndTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 0, 0, 0, TimeSpan.Zero);
    private static OrderItem Line(Guid shop, decimal price) => new() { StoreId = shop, ProductId = Guid.NewGuid(), VariantId = Guid.NewGuid(), Quantity = 1, UnitPrice = price, TotalPrice = price };
    private static CheckoutVoucherContext Coupon(string code, string type, decimal value, Guid? shop = null, decimal? cap = null)
        => new(new Voucher { Code = code, StoreId = shop, DiscountType = type, DiscountValue = value, MaxDiscount = cap,
            Status = "ACTIVE", StartsAt = Now.AddDays(-1), ExpiresAt = Now.AddDays(1), PerUserLimit = 1 }, [], 0, 0, true);

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void PercentageSavingsAreWholeVndForAutomaticAndExplicitSelection(bool shopVoucher, bool automatic)
    {
        var shop = Guid.NewGuid(); var line = Line(shop, 100001);
        var coupon = Coupon("PERCENT", "PERCENT", 10, shopVoucher ? shop : null);
        var result = StoreVoucherPricing.Apply([line], [coupon], new Dictionary<Guid, Guid>(), new Dictionary<Guid, decimal> { [shop] = 20000 },
            1, automatic ? [] : [coupon.Voucher.Code], automatic, true, Now);

        Assert.Equal(10000m, Assert.Single(result.Applied).Option.DiscountAmount);
        Assert.Equal(10000m, line.DiscountAmount);
        Assert.Equal(90001m, line.TotalPrice);
        Assert.Equal(shopVoucher ? 0m : 10000m, line.PlatformVoucherSubsidy);
        Assert.Equal(10000m, Assert.Single(result.Options).DiscountAmount);
    }

    [Theory]
    [InlineData("FIXED", 10000.50, null, 10001)]
    [InlineData("PERCENT", 10, "9999.90", 9999)]
    public void WholeVndSavingsUseExistingCashRoundingWithoutExceedingVoucherCap(string type, decimal value, string? capInput, decimal expected)
    {
        decimal? cap = capInput is null ? null : decimal.Parse(capInput, System.Globalization.CultureInfo.InvariantCulture);
        var voucher = Coupon("CAPPED", type, value, cap: cap).Voucher;
        var result = CheckoutVoucherRules.Evaluate(voucher, [], [new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 100001)], 0, 1, 0, 0, true, true, Now);
        Assert.Equal(expected, result.DiscountAmount);
        Assert.True(result.IsEligible);
        if (cap != null) Assert.True(result.DiscountAmount <= cap);
    }

    [Fact]
    public void ShippingSavingsAllocateWholeVndAcrossStoresAndPreserveTheTotal()
    {
        var first = Guid.NewGuid(); var second = Guid.NewGuid();
        var lines = new[] { Line(first, 100001), Line(second, 200003) };
        var coupon = Coupon("SHIPPING", "SHIPPING", 20000.50m);
        var fees = new Dictionary<Guid, decimal> { [first] = 17001, [second] = 25000 };
        var result = StoreVoucherPricing.Apply(lines, [coupon], new Dictionary<Guid, Guid>(), fees, 1, [coupon.Voucher.Code], false, true, Now);

        Assert.Equal(20001m, Assert.Single(result.Applied).Option.DiscountAmount);
        Assert.Equal(20001m, result.ShippingDiscounts.Values.Sum());
        Assert.All(result.ShippingDiscounts, discount => {
            Assert.Equal(decimal.Truncate(discount.Value), discount.Value);
            Assert.InRange(discount.Value, 0m, fees[discount.Key]);
        });
        Assert.All(lines, line => Assert.Equal(0m, line.DiscountAmount));
    }

    [Fact]
    public void ShopDiscountAllocationsStayWholeVndWhenOneVoucherCoversMultipleLines()
    {
        var shop = Guid.NewGuid(); var lines = new[] { Line(shop, 100001), Line(shop, 100003), Line(shop, 100005) };
        var coupon = Coupon("SHOP", "PERCENT", 10, shop);
        var result = StoreVoucherPricing.Apply(lines, [coupon], new Dictionary<Guid, Guid>(), new Dictionary<Guid, decimal> { [shop] = 0 }, 1, ["SHOP"], false, true, Now);
        Assert.Equal(30001m, Assert.Single(result.Applied).Option.DiscountAmount);
        Assert.Equal(30001m, lines.Sum(line => line.DiscountAmount));
        Assert.All(lines, line => Assert.Equal(decimal.Truncate(line.TotalPrice), line.TotalPrice));
    }

    [Fact]
    public void SubDongSavingsAreNotAutomaticallySelectedAsAPayableDiscount()
    {
        var shop = Guid.NewGuid(); var line = Line(shop, 1); var coupon = Coupon("TINY", "PERCENT", 10);
        var result = StoreVoucherPricing.Apply([line], [coupon], new Dictionary<Guid, Guid>(), new Dictionary<Guid, decimal> { [shop] = 0 }, 1, [], true, true, Now);
        Assert.Empty(result.Applied);
        Assert.False(Assert.Single(result.Options).IsEligible);
        Assert.Equal(1m, line.TotalPrice);
    }
}
