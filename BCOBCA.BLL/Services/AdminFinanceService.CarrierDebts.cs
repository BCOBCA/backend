using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;

namespace BCOBCA.BLL.Services;

public sealed partial class AdminFinanceService
{
    // Period bank movements reduce the carrier control balance, but remain
    // separate from shipment ownership until an explicit allocation exists.
    private IQueryable<FinanceRecordDto> PeriodCodReceiptRecords(DateTimeOffset at)
        =>from r in CarrierPeriodCashRules.CodReceipts(store) where r.ReceivedAt<at
          select new FinanceRecordDto{Id=r.Id,Type="COD_PERIOD_RECEIPT",Category="RECEIVABLE",Code=r.Code,OrderId=null,StoreId=null,StoreName="GHN",
              Amount=-r.Amount,FeeAmount=0m,SecondaryAmount=r.Amount,Status="CONFIRMED",Reference=r.BankReference,
              Reason="COD đã nhận theo kỳ, chưa phân bổ vận đơn/cửa hàng; giảm công nợ tổng. "+r.Note,
              PaymentMethod="COD",CreatedAt=r.ReceivedAt!.Value,Direction="IN"};

    private IQueryable<FinanceRecordDto> PeriodFeePaymentRecords(DateTimeOffset at,bool debtRows)
        =>from p in CarrierPeriodCashRules.FeePayments(store) where p.PaidAt<at
          select new FinanceRecordDto{Id=p.Id,Type="CARRIER_PERIOD_PAYMENT",Category=debtRows?"PAYABLE":"",Code=p.BankReference,OrderId=null,StoreId=null,StoreName="GHN",
              Amount=-p.Amount,FeeAmount=0m,SecondaryAmount=p.Amount,Status="PAID",Reference=p.BankReference,
              Reason="Phí GHN đã trả theo kỳ, chưa phân bổ vận đơn/cửa hàng; giảm công nợ tổng. "+p.Reason,
              PaymentMethod="",CreatedAt=p.PaidAt,Direction=debtRows?"OUT":""};

    private IQueryable<FinanceRecordDto> CarrierFeeControlRecords(DateTimeOffset at,bool creditRows,bool debtRows)
    {
        var payments=CarrierPeriodCashRules.FeePayments(store).Where(p=>p.PaidAt<at);
        var balances=ShippingChargeRules.BalancesAt(store,at).Where(b=>b.Fee.At!=null);
        return from payment in payments
            where payment.Id==payments.OrderByDescending(p=>p.PaidAt).ThenBy(p=>p.Id).Select(p=>p.Id).FirstOrDefault()
            let positive=balances.Where(b=>b.Outstanding>0).Sum(b=>(decimal?)b.Outstanding)??0m
            let credit=-(balances.Where(b=>b.Outstanding<0).Sum(b=>(decimal?)b.Outstanding)??0m)
            let paid=payments.Sum(p=>p.Amount)
            let net=positive-credit-paid
            let adjustment=creditRows?Math.Max(0m,-net)-credit:Math.Max(0m,net)-positive+paid
            where adjustment!=0
            select new FinanceRecordDto{Id=payment.Id,Type=creditRows?"CARRIER_FEE_CONTROL_CREDIT":"CARRIER_FEE_CONTROL_OFFSET",
                Category=creditRows?"RECEIVABLE":debtRows?"PAYABLE":"",Code=payment.BankReference,OrderId=null,StoreId=null,StoreName="GHN",
                Amount=adjustment,FeeAmount=0m,SecondaryAmount=0m,Status=creditRows?"RECEIVABLE":"PAYABLE",Reference=payment.BankReference,
                Reason="Bù trừ công nợ phí ở cấp tài khoản GHN sau thanh toán theo kỳ và điều chỉnh hóa đơn; chưa phân bổ cho vận đơn hoặc cửa hàng.",
                PaymentMethod="",CreatedAt=payment.PaidAt,Direction=creditRows?"IN":debtRows?"OUT":""};
    }

    private IQueryable<FinanceRecordDto> CarrierDebts(DateTimeOffset at)
    {
        var collections=CarrierCollections();
        var cod=from p in store.Set<Payment>() join o in store.Set<Order>() on p.OrderId equals o.Id
            where p.PaymentMethod=="COD"
            let collected=collections.Where(c=>c.OrderId==o.Id&&c.At<at).Sum(c=>(decimal?)c.Amount)??0m
            let received=store.Set<PlatformReceipt>().Where(r=>r.PaymentId==p.Id&&r.ReceivedAt<at).Sum(r=>(decimal?)r.Amount)??0m
            where collected>received
            select new FinanceRecordDto{Id=p.Id,Type="COD_RECEIVABLE",Category="RECEIVABLE",Code=o.OrderCode,OrderId=o.Id,
                StoreId=store.Set<OrderItem>().Where(i=>i.OrderId==o.Id).Select(i=>(Guid?)i.StoreId).FirstOrDefault(),StoreName="GHN",
                Amount=collected-received,FeeAmount=0m,SecondaryAmount=received,Status="RECEIVABLE",Reference=o.OrderCode,
                Reason="COD \u0111\u00e3 thu, c\u00f2n ph\u1ea3i nh\u1eadn t\u1eeb GHN.",PaymentMethod="COD",CreatedAt=collections.Where(c=>c.OrderId==o.Id&&c.At<at).Min(c=>(DateTimeOffset?)c.At)??p.CreatedAt,Direction="IN"};
        var fees=from f in ShippingChargeRules.FeesAt(store,at) join shipment in store.Set<Shipment>() on f.Charge.ShipmentId equals shipment.Id
            let offset=store.Set<CarrierChargeAllocation>().Where(a=>a.ShippingChargeId==f.Charge.Id&&a.OccurredAt<at).Sum(a=>(decimal?)a.Amount)??0m
            let paid=-(store.Set<ShopLedgerEntry>().Where(e=>e.Type=="CARRIER_CASH"&&e.SourceId==f.Charge.Id&&e.CreatedAt<at).Sum(e=>(decimal?)e.CashAmount)??0m)
            where f.At!=null&&f.At<at&&f.Amount-f.CarrierCost>offset+paid
            select new FinanceRecordDto{Id=f.Charge.Id,Type="CARRIER_PAYABLE",Category="PAYABLE",Code=shipment.TrackingCode,OrderId=shipment.OrderId,
                StoreId=f.Charge.StoreId,StoreName="GHN",Amount=f.Amount-f.CarrierCost-offset-paid,FeeAmount=0m,
                SecondaryAmount=offset+paid,Status="PAYABLE",Reference=f.Charge.Reference,Reason=f.Charge.Reason,
                PaymentMethod=store.Set<Payment>().Where(p=>p.OrderId==shipment.OrderId).Select(p=>p.PaymentMethod).FirstOrDefault()??"",CreatedAt=f.At!.Value,Direction="OUT"};
        var credits=from b in ShippingChargeRules.BalancesAt(store,at) join shipment in store.Set<Shipment>() on b.Fee.Charge.ShipmentId equals shipment.Id
            where b.Fee.At!=null&&b.Outstanding<0
            select new FinanceRecordDto{Id=b.Fee.Charge.Id,Type="CARRIER_FEE_CREDIT",Category="RECEIVABLE",Code=shipment.TrackingCode,OrderId=shipment.OrderId,
                StoreId=b.Fee.Charge.StoreId,StoreName="GHN",Amount=-b.Outstanding,FeeAmount=0m,SecondaryAmount=b.Paid+b.Offset,Status="RECEIVABLE",
                Reference=b.Fee.Charge.Reference,Reason="Phí GHN đã thanh toán vượt hóa đơn sau điều chỉnh; cần đối chiếu khoản GHN hoàn lại.",
                PaymentMethod=store.Set<Payment>().Where(p=>p.OrderId==shipment.OrderId).Select(p=>p.PaymentMethod).FirstOrDefault()??"",
                CreatedAt=store.Set<ShippingChargeEvent>().Where(e=>e.ShippingChargeId==b.Fee.Charge.Id&&e.Amount<0&&e.OccurredAt<at).Max(e=>(DateTimeOffset?)e.OccurredAt)??b.Fee.At!.Value,Direction="IN"};
        return cod.Concat(fees).Concat(credits).Concat(PeriodCodReceiptRecords(at)).Concat(PeriodFeePaymentRecords(at,true))
            .Concat(CarrierFeeControlRecords(at,false,true)).Concat(CarrierFeeControlRecords(at,true,true));
    }
}
