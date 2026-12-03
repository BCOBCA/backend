using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class AdminFinanceService
{
    public async Task<FinanceRefundBreakdownDto> RefundBreakdownAsync(Guid actor,Guid id,CancellationToken ct)
    {
        await using var tx=await store.BeginTransactionAsync(ct);await ledger.RequireAdminAsync(actor,ct);
        var data=await(from r in store.Set<Refund>() join p in store.Set<Payment>() on r.PaymentId equals p.Id join o in store.Set<Order>() on p.OrderId equals o.Id
            where r.Id==id select new{Refund=r,Payment=p,Order=o}).SingleOrDefaultAsync(ct)??throw new BusinessException("Không tìm thấy yêu cầu hoàn tiền.",404);
        var items=store.Set<OrderItem>().Where(i=>i.OrderId==data.Order.Id);var shopIds=items.Where(i=>i.StoreId!=null).Select(i=>i.StoreId!.Value).Distinct();
        var voucher=await items.SumAsync(i=>i.PlatformVoucherSubsidy,ct);var shopDiscount=await items.SumAsync(i=>i.DiscountAmount-i.PlatformVoucherSubsidy,ct);
        var allocations=store.Set<SettlementRefundAllocation>().Where(a=>a.RefundId==id);
        var fees=await ShippingChargeRules.Fees(store).Where(f=>f.At!=null&&store.Set<Shipment>().Any(s=>s.Id==f.Charge.ShipmentId&&s.OrderId==data.Order.Id))
            .Select(f=>new FinanceFeeBreakdownDto(f.Charge.Kind,f.Charge.Payer,f.Amount,f.Charge.CashPaidAmount+f.Charge.OffsetAmount,f.PlatformCost,f.CustomerCost)).ToArrayAsync(ct);
        var debt=await ShopBalances(DateTimeOffset.UtcNow).Where(s=>shopIds.Contains(s.StoreId)).SumAsync(s=>s.Debt,ct);
        var result=new FinanceRefundBreakdownDto(id,data.Order.OrderCode,await store.Set<User>().Where(u=>u.Id==data.Order.UserId).Select(u=>u.FullName).SingleAsync(ct),data.Payment.PaymentMethod,
            data.Order.Subtotal,Math.Max(0,shopDiscount),voucher,data.Payment.PaidAt==null?0:data.Payment.Amount,RefundMoneyRules.CustomerAmount(data.Refund),data.Refund.FeeReversal,
            await allocations.SumAsync(a=>a.PlatformVoucherSubsidy,ct),data.Refund.SellerNetReversal,debt,data.Order.ShippingFee,data.Order.PlatformFeeRateSnapshot,fees);
        await tx.CommitAsync(ct);return result;
    }
}
