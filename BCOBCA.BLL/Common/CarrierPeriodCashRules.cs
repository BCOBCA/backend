using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Common;

public static class CarrierPeriodCashRules
{
    public static IQueryable<ShippingChargeRules.RecordedFee> Charges(ICommerceStore store)=>ShippingChargeRules.Movements(store)
        .Where(f=>store.Set<Shipment>().Any(s=>s.Id==f.Charge.ShipmentId&&s.Carrier=="GHN"));
    public static IQueryable<CarrierCodTransfer> CodReceipts(ICommerceStore store)
        =>store.Set<CarrierCodTransfer>().Where(t=>t.IsPeriodReceipt&&t.Status=="CONFIRMED"&&t.ReceivedAt!=null);
    public static IQueryable<CarrierFeePayment> FeePayments(ICommerceStore store)
        =>store.Set<CarrierFeePayment>().Where(t=>t.IsPeriodPayment);

    // Cash recorded for a period reduces the carrier control account, without
    // assigning ownership of that payment to any particular shipment or shop.
    public static async Task<decimal> OutstandingAsync(ICommerceStore store,bool cod,DateTimeOffset at,CancellationToken ct)
    {
        at=at.ToUniversalTime();
        if(cod)return await CarrierCollectionRules.Rows(store).Where(c=>c.At<=at).SumAsync(c=>c.Amount,ct)
            -await store.Set<PlatformReceipt>().Where(r=>r.Source=="COD"&&r.ReceivedAt<=at).SumAsync(r=>r.Amount,ct)
            -await CodReceipts(store).Where(r=>r.ReceivedAt<=at).SumAsync(r=>r.Amount,ct);
        return await Charges(store).Where(f=>f.At!=null&&f.At<=at).SumAsync(f=>f.Amount-f.CarrierCost,ct)
            +await store.Set<ShopLedgerEntry>().Where(e=>e.Type=="CARRIER_CASH"&&e.CreatedAt<=at).SumAsync(e=>e.CashAmount,ct)
            -await store.Set<CarrierChargeAllocation>().Where(e=>e.OccurredAt<=at).SumAsync(e=>e.Amount,ct)
            -await FeePayments(store).Where(p=>p.PaidAt<=at).SumAsync(p=>p.Amount,ct);
    }
}
