using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class AdminFinanceService
{
    private IQueryable<FinanceRecordDto> SettlementRecords(DateTimeOffset? asOf = null)
    {
        var now=asOf??DateTimeOffset.UtcNow;
        var disputed=(from refund in OpenRefundsAt(store.Set<Refund>(),now) join payment in store.Set<Payment>() on refund.PaymentId equals payment.Id select payment.OrderId)
            .Concat(store.Set<OrderComplaint>().Where(c=>c.CreatedAt<now&&(c.ResolvedAt==null||c.ResolvedAt>=now)).Select(c=>c.OrderId));
        var eligiblePayments=CarrierCollectionRules.EarnedPayments(store);
        var provisionalFunding=PlatformFeeRules.ProvisionalFundingOrderIds(store);
        var names=store.Set<Store>().IgnoreQueryFilters();
        // A completed order must remain visible before payment confirmation/accrual.
        // This is a read-only preview, never a credit or a synthetic payment record.
        return from seller in store.Set<SellerOrder>()
               join order in store.Set<Order>() on seller.OrderId equals order.Id
               join settlement in store.Set<SellerSettlement>().Where(s=>s.CreatedAt<now) on seller.Id equals settlement.SellerOrderId into settlements
               from settlement in settlements.DefaultIfEmpty()
               where settlement!=null || (order.DeliveryPostedAt??order.DeliveredAt??order.CompletedAt)<now
               let preview=settlement==null
               let storeId=preview?seller.StoreId:settlement!.StoreId
               let gross=preview?seller.TotalAmount+seller.PlatformVoucherSubsidy:settlement!.GrossAmount-(store.Set<SettlementRefundAllocation>().Where(a=>a.SettlementId==settlement.Id&&a.CreatedAt<now).Sum(a=>(decimal?)a.GrossAmount)??0)
               let fee=preview?gross*(order.PlatformFeeRateSnapshot??0):settlement!.FeeAmount-(store.Set<SettlementRefundAllocation>().Where(a=>a.SettlementId==settlement.Id&&a.CreatedAt<now).Sum(a=>(decimal?)a.FeeAmount)??0)
               select new FinanceRecordDto
               {
                   Id=preview?seller.Id:settlement!.Id,Type=preview?"SETTLEMENT_PREVIEW":"SETTLEMENT",Code=order.OrderCode,OrderId=order.Id,
                   StoreId=storeId,StoreName=names.Where(n=>n.Id==storeId).Select(n=>n.Name).FirstOrDefault()??"Cửa hàng cũ",
                   Amount=preview?gross-fee:settlement!.NetAmount-(store.Set<SettlementRefundAllocation>().Where(a=>a.SettlementId==settlement.Id&&a.CreatedAt<now).Sum(a=>(decimal?)a.NetAmount)??0),FeeAmount=fee,SecondaryAmount=gross,
                   Status=!preview&&settlement!.Status=="PAID"&&settlement.PaidAt<now?"PAID"
                       :!preview&&settlement!.Status=="CANCELLED"&&gross<=0?"CANCELLED"
                       :preview&&gross==0?"NO_SETTLEMENT"
                       :order.FinanceReviewRequired||provisionalFunding.Contains(order.Id)||preview&&order.PlatformFeeRateSnapshot==null?"FINANCE_REVIEW"
                       :disputed.Contains(order.Id)?"RETURN_HOLD"
                       :!preview&&settlement!.SettledAt<now?"SETTLED"
                       :order.ProtectionExpiresAt==null||order.ProtectionExpiresAt>now?"PROTECTION"
                       :!eligiblePayments.Any(e=>e.Payment.OrderId==order.Id&&e.Payment.PaidAt<now&&(e.CollectedAt==null||e.CollectedAt<now))?"WAITING_PAYMENT":"READY_TO_SETTLE",
                   Reference=preview?"":settlement!.TransactionReference,
                   Reason=preview&&order.PlatformFeeRateSnapshot==null&&gross>0?"Thiếu tỷ lệ phí sàn gốc; cần rà soát, không áp dụng tỷ lệ hiện tại cho đơn cũ."
                       :preview?"Khoản dự kiến từ đơn giao thành công, chưa ghi sổ quyết toán. Chờ hết 7 ngày và xác nhận khách đã thanh toán; không chờ GHN chuyển COD."
                       :"Tự cộng số dư sau 7 ngày từ giao thành công và không còn tranh chấp. Tiền GHN chuyển về đối soát riêng.",
                   CreatedAt=preview?order.DeliveryPostedAt??order.DeliveredAt??order.CompletedAt??order.CreatedAt:settlement!.CreatedAt
               };
    }

    private static FinanceRecordDto NormalizeSettlementPreview(FinanceRecordDto row)
    {
        if(row.Type!="SETTLEMENT_PREVIEW")return row;
        // Match FinanceService accrual and funding review, including half-cent ties.
        var fee=decimal.Round(row.FeeAmount,2,MidpointRounding.AwayFromZero);
        return row with{FeeAmount=fee,Amount=row.SecondaryAmount-fee};
    }
}
