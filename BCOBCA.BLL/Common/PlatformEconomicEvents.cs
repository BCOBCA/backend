using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;

namespace BCOBCA.BLL.Common;

// Shared canonical economic projection: reporting and wallet use the same sources.
public static class PlatformEconomicEvents
{
    public static IQueryable<FinanceRecordDto> Query(ICommerceStore store, bool settledFeesOnly = false)
    {
        var eligiblePayments=CarrierCollectionRules.EarnedPayments(store);
        var provisionalFunding=PlatformFeeRules.ProvisionalFundingOrderIds(store);
        var accrued=from s in store.Set<SellerSettlement>() join seller in store.Set<SellerOrder>() on s.SellerOrderId equals seller.Id
            join o in store.Set<Order>() on seller.OrderId equals o.Id join eligibility in eligiblePayments on o.Id equals eligibility.Payment.OrderId
            where o.DeliveredAt!=null&&o.PlatformFeeRateSnapshot!=null&&!provisionalFunding.Contains(o.Id)
                &&(!settledFeesOnly||s.SettledAt!=null||s.Status=="PAID"&&s.PaidAt!=null)
            let payment=eligibility.Payment
            let delivery=o.DeliveryPostedAt??o.DeliveredAt
            let paidDelivery=payment.PaidAt>delivery?payment.PaidAt!.Value:delivery!.Value
            let collectionAt=eligibility.CollectedAt
            select new FinanceRecordDto{Id=s.Id,Type="PLATFORM_FEE",Category="REVENUE",Code=o.OrderCode,OrderId=o.Id,StoreId=s.StoreId,
                StoreName="Phí sàn",Amount=s.FeeAmount,Status="POSTED",Reference="fee:"+s.Id,Reason="Phí theo snapshot đơn hàng; tách riêng trợ giá voucher sàn.",
                PaymentMethod=payment.PaymentMethod,CreatedAt=settledFeesOnly?(s.SettledAt??s.PaidAt)!.Value:payment.PaymentMethod=="COD"&&collectionAt>paidDelivery?collectionAt.Value:paidDelivery,FeeAmount=0m,SecondaryAmount=0m,Direction=""};
        var feeReversals=from a in store.Set<SettlementRefundAllocation>() join s in store.Set<SellerSettlement>() on a.SettlementId equals s.Id
            join seller in store.Set<SellerOrder>() on s.SellerOrderId equals seller.Id join o in store.Set<Order>() on seller.OrderId equals o.Id
            join eligibility in eligiblePayments on o.Id equals eligibility.Payment.OrderId
            where o.DeliveredAt!=null&&o.PlatformFeeRateSnapshot!=null&&!provisionalFunding.Contains(o.Id)
                &&(!settledFeesOnly||s.SettledAt!=null||s.Status=="PAID"&&s.PaidAt!=null)
            select new FinanceRecordDto{Id=a.Id,Type="FEE_REVERSAL",Category="REVENUE",Code=o.OrderCode,OrderId=o.Id,StoreId=s.StoreId,StoreName="Điều chỉnh phí sàn",
                Amount=-a.FeeAmount,Status="POSTED",Reference="fee-reversal:"+a.Id,Reason="Điều chỉnh riêng phí sàn khi hoàn tiền.",
                PaymentMethod=store.Set<Payment>().Where(p=>p.OrderId==o.Id).Select(p=>p.PaymentMethod).FirstOrDefault()??"",CreatedAt=settledFeesOnly&&(s.SettledAt??s.PaidAt)>a.CreatedAt?(s.SettledAt??s.PaidAt)!.Value:a.CreatedAt,FeeAmount=0m,SecondaryAmount=0m,Direction=""};
        var vouchers=from s in store.Set<SellerSettlement>() join seller in store.Set<SellerOrder>() on s.SellerOrderId equals seller.Id
            join o in store.Set<Order>() on seller.OrderId equals o.Id join eligibility in eligiblePayments on o.Id equals eligibility.Payment.OrderId
            where o.DeliveredAt!=null&&o.PlatformFeeRateSnapshot!=null&&!provisionalFunding.Contains(o.Id)
            let payment=eligibility.Payment
            let delivery=o.DeliveryPostedAt??o.DeliveredAt
            let paidDelivery=payment.PaidAt>delivery?payment.PaidAt!.Value:delivery!.Value
            let collectionAt=eligibility.CollectedAt
            select new FinanceRecordDto{Id=s.Id,Type="PLATFORM_VOUCHER_COST",Category="COST",Code=o.OrderCode,OrderId=o.Id,StoreId=s.StoreId,StoreName="Voucher sàn",
                Amount=s.PlatformVoucherSubsidy,Status="POSTED",Reference="voucher:"+s.Id,Reason="Chi phí sàn tài trợ; voucher shop không tính vào khoản này.",
                PaymentMethod=payment.PaymentMethod,CreatedAt=payment.PaymentMethod=="COD"&&collectionAt>paidDelivery?collectionAt.Value:paidDelivery,FeeAmount=0m,SecondaryAmount=0m,Direction=""};
        var voucherReversals=from a in store.Set<SettlementRefundAllocation>() join s in store.Set<SellerSettlement>() on a.SettlementId equals s.Id
            join seller in store.Set<SellerOrder>() on s.SellerOrderId equals seller.Id join o in store.Set<Order>() on seller.OrderId equals o.Id
            join eligibility in eligiblePayments on o.Id equals eligibility.Payment.OrderId
            where o.DeliveredAt!=null&&o.PlatformFeeRateSnapshot!=null&&!provisionalFunding.Contains(o.Id)
            select new FinanceRecordDto{Id=a.Id,Type="VOUCHER_COST_REVERSAL",Category="COST",Code=o.OrderCode,OrderId=o.Id,StoreId=s.StoreId,StoreName="Điều chỉnh voucher sàn",
                Amount=-a.PlatformVoucherSubsidy,Status="POSTED",Reference="voucher-reversal:"+a.Id,Reason="Hoàn nhập riêng chi phí voucher sàn theo phân bổ gốc.",
                PaymentMethod=store.Set<Payment>().Where(p=>p.OrderId==o.Id).Select(p=>p.PaymentMethod).FirstOrDefault()??"",CreatedAt=a.CreatedAt,FeeAmount=0m,SecondaryAmount=0m,Direction=""};
        var shipping=from f in ShippingChargeRules.Movements(store) join shipment in store.Set<Shipment>() on f.Charge.ShipmentId equals shipment.Id
            join o in store.Set<Order>() on shipment.OrderId equals o.Id where f.At!=null&&f.PlatformCost!=0
            select new FinanceRecordDto{Id=f.EventId,Type="PLATFORM_SHIPPING_COST",Category="COST",Code=o.OrderCode,OrderId=o.Id,StoreId=f.Charge.StoreId,StoreName="Vận chuyển sàn chịu",
                Amount=f.PlatformCost,Status="POSTED",Reference=f.Charge.Reference,Reason=f.Charge.Reason,
                PaymentMethod=store.Set<Payment>().Where(p=>p.OrderId==o.Id).Select(p=>p.PaymentMethod).FirstOrDefault()??"",CreatedAt=f.At!.Value,FeeAmount=0m,SecondaryAmount=0m,Direction=""};
        var affiliate=from e in store.Set<AffiliateWalletTransaction>() join c in store.Set<AffiliateCommission>() on e.ReferenceId equals c.Id
            join item in store.Set<OrderItem>() on c.OrderItemId equals item.Id join o in store.Set<Order>() on item.OrderId equals o.Id
            where e.ReferenceType=="Commission"&&e.Type=="CREDIT"&&c.PolicyVersion!=AffiliateV2Rules.Policy
            select new FinanceRecordDto{Id=e.Id,Type="AFFILIATE_COST",Category="COST",Code=o.OrderCode,OrderId=o.Id,StoreId=item.StoreId,StoreName="Hoa hồng Affiliate",
                Amount=e.Amount,Status="POSTED",Reference="affiliate:"+e.Id,Reason="Hoa hồng đủ 7 ngày hợp lệ đã chuyển từ chờ về sang khả dụng; chưa phải tiền thực chi ngân hàng.",
                PaymentMethod=store.Set<Payment>().Where(p=>p.OrderId==o.Id).Select(p=>p.PaymentMethod).FirstOrDefault()??"",CreatedAt=e.CreatedAt,FeeAmount=0m,SecondaryAmount=0m,Direction=""};
        var affiliateReversals=from e in store.Set<AffiliateWalletTransaction>() join r in store.Set<Refund>() on e.ReferenceId equals r.Id
            join p in store.Set<Payment>() on r.PaymentId equals p.Id join o in store.Set<Order>() on p.OrderId equals o.Id
            where e.ReferenceType=="Refund"&&(e.Type=="DEBIT"||e.Type=="DEBT_CREDIT")
                &&!store.Set<OrderItem>().Any(i=>i.OrderId==o.Id&&i.AffiliatePolicyVersion==AffiliateV2Rules.Policy)
            select new FinanceRecordDto{Id=e.Id,Type="AFFILIATE_COST_REVERSAL",Category="COST",Code=o.OrderCode,OrderId=o.Id,
                StoreId=store.Set<OrderItem>().Where(i=>i.OrderId==o.Id).Select(i=>i.StoreId).FirstOrDefault(),StoreName="Điều chỉnh Affiliate",
                Amount=e.Type=="DEBT_CREDIT"?-e.Amount:e.Amount,Status="POSTED",Reference="affiliate-reversal:"+e.Id,Reason="Hoàn nhập hoa hồng theo hoàn tiền.",PaymentMethod=p.PaymentMethod,CreatedAt=e.CreatedAt,FeeAmount=0m,SecondaryAmount=0m,Direction=""};
        var sponsorships = from entry in store.Set<AffiliateBudgetEntry>() join item in store.Set<OrderItem>() on entry.OrderItemId equals item.Id
            join order in store.Set<Order>() on item.OrderId equals order.Id
            where entry.Type == "SETTLE" || entry.Type == "REVERSAL"
            select new FinanceRecordDto { Id = entry.Id, Type = entry.Type == "SETTLE" ? "AFFILIATE_COST" : "AFFILIATE_COST_REVERSAL", Category = "COST",
                Code = order.OrderCode, OrderId = order.Id, StoreId = item.StoreId, StoreName = "Sàn tài trợ Affiliate",
                Amount = entry.Type == "SETTLE" ? entry.Amount : -entry.Amount, Status = "POSTED", Reference = "affiliate-sponsor:" + entry.Reference,
                Reason = "Chi phí sàn tài trợ Affiliate; phần shop chịu là khoản phải trả, không phải chi phí marketing sàn.",
                PaymentMethod = store.Set<Payment>().Where(p => p.OrderId == order.Id).Select(p => p.PaymentMethod).FirstOrDefault() ?? "",
                CreatedAt = entry.CreatedAt, FeeAmount = 0m, SecondaryAmount = 0m, Direction = "" };
        return accrued.Concat(feeReversals).Concat(vouchers).Concat(voucherReversals).Concat(shipping).Concat(affiliate).Concat(affiliateReversals).Concat(sponsorships).Where(r=>r.Amount!=0);
    }
}
