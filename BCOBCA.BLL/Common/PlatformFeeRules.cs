using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Common;

public static class PlatformFeeRules
{
    // Funding provenance is independent of operational review flags. A duplicate
    // capture or incomplete accrual cannot establish the original voucher payer.
    // The legacy migration held unknown funding. Unflagged pre-marker checkout
    // allocations retain their existing immutable meaning.
    public static IQueryable<Guid> CapturedFundingOrderIds(ICommerceStore store)=>
        store.Set<AuditLog>().Where(a=>a.EntityType=="Order"&&(a.Action=="ORIGINAL_FUNDING_CAPTURED"||a.Action=="PRE_MARKER_FUNDING_PRESERVED")&&a.EntityId!=null).Select(a=>a.EntityId!.Value)
            .Union(store.Set<AfterSalesEvent>().Where(e=>e.Action=="LEGACY_VOUCHER_FUNDING_REVIEW").Select(e=>e.OrderId));

    public static IQueryable<Guid> ProvisionalFundingOrderIds(ICommerceStore store)=>
        from order in store.Set<Order>()
        let unverifiedAtRefund=store.Set<AuditLog>().Any(a=>a.EntityType=="Order"&&a.EntityId==order.Id&&a.Action=="ORIGINAL_FUNDING_UNVERIFIED_AT_REFUND")
        where order.FinanceReviewRequired&&order.DiscountAmount>0&&order.Status!="CANCELLED"&&(order.Status!="REFUNDED"||unverifiedAtRefund)&&order.SettledAt==null
            &&!CapturedFundingOrderIds(store).Contains(order.Id)
            &&!store.Set<SellerSettlement>().Any(s=>store.Set<SellerOrder>().Any(so=>so.Id==s.SellerOrderId&&so.OrderId==order.Id)&&(s.Status=="PAID"||s.SettledAt!=null))
            &&(unverifiedAtRefund||!store.Set<Refund>().Any(r=>r.Status=="COMPLETED"&&store.Set<Payment>().Any(p=>p.Id==r.PaymentId&&p.OrderId==order.Id)))
        select order.Id;

    public static async Task PreserveKnownFundingBeforeReviewAsync(ICommerceStore store,Order order,CancellationToken ct)
    {
        if(order.FinanceReviewRequired||order.PlatformFeeRateSnapshot==null||order.DiscountAmount<=0
            ||await CapturedFundingOrderIds(store).ContainsAsync(order.Id,ct))return;
        var items=await store.Set<OrderItem>().Where(i=>i.OrderId==order.Id).Select(i=>new{i.Id,i.DiscountAmount,i.PlatformVoucherSubsidy}).ToArrayAsync(ct);
        store.Set<AuditLog>().Add(new(){EntityType="Order",EntityId=order.Id,Action="PRE_MARKER_FUNDING_PRESERVED",CreatedAt=DateTimeOffset.UtcNow,
            Details=System.Text.Json.JsonSerializer.Serialize(new{Source="UNFLAGGED_PRE_MARKER_CHECKOUT",order.PlatformFeeRateSnapshot,Items=items})});
    }

    public static void Validate(decimal? rate)
    {
        if (rate is null || rate < 0 || rate > 1 || decimal.Round(rate.Value, 4) != rate.Value)
            throw new BusinessException("Tỷ lệ phí sàn phải từ 0 đến 1, tối đa 4 chữ số thập phân (0.05 = 5%).");
    }
}
