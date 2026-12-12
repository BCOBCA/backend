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
            select new FinanceRecordDto{Id=p.Id,Type=p.PaymentMethod=="WALLET"?"WALLET_PAYMENT":"ONLINE_CAPTURE",Category="PAYMENT",Code=o.OrderCode,OrderId=o.Id,
                StoreId=store.Set<OrderItem>().Where(i=>i.OrderId==o.Id).Select(i=>i.StoreId).FirstOrDefault(),StoreName="Khách hàng",Amount=p.Amount,
                Status="CUSTOMER_PAID",Reference=p.ProviderReference,Reason=p.PaymentMethod=="WALLET"?"Khách thanh toán bằng số dư ví người dùng; không phát sinh tiền vào ngân hàng sàn.":"Khách thanh toán qua cổng; chưa phải tiền cổng chuyển về ngân hàng sàn.",PaymentMethod=p.PaymentMethod,CreatedAt=p.PaidAt!.Value,FeeAmount=0m,SecondaryAmount=0m,Direction=""};
        // Collection evidence owns amount and date. Later returns, replacement shipments,
        // protection expiry and remittance cannot remove or move the original payment.
        var cod=from c in CarrierCollections() join p in store.Set<Payment>() on c.OrderId equals p.OrderId
            join o in store.Set<Order>() on p.OrderId equals o.Id where p.PaymentMethod=="COD"
            select new FinanceRecordDto{Id=c.Id,Type="COD_COLLECTION",Category="PAYMENT",Code=o.OrderCode,OrderId=o.Id,
                StoreId=store.Set<OrderItem>().Where(i=>i.OrderId==o.Id).Select(i=>i.StoreId).FirstOrDefault(),StoreName="Khách hàng COD",Amount=c.Amount,
                Status="CUSTOMER_PAID",Reference=o.OrderCode,Reason="Tiền COD thực thu theo bằng chứng vận chuyển, gồm tiền hàng và phí ship khách thực trả; không phải tiền ngân hàng sàn.",PaymentMethod="COD",CreatedAt=c.At,FeeAmount=0m,SecondaryAmount=0m,Direction=""};
        return online.Concat(cod);
    }

    private IQueryable<FinanceRecordDto> EconomicEvents(bool settledFeesOnly = false) => PlatformEconomicEvents.Query(store, settledFeesOnly);

    private IQueryable<FinanceRecordDto> InternalEvents()=>from e in store.Set<ShopLedgerEntry>()
        where e.CashAmount==0
        select new FinanceRecordDto{Id=e.Id,Type=e.Type,Category=e.Type=="REFUND_DEBIT"||e.Type=="DEBT_OFFSET"||e.Type=="LEGACY_DEBT_RECOVERY"?"ADJUSTMENT":"INTERNAL",
            Code=e.Reference,OrderId=e.OrderId,StoreId=e.StoreId,StoreName=store.Set<Store>().IgnoreQueryFilters().Where(s=>s.Id==e.StoreId).Select(s=>s.Name).FirstOrDefault()??"Cửa hàng cũ",
            Amount=e.Amount,FeeAmount=e.OffsetAmount,Status="POSTED",Reference=e.Reference,Reason=e.Reason,CreatedAt=e.CreatedAt,SecondaryAmount=0m,Direction="",PaymentMethod=""};

    private IQueryable<FinanceRecordDto> AllEvents()=>CashRecords().Concat(PaymentEvents()).Concat(InternalEvents()).Concat(EconomicEvents());
}
