using Microsoft.Extensions.Configuration;

namespace BCOBCA.BLL.Common;

public static class AffiliateV2Rules
{
    public const string Policy = "PRODUCT_AFFILIATE_V2";
    public static bool Active(IConfiguration config, DateTimeOffset now)
        // The product program is open by default; retain explicitly scheduled legacy cutovers.
        => string.IsNullOrWhiteSpace(config["Affiliate:V2:EffectiveAt"])
            || DateTimeOffset.TryParse(config["Affiliate:V2:EffectiveAt"], out var at) && now >= at;
    public static decimal Money(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);
    public static void ValidateRate(decimal shop, decimal platform = 0)
    {
        if (shop <= 0 || shop > .15m || platform < 0 || platform > .10m
            || decimal.Round(shop, 4) != shop || decimal.Round(platform, 4) != platform)
            throw new BusinessException("Hoa hồng shop phải lớn hơn 0 và tối đa 15%; tài trợ sàn tối đa 10%.");
    }
    public static AffiliateAmounts Calculate(decimal lineTotal, decimal platformVoucher, decimal shopRate, decimal platformRate, decimal? platformCap = null)
    {
        ValidateRate(shopRate, platformRate);
        if (lineTotal < 0 || platformVoucher < 0 || platformCap < 0) throw new BusinessException("Giá trị hoa hồng không hợp lệ.");
        var basis = Money(lineTotal + platformVoucher);
        var shop = Money(basis * shopRate);
        var platform = Math.Min(Money(basis * platformRate), platformCap ?? decimal.MaxValue);
        return new(basis, shop, platform);
    }
    public static decimal Refund(decimal original, int quantity, int alreadyReturned, int returned)
    {
        if (returned == 0 && original >= 0 && quantity > 0 && alreadyReturned >= 0 && alreadyReturned <= quantity) return 0;
        return MarketplaceMoneyRules.QuantityRefund(original, quantity, alreadyReturned, returned);
    }
}

public sealed record AffiliateAmounts(decimal BaseAmount, decimal ShopAmount, decimal PlatformAmount)
{
    public decimal TotalAmount => ShopAmount + PlatformAmount;
}
