using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Common;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class AdminFinanceService
{
    public async Task<CarrierMonthlyPositionDto> CarrierMonthlyPositionAsync(Guid actor,CancellationToken ct)
    {
        await using var tx=await store.BeginTransactionAsync(ct);await ledger.RequireAdminAsync(actor,ct);
        var result=await CarrierMonthlyRules.PositionAsync(store,DateTimeOffset.UtcNow,ct);await tx.CommitAsync(ct);return result;
    }
    private IQueryable<CarrierCollectionRules.CollectionRow> CarrierCollections()=>CarrierCollectionRules.Rows(store);

    public async Task<CarrierPeriodDto> CarrierPeriodAsync(Guid actor,FinancePeriod q,CancellationToken ct)
    {
        var (from,_,end)=Range(q);await using var tx=await store.BeginTransactionAsync(ct);await ledger.RequireAdminAsync(actor,ct);
        var collections=CarrierCollections();var receipts=store.Set<PlatformReceipt>().Where(r=>r.Source=="COD");
        var fees=CarrierPeriodCashRules.Charges(store).Where(c=>c.At!=null);
        var paid=store.Set<ShopLedgerEntry>().Where(e=>e.Type=="CARRIER_CASH");var offsets=store.Set<CarrierChargeAllocation>().AsQueryable();
        if(q.StoreId!=null||q.PaymentMethod is not(null or "" or "ALL")){
            var orders=store.Set<Order>().Where(o=>(q.StoreId==null||store.Set<OrderItem>().Any(i=>i.OrderId==o.Id&&i.StoreId==q.StoreId))
                &&(q.PaymentMethod==null||q.PaymentMethod==""||q.PaymentMethod=="ALL"||store.Set<Payment>().Any(p=>p.OrderId==o.Id&&p.PaymentMethod==q.PaymentMethod))).Select(o=>o.Id);
            collections=collections.Where(c=>orders.Contains(c.OrderId));
            receipts=receipts.Where(r=>store.Set<Payment>().Any(p=>p.Id==r.PaymentId&&orders.Contains(p.OrderId)));
            fees=fees.Where(f=>store.Set<Shipment>().Any(s=>s.Id==f.Charge.ShipmentId&&orders.Contains(s.OrderId)));
            var chargeIds=fees.Select(f=>f.Charge.Id);
            paid=paid.Where(e=>e.SourceId!=null&&chargeIds.Contains(e.SourceId.Value));offsets=offsets.Where(a=>chargeIds.Contains(a.ShippingChargeId));
        }

        var openingCod=await collections.Where(c=>c.At<from).SumAsync(c=>c.Amount,ct)-await receipts.Where(r=>r.ReceivedAt<from).SumAsync(r=>r.Amount,ct);
        var collected=await collections.Where(c=>c.At>=from&&c.At<end).SumAsync(c=>c.Amount,ct);
        var received=await receipts.Where(r=>r.ReceivedAt>=from&&r.ReceivedAt<end).SumAsync(r=>r.CashAmount,ct);
        var legacyCod=await receipts.Where(r=>r.ReceivedAt>=from&&r.ReceivedAt<end).SumAsync(r=>r.OffsetAmount,ct);
        var openingFees=await fees.Where(c=>c.At<from).SumAsync(c=>c.Amount-c.CarrierCost,ct)
            +await paid.Where(c=>c.CreatedAt<from).SumAsync(c=>c.CashAmount,ct)-await offsets.Where(c=>c.OccurredAt<from).SumAsync(c=>c.Amount,ct);
        var charged=await fees.Where(c=>c.At>=from&&c.At<end).SumAsync(c=>c.Amount-c.CarrierCost,ct);
        var cash=-await paid.Where(c=>c.CreatedAt>=from&&c.CreatedAt<end).SumAsync(c=>c.CashAmount,ct);
        var legacyFees=await offsets.Where(c=>c.OccurredAt>=from&&c.OccurredAt<end).SumAsync(c=>c.Amount,ct);
        if(q.StoreId==null&&q.PaymentMethod is null or "" or "ALL" or "COD"){
            var periodReceipts=CarrierPeriodCashRules.CodReceipts(store);
            openingCod-=await periodReceipts.Where(r=>r.ReceivedAt<from).SumAsync(r=>r.Amount,ct);
            received+=await periodReceipts.Where(r=>r.ReceivedAt>=from&&r.ReceivedAt<end).SumAsync(r=>r.Amount,ct);
        }
        if(q.StoreId==null&&q.PaymentMethod is null or "" or "ALL"){
            var periodPayments=CarrierPeriodCashRules.FeePayments(store);
            openingFees-=await periodPayments.Where(p=>p.PaidAt<from).SumAsync(p=>p.Amount,ct);
            cash+=await periodPayments.Where(p=>p.PaidAt>=from&&p.PaidAt<end).SumAsync(p=>p.Amount,ct);
        }
        await tx.CommitAsync(ct);
        return new(openingCod,collected,received,legacyCod,openingCod+collected-received-legacyCod,openingFees,charged,cash,legacyFees,openingFees+charged-cash-legacyFees);
    }
}
