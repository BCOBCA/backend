namespace BCOBCA.BLL.Common;

public static class MarketplaceMoneyRules
{
    public static decimal QuantityRefund(decimal originalPaid,int quantity,int alreadyReturned,int requested)
    {
        if (originalPaid < 0 || quantity <= 0 || alreadyReturned < 0 || requested <= 0 || alreadyReturned+requested > quantity)
            throw new BusinessException("Số lượng trả vượt số lượng đã mua hoặc đã yêu cầu.",409);
        // Cumulative rounding gives the final unit the remaining original money, including voucher allocation.
        return decimal.Round(originalPaid*(alreadyReturned+requested)/quantity,2,MidpointRounding.AwayFromZero)
            - decimal.Round(originalPaid*alreadyReturned/quantity,2,MidpointRounding.AwayFromZero);
    }
    public static (decimal Offset,decimal ExpectedCash,decimal UnpaidFees,decimal Difference) CarrierCash(decimal cod,decimal fees,decimal received)
    {
        Money(cod);Money(fees);Money(received);
        return (0,cod,fees,received-cod);
    }
    public static (decimal Available,decimal Debt) Balance(decimal net) => (Math.Max(0,net),Math.Max(0,-net));
    public static void Money(decimal value)
    {
        if (value < 0 || value > 9999999999999999.99m || decimal.Round(value,2) != value) throw new BusinessException("Số tiền không hợp lệ.");
    }
}
