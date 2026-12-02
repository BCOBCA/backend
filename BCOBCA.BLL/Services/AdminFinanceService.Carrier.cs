using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Common;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class AdminFinanceService
{
    private sealed class CollectionRow { public Guid Id { get; init; } public Guid OrderId { get; init; } public decimal Amount { get; init; } public DateTimeOffset At { get; init; } }
    private IQueryable<CollectionRow> CarrierCollections()=>
        (from c in store.Set<CarrierCodCollection>() join s in store.Set<Shipment>() on c.ShipmentId equals s.Id select new CollectionRow{Id=c.Id,OrderId=s.OrderId,Amount=c.Amount,At=c.CollectedAt})
        .Concat(from s in store.Set<Shipment>() join p in store.Set<Payment>() on s.OrderId equals p.OrderId
            where s.Carrier=="GHN" && p.PaymentMethod=="COD" && s.CollectedCodAmount>0 && !store.Set<CarrierCodCollection>().Any(c=>c.ShipmentId==s.Id)
            select new CollectionRow{Id=s.Id,OrderId=s.OrderId,Amount=s.CollectedCodAmount,At=s.DeliveredAt??p.PaidAt??p.CreatedAt})
        // Legacy COD deliveries may predate the separate collection ledger. A paid,
        // delivered shipment is collection evidence, not evidence of bank remittance.
        // Never override explicit/partial collections or allocate an order total to multiple shipments.
        .Concat(from s in store.Set<Shipment>() join p in store.Set<Payment>() on s.OrderId equals p.OrderId
            where s.Carrier=="GHN" && p.PaymentMethod=="COD" && p.Amount>0
                && (p.Status=="PAID" || p.Status=="PARTIALLY_REFUNDED" || p.Status=="REFUNDED")
                && (s.Status=="delivered" || s.Status=="DELIVERED") && s.DeliveredAt!=null && s.CollectedCodAmount==0
                && !store.Set<CarrierCodCollection>().Any(c=>c.ShipmentId==s.Id)
                && !store.Set<Shipment>().Any(other=>other.OrderId==s.OrderId && other.Id!=s.Id)
            select new CollectionRow{Id=s.Id,OrderId=s.OrderId,Amount=p.Amount,At=s.DeliveredAt!.Value});

    public async Task<CarrierPeriodDto> CarrierPeriodAsync(Guid actor,FinancePeriod q,CancellationToken ct)
    {
        var (from,_,end)=Range(q);await using var tx=await store.BeginTransactionAsync(ct);await ledger.RequireAdminAsync(actor,ct);
        var collections=CarrierCollections();var receipts=store.Set<PlatformReceipt>().Where(r=>r.Source=="COD");
        var fees=ShippingChargeRules.Fees(store).Where(c=>c.Charge.Payer!="CARRIER"&&c.At!=null);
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
        var openingFees=await fees.Where(c=>c.At<from).SumAsync(c=>c.Amount,ct)
            +await paid.Where(c=>c.CreatedAt<from).SumAsync(c=>c.CashAmount,ct)-await offsets.Where(c=>c.OccurredAt<from).SumAsync(c=>c.Amount,ct);
        var charged=await fees.Where(c=>c.At>=from&&c.At<end).SumAsync(c=>c.Amount,ct);
        var cash=-await paid.Where(c=>c.CreatedAt>=from&&c.CreatedAt<end).SumAsync(c=>c.CashAmount,ct);
        var legacyFees=await offsets.Where(c=>c.OccurredAt>=from&&c.OccurredAt<end).SumAsync(c=>c.Amount,ct);
        await tx.CommitAsync(ct);
        return new(openingCod,collected,received,legacyCod,openingCod+collected-received-legacyCod,openingFees,charged,cash,legacyFees,openingFees+charged-cash-legacyFees);
    }
}
