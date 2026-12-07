using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Common;

public static class FinancialCashRules
{
    public static decimal RoundedCash(decimal bookAmount)
    {
        MarketplaceMoneyRules.Money(bookAmount);
        return decimal.Round(bookAmount,0,MidpointRounding.AwayFromZero);
    }
    public static void Validate(decimal bookAmount,decimal cashAmount)
    {
        MarketplaceMoneyRules.Money(cashAmount);
        if(cashAmount!=RoundedCash(bookAmount))throw new BusinessException("Số tiền thực chuyển phải làm tròn đến đồng theo nghĩa vụ đã duyệt; chênh lệch được ghi riêng.",409);
    }
    public static decimal RoundedRefundCash(decimal bookAmount,decimal previousBook,decimal previousCash)
    {
        MarketplaceMoneyRules.Money(bookAmount);MarketplaceMoneyRules.Money(previousBook);MarketplaceMoneyRules.Money(previousCash);
        var cash=RoundedCash(previousBook+bookAmount)-previousCash;
        if(cash<0||decimal.Truncate(cash)!=cash)throw new BusinessException("Các lần hoàn trước thiếu số tiền thực chuyển nguyên đồng; cần đối chiếu dữ liệu cũ trước khi tiếp tục.",409);
        return cash;
    }
    public static async Task<decimal> RefundCashAsync(ICommerceStore store,Guid paymentId,decimal bookAmount,CancellationToken ct)
    {
        var previous=await store.Set<Refund>().Where(r=>r.PaymentId==paymentId&&r.Status=="COMPLETED"&&r.Destination=="ORIGINAL").Select(r=>new{Book=r.Amount-r.ShippingDeductionAmount,Cash=r.ActualCashAmount??(r.Amount-r.ShippingDeductionAmount)}).ToArrayAsync(ct);
        return RoundedRefundCash(bookAmount,previous.Sum(r=>r.Book),previous.Sum(r=>r.Cash));
    }
}
