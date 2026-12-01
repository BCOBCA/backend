using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class AdminFinanceService
{
    private IQueryable<FinanceRecordDto> PaymentEvents()
    {
        var online=from p in store.Set<Payment>() join o in store.Set<Order>() on p.OrderId equals o.Id
            where p.PaymentMethod!="COD"&&p.PaidAt!=null&&(p.Status=="PAID"||p.Status=="PARTIALLY_REFUNDED"||p.Status=="REFUNDED")
            select new FinanceRecordDto{Id=p.Id,Type="ONLINE_CAPTURE",Category="PAYMENT",Code=o.OrderCode,OrderId=o.Id,
                StoreId=store.Set<OrderItem>().Where(i=>i.OrderId==o.Id).Select(i=>i.StoreId).FirstOrDefault(),StoreName="Khách hàng",Amount=p.Amount,
                Status="CUSTOMER_PAID",Reference=p.ProviderReference,Reason="Khách thanh toán qua cổng; chưa phải tiền cổng chuyển về ngân hàng sàn.",PaymentMethod=p.PaymentMethod,CreatedAt=p.PaidAt!.Value,FeeAmount=0m,SecondaryAmount=0m,Direction=""};
        var cod=from c in CarrierCollections() join o in store.Set<Order>() on c.OrderId equals o.Id
            select new FinanceRecordDto{Id=c.Id,Type="COD_COLLECTION",Category="PAYMENT",Code=o.OrderCode,OrderId=o.Id,
                StoreId=store.Set<OrderItem>().Where(i=>i.OrderId==o.Id).Select(i=>i.StoreId).FirstOrDefault(),StoreName="GHN",Amount=c.Amount,
                Status="CUSTOMER_PAID",Reference=o.OrderCode,Reason="GHN đã thu hộ; khoản phải thu GHN, chưa phải tiền ngân hàng sàn.",PaymentMethod="COD",CreatedAt=c.At,FeeAmount=0m,SecondaryAmount=0m,Direction=""};
        return online.Concat(cod);
    }

    private IQueryable<FinanceRecordDto> EconomicEvents()
    {
        var accrued=from s in store.Set<SellerSettlement>() join seller in store.Set<SellerOrder>() on s.SellerOrderId equals seller.Id
            join o in store.Set<Order>() on seller.OrderId equals o.Id where s.SettledAt!=null
            let fee=s.FeeAmount-(store.Set<SettlementRefundAllocation>().Where(a=>a.SettlementId==s.Id&&a.CreatedAt<=s.SettledAt).Sum(a=>(decimal?)a.FeeAmount)??0)
            select new FinanceRecordDto{Id=s.Id,Type="PLATFORM_FEE",Category="REVENUE",Code=o.OrderCode,OrderId=o.Id,StoreId=s.StoreId,
                StoreName="Phí sàn",Amount=fee,Status="POSTED",Reference="fee:"+s.Id,Reason="Phí theo snapshot đơn hàng; tách riêng trợ giá voucher sàn.",
                PaymentMethod=store.Set<Payment>().Where(p=>p.OrderId==o.Id).Select(p=>p.PaymentMethod).FirstOrDefault()??"",CreatedAt=s.SettledAt!.Value,FeeAmount=0m,SecondaryAmount=0m,Direction=""};
        var feeReversals=from a in store.Set<SettlementRefundAllocation>() join s in store.Set<SellerSettlement>() on a.SettlementId equals s.Id
            join seller in store.Set<SellerOrder>() on s.SellerOrderId equals seller.Id join o in store.Set<Order>() on seller.OrderId equals o.Id
            where s.SettledAt!=null&&a.CreatedAt>s.SettledAt
            select new FinanceRecordDto{Id=a.Id,Type="FEE_REVERSAL",Category="REVENUE",Code=o.OrderCode,OrderId=o.Id,StoreId=s.StoreId,StoreName="Điều chỉnh phí sàn",
                Amount=-a.FeeAmount,Status="POSTED",Reference="fee-reversal:"+a.Id,Reason="Điều chỉnh riêng phí sàn khi hoàn tiền.",
                PaymentMethod=store.Set<Payment>().Where(p=>p.OrderId==o.Id).Select(p=>p.PaymentMethod).FirstOrDefault()??"",CreatedAt=a.CreatedAt,FeeAmount=0m,SecondaryAmount=0m,Direction=""};
        var vouchers=from s in store.Set<SellerSettlement>() join seller in store.Set<SellerOrder>() on s.SellerOrderId equals seller.Id
            join o in store.Set<Order>() on seller.OrderId equals o.Id where s.SettledAt!=null
            let subsidy=s.PlatformVoucherSubsidy-(store.Set<SettlementRefundAllocation>().Where(a=>a.SettlementId==s.Id&&a.CreatedAt<=s.SettledAt).Sum(a=>(decimal?)a.PlatformVoucherSubsidy)??0)
            select new FinanceRecordDto{Id=s.Id,Type="PLATFORM_VOUCHER_COST",Category="COST",Code=o.OrderCode,OrderId=o.Id,StoreId=s.StoreId,StoreName="Voucher sàn",
                Amount=subsidy,Status="POSTED",Reference="voucher:"+s.Id,Reason="Chi phí sàn tài trợ; voucher shop không tính vào khoản này.",
                PaymentMethod=store.Set<Payment>().Where(p=>p.OrderId==o.Id).Select(p=>p.PaymentMethod).FirstOrDefault()??"",CreatedAt=s.SettledAt!.Value,FeeAmount=0m,SecondaryAmount=0m,Direction=""};
        var voucherReversals=from a in store.Set<SettlementRefundAllocation>() join s in store.Set<SellerSettlement>() on a.SettlementId equals s.Id
            join seller in store.Set<SellerOrder>() on s.SellerOrderId equals seller.Id join o in store.Set<Order>() on seller.OrderId equals o.Id
            where s.SettledAt!=null&&a.CreatedAt>s.SettledAt
            select new FinanceRecordDto{Id=a.Id,Type="VOUCHER_COST_REVERSAL",Category="COST",Code=o.OrderCode,OrderId=o.Id,StoreId=s.StoreId,StoreName="Điều chỉnh voucher sàn",
                Amount=-a.PlatformVoucherSubsidy,Status="POSTED",Reference="voucher-reversal:"+a.Id,Reason="Hoàn nhập riêng chi phí voucher sàn theo phân bổ gốc.",
                PaymentMethod=store.Set<Payment>().Where(p=>p.OrderId==o.Id).Select(p=>p.PaymentMethod).FirstOrDefault()??"",CreatedAt=a.CreatedAt,FeeAmount=0m,SecondaryAmount=0m,Direction=""};
        var shipping=from f in ShippingChargeRules.Fees(store) join shipment in store.Set<Shipment>() on f.Charge.ShipmentId equals shipment.Id
            join o in store.Set<Order>() on shipment.OrderId equals o.Id where f.At!=null&&f.PlatformCost>0
            select new FinanceRecordDto{Id=f.Charge.Id,Type="PLATFORM_SHIPPING_COST",Category="COST",Code=o.OrderCode,OrderId=o.Id,StoreId=f.Charge.StoreId,StoreName="Vận chuyển sàn chịu",
                Amount=f.PlatformCost,Status="POSTED",Reference=f.Charge.Reference,Reason=f.Charge.Reason,
                PaymentMethod=store.Set<Payment>().Where(p=>p.OrderId==o.Id).Select(p=>p.PaymentMethod).FirstOrDefault()??"",CreatedAt=f.At!.Value,FeeAmount=0m,SecondaryAmount=0m,Direction=""};
        var affiliate=from e in store.Set<AffiliateWalletTransaction>() join c in store.Set<AffiliateCommission>() on e.ReferenceId equals c.Id
            join item in store.Set<OrderItem>() on c.OrderItemId equals item.Id join o in store.Set<Order>() on item.OrderId equals o.Id
            where e.ReferenceType=="Commission"&&e.Type=="PENDING_CREDIT"
            select new FinanceRecordDto{Id=e.Id,Type="AFFILIATE_COST",Category="COST",Code=o.OrderCode,OrderId=o.Id,StoreId=item.StoreId,StoreName="Hoa hồng Affiliate",
                Amount=e.Amount,Status="POSTED",Reference="affiliate:"+e.Id,Reason="Nghĩa vụ hoa hồng đã ghi sổ; tách biệt tiền thực chi Affiliate.",
                PaymentMethod=store.Set<Payment>().Where(p=>p.OrderId==o.Id).Select(p=>p.PaymentMethod).FirstOrDefault()??"",CreatedAt=e.CreatedAt,FeeAmount=0m,SecondaryAmount=0m,Direction=""};
        var affiliateReversals=from e in store.Set<AffiliateWalletTransaction>() join r in store.Set<Refund>() on e.ReferenceId equals r.Id
            join p in store.Set<Payment>() on r.PaymentId equals p.Id join o in store.Set<Order>() on p.OrderId equals o.Id
            where e.ReferenceType=="Refund"&&(e.Type=="PENDING_DEBIT"||e.Type=="DEBIT"||e.Type=="DEBT_CREDIT")
            select new FinanceRecordDto{Id=e.Id,Type="AFFILIATE_COST_REVERSAL",Category="COST",Code=o.OrderCode,OrderId=o.Id,
                StoreId=store.Set<OrderItem>().Where(i=>i.OrderId==o.Id).Select(i=>i.StoreId).FirstOrDefault(),StoreName="Điều chỉnh Affiliate",
                Amount=e.Type=="DEBT_CREDIT"?-e.Amount:e.Amount,Status="POSTED",Reference="affiliate-reversal:"+e.Id,Reason="Hoàn nhập hoa hồng theo hoàn tiền.",PaymentMethod=p.PaymentMethod,CreatedAt=e.CreatedAt,FeeAmount=0m,SecondaryAmount=0m,Direction=""};
        return accrued.Concat(feeReversals).Concat(vouchers).Concat(voucherReversals).Concat(shipping).Concat(affiliate).Concat(affiliateReversals).Where(r=>r.Amount!=0);
    }

    private IQueryable<FinanceRecordDto> InternalEvents()=>from e in store.Set<ShopLedgerEntry>()
        where e.CashAmount==0
        select new FinanceRecordDto{Id=e.Id,Type=e.Type,Category=e.Type=="REFUND_DEBIT"||e.Type=="DEBT_OFFSET"||e.Type=="LEGACY_DEBT_RECOVERY"?"ADJUSTMENT":"INTERNAL",
            Code=e.Reference,OrderId=e.OrderId,StoreId=e.StoreId,StoreName=store.Set<Store>().IgnoreQueryFilters().Where(s=>s.Id==e.StoreId).Select(s=>s.Name).FirstOrDefault()??"Cửa hàng cũ",
            Amount=e.Amount,FeeAmount=e.OffsetAmount,Status="POSTED",Reference=e.Reference,Reason=e.Reason,CreatedAt=e.CreatedAt,SecondaryAmount=0m,Direction="",PaymentMethod=""};

    private IQueryable<FinanceRecordDto> AllEvents()=>CashRecords().Concat(PaymentEvents()).Concat(InternalEvents()).Concat(EconomicEvents());
}
