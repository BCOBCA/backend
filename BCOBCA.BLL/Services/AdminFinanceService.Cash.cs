using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class AdminFinanceService
{
    private IQueryable<FinanceRecordDto> CashRecords()
    {
        var shops=store.Set<Store>().IgnoreQueryFilters();
        var receipts=from r in store.Set<PlatformReceipt>()
                     join payment in store.Set<Payment>() on r.PaymentId equals payment.Id
                     join order in store.Set<Order>() on payment.OrderId equals order.Id
                     join batch in store.Set<CarrierReconciliation>() on r.ReconciliationId equals batch.Id into batches
                     from batch in batches.DefaultIfEmpty()
                     where r.CashAmount>0 && r.OnlineBankReceiptId==null
                     select new FinanceRecordDto{
            Id=r.Id,
            Type=r.Source=="COD"?"COD_RECEIPT":"ONLINE_RECEIPT",
            Code=order.OrderCode,
            OrderId=order.Id,
            StoreId=store.Set<OrderItem>().Where(i=>i.OrderId==order.Id).Select(i=>i.StoreId).Distinct().Count()==1?store.Set<OrderItem>().Where(i=>i.OrderId==order.Id).Select(i=>i.StoreId).FirstOrDefault():null,
            StoreName=r.Source=="COD"?"GHN":"Thanh toán online",
            Amount=r.CashAmount,
            FeeAmount=0m,
            SecondaryAmount=0m,
            Status="CONFIRMED",
            Reference=batch!=null?batch.BankReference:r.Reference,
            Reason="Tiền thực nhận vào tài khoản sàn; không cộng lại số dư shop.",
            Direction="IN",
            PaymentMethod=r.Source=="COD"?"BANK_TRANSFER":payment.PaymentMethod,
            CreatedAt=r.ReceivedAt,Category="CASH"};
        var onlineBank = from receipt in store.Set<OnlineBankReceipt>() join payment in store.Set<Payment>() on receipt.PaymentId equals payment.Id
                         join order in store.Set<Order>() on payment.OrderId equals order.Id
                         select new FinanceRecordDto { Id=receipt.Id,Type="ONLINE_RECEIPT",Code=order.OrderCode,OrderId=order.Id,StoreId=null,StoreName="Thanh toán PayOS",Amount=receipt.Amount,FeeAmount=0m,SecondaryAmount=0m,Status="CONFIRMED",Reference=receipt.BankReference,Reason="Giao dịch ngân hàng đã xác minh; bao gồm tiền chưa phân bổ và không cộng lại doanh thu sàn.",Direction="IN",PaymentMethod=receipt.Provider,CreatedAt=receipt.PostedAt,Category="CASH" };
        var withdrawals=from w in store.Set<ShopWithdrawal>()
                        where w.Status=="PAID"&&w.CompletedAt!=null&&(w.ActualCashAmount??w.Amount)>0
                        select new FinanceRecordDto{
            Id=w.Id,
            Type="WITHDRAW_PAID",
            Code=w.TransferReference,
            OrderId=null,
            StoreId=w.StoreId,
            StoreName=shops.Where(s=>s.Id==w.StoreId).Select(s=>s.Name).FirstOrDefault()??"Cửa hàng cũ",
            Amount=-(w.ActualCashAmount??w.Amount),
            FeeAmount=w.RoundingDifference??0m,
            SecondaryAmount=w.Amount,
            Status="PAID",
            Reference=w.TransferReference,
            Reason=w.Reason,
            Direction="OUT",
            PaymentMethod="BANK_TRANSFER",
            CreatedAt=w.CompletedAt!.Value,Category="CASH"};
        var feePayments=store.Set<CarrierFeePayment>().Where(p=>p.Amount>0).Select(p=>new FinanceRecordDto{
            Id=p.Id,
            Type="CARRIER_CASH",
            Code=p.BankReference,
            OrderId=null,
            StoreId=null,
            StoreName="GHN",
            Amount=-p.Amount,
            FeeAmount=0m,
            SecondaryAmount=0m,
            Status="PAID",
            Reference=p.BankReference,
            Reason=p.Reason,
            Direction="OUT",
            PaymentMethod="BANK_TRANSFER",
            CreatedAt=p.PaidAt,Category="CASH"});
        // New fee-payment documents already cover all of their per-charge cash allocations.
        // Historical fee cash without those documents remains visible exactly once.
        var legacyFees=from l in store.Set<ShopLedgerEntry>()
                       where l.Type=="CARRIER_CASH"&&l.CashAmount<0&&!l.Reference.StartsWith("carrier-fee:")
                       select new FinanceRecordDto{
            Id=l.Id,
            Type="CARRIER_CASH",
            Code=l.Reference,
            OrderId=null,
            StoreId=l.StoreId,
            StoreName="GHN",
            Amount=l.CashAmount,
            FeeAmount=0m,
            SecondaryAmount=0m,
            Status="PAID",
            Reference=l.Reference,
            Reason=l.Reason,
            Direction="OUT",
            PaymentMethod="BANK_TRANSFER",
            CreatedAt=l.CreatedAt,Category="CASH"};
        var refunds=from r in store.Set<Refund>() join payment in store.Set<Payment>() on r.PaymentId equals payment.Id
                    join order in store.Set<Order>() on payment.OrderId equals order.Id
                    where r.Destination=="ORIGINAL" && r.Status=="COMPLETED"&&r.CompletedAt!=null&&(r.ActualCashAmount??(r.Amount-r.ShippingDeductionAmount))>0
                        && (payment.PaymentMethod=="COD"||store.Set<MarketplaceTransfer>().Any(t=>t.SubjectType=="REFUND"&&t.SubjectId==r.Id&&t.Status=="SUCCEEDED"))
                    select new FinanceRecordDto{
            Id=r.Id,
            Type="REFUND_PAID",
            Code=order.OrderCode,
            OrderId=order.Id,
            StoreId=store.Set<OrderItem>().Where(i=>i.OrderId==order.Id).Select(i=>i.StoreId).Distinct().Count()==1?store.Set<OrderItem>().Where(i=>i.OrderId==order.Id).Select(i=>i.StoreId).FirstOrDefault():null,
            StoreName="Khách hàng",
            Amount=-(r.ActualCashAmount??(r.Amount-r.ShippingDeductionAmount)),
            FeeAmount=r.RoundingDifference??0m,
            SecondaryAmount=r.Amount-r.ShippingDeductionAmount,
            Status="COMPLETED",
            Reference=r.ProviderRefundCode,
            Reason=r.Reason,
            Direction="OUT",
            PaymentMethod=payment.PaymentMethod=="COD"||store.Set<MarketplaceTransfer>().Any(t=>t.SubjectType=="REFUND"&&t.SubjectId==r.Id&&t.Status=="SUCCEEDED")?"BANK_TRANSFER":payment.PaymentMethod,
            CreatedAt=r.CompletedAt!.Value,Category="CASH"};
        var affiliate=from w in store.Set<AffiliateWithdrawal>() where w.Status=="PAID"&&w.ProcessedAt!=null&&w.NetAmount>0
                      select new FinanceRecordDto{
            Id=w.Id,
            Type=w.UserWalletId != null ? "USER_WALLET_PAID" : "AFFILIATE_PAID",
            Code=w.TransactionReference,
            OrderId=null,
            StoreId=null,
            StoreName=w.UserWalletId != null ? "Ví người dùng" : "Affiliate",
            Amount=-w.NetAmount,
            FeeAmount=0m,
            SecondaryAmount=0m,
            Status="PAID",
            Reference=w.TransactionReference,
            Reason=w.UserWalletId != null ? "Tiền thực chuyển từ ví người dùng sau phí rút." : "Tiền thực chuyển cho Affiliate sau phí rút.",
            Direction="OUT",
            PaymentMethod="BANK_TRANSFER",
            CreatedAt=w.ProcessedAt!.Value,Category="CASH"};
        var compensation=from c in store.Set<CarrierCompensation>() join shipment in store.Set<Shipment>() on c.ShipmentId equals shipment.Id
                         where c.Status=="PAID"&&c.ReceivedAt!=null&&(c.ReceivedCashAmount??c.ApprovedAmount)>0
                         select new FinanceRecordDto{
            Id=c.Id,
            Type="CARRIER_COMPENSATION",
            Code=shipment.TrackingCode,
            OrderId=shipment.OrderId,
            StoreId=null,
            StoreName="GHN",
            Amount=c.ReceivedCashAmount??c.ApprovedAmount!.Value,
            FeeAmount=c.RoundingDifference??0m,
            SecondaryAmount=c.ApprovedAmount??0m,
            Status="RECEIVED_COMPENSATION",
            Reference=c.BankReference,
            Reason=c.Resolution,
            Direction="IN",
            PaymentMethod="BANK_TRANSFER",
            CreatedAt=c.ReceivedAt!.Value,Category="CASH"};
        var legacyShop=from s in store.Set<SellerSettlement>() join seller in store.Set<SellerOrder>() on s.SellerOrderId equals seller.Id
                       join order in store.Set<Order>() on seller.OrderId equals order.Id
                       where s.Status=="PAID"&&s.PaidAt!=null&&s.PaidAmount>0
                       select new FinanceRecordDto{
            Id=s.Id,
            Type="LEGACY_SHOP_PAID",
            Code=order.OrderCode,
            OrderId=order.Id,
            StoreId=s.StoreId,
            StoreName=shops.Where(shop=>shop.Id==s.StoreId).Select(shop=>shop.Name).FirstOrDefault()??"Cửa hàng cũ",
            Amount=-s.PaidAmount,
            FeeAmount=0m,
            SecondaryAmount=0m,
            Status="PAID",
            Reference=s.TransactionReference,
            Reason="Chuyển khoản shop theo quy trình trước đây.",
            Direction="OUT",
            PaymentMethod="BANK_TRANSFER",
            CreatedAt=s.PaidAt!.Value,Category="CASH"};
        var periodReceipts=BCOBCA.BLL.Common.CarrierPeriodCashRules.CodReceipts(store).Select(t=>new FinanceRecordDto{
            Id=t.Id,Type="COD_RECEIPT",Code=t.Code,OrderId=null,StoreId=null,StoreName="GHN",Amount=t.Amount,FeeAmount=0m,SecondaryAmount=0m,Status="CONFIRMED",Reference=t.BankReference,
            Reason=t.Note,Direction="IN",PaymentMethod="BANK_TRANSFER",CreatedAt=t.ReceivedAt!.Value,Category="CASH"});
        return receipts.Concat(onlineBank).Concat(periodReceipts).Concat(withdrawals).Concat(feePayments).Concat(legacyFees).Concat(refunds).Concat(affiliate).Concat(compensation).Concat(legacyShop);
    }

    public async Task<FinanceCashSummary> CashSummaryAsync(Guid actor,FinancePeriod query,CancellationToken ct)
    {
        await using var tx=await store.BeginTransactionAsync(ct);
        await ledger.RequireAdminAsync(actor,ct);var source=Filter("CASH",query);
        var incoming=await source.Where(r=>r.Amount>0).SumAsync(r=>r.Amount,ct);
        var outgoing=-await source.Where(r=>r.Amount<0).SumAsync(r=>r.Amount,ct);
        var count=await source.CountAsync(ct);await tx.CommitAsync(ct);
        return new(incoming,outgoing,incoming-outgoing,count);
    }
}
