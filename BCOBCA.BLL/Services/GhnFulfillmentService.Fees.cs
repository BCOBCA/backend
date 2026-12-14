using BCOBCA.BLL.Common;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace BCOBCA.BLL.Services;

public sealed partial class GhnFulfillmentService
{
    private IQueryable<Shipment> DeliveredFees()=>store.Set<Shipment>().Where(s=>s.Carrier=="GHN"&&s.GhnShopId!=null
        &&(s.Status=="delivered"||s.Status=="DELIVERED")&&s.TrackingCode!=""
        &&store.Set<ShippingCharge>().Any(c=>c.ShipmentId==s.Id&&c.Kind=="OUTBOUND"&&c.Reference=="estimate:"+s.Id));

    private IQueryable<Shipment> PendingDeliveredFees()
    {
        var recent=DateTimeOffset.UtcNow.AddDays(-Math.Clamp(config?.GetValue<int?>("Shipping:Ghn:DeliveredFeeRecheckDays")??90,1,365));
        var ready=ReadyDeliveredContributions();
        return DeliveredFees().Where(s=>s.DeliveredAt>=recent||ready.Any(r=>r.Id==s.Id)
            ||store.Set<ShippingCharge>().Any(c=>c.ShipmentId==s.Id&&c.Kind=="OUTBOUND"&&c.Reference=="estimate:"+s.Id&&c.ActualAmount==null));
    }

    private IQueryable<Shipment> ReadyDeliveredContributions()=>DeliveredFees().Where(s=>
        store.Set<ShippingCharge>().Any(c=>c.ShipmentId==s.Id&&c.Kind=="OUTBOUND"&&c.Reference=="estimate:"+s.Id
            &&store.Set<ShippingChargeEvent>().Any(e=>e.ShippingChargeId==c.Id&&e.Cause=="GHN_DELIVERY_PAYMENT_PENDING")
                &&!store.Set<ShippingChargeEvent>().Any(e=>e.ShippingChargeId==c.Id&&e.Kind=="LIABILITY")
                &&!store.Set<ShippingChargeEvent>().Any(e=>e.ShippingChargeId==c.Id&&e.Kind=="INVOICE"&&!e.Reference.StartsWith("ghn-delivered-fee:")&&!e.Reference.StartsWith("ghn-delivered-adjustment:"))
                &&CarrierCollectionRules.EarnedPayments(store).Any(e=>e.Payment.OrderId==s.OrderId)
                &&!MarketplaceLedger.AfterSalesDisputedOrderIds(store).Contains(s.OrderId)));

    public async Task<bool> SyncOneDeliveredFeeAsync(CancellationToken ct)
    {
        var now=DateTimeOffset.UtcNow;
        var retryWindowEnd=now.AddMinutes(5);var ready=ReadyDeliveredContributions();
        // Newly cleared contributions bypass the daily recheck, while the short
        // provider-failure backoff still prevents a tight retry loop.
        var id=await PendingDeliveredFees().Where(s=>s.NextAttemptAt==null||s.NextAttemptAt<=now
                ||s.NextAttemptAt>retryWindowEnd&&ready.Any(r=>r.Id==s.Id))
            .OrderBy(s=>s.NextAttemptAt).ThenBy(s=>s.Id).Select(s=>(Guid?)s.Id).FirstOrDefaultAsync(ct);
        if(id==null)return false;
        await TrySyncDeliveredFeeAsync(id.Value,ct);return true;
    }

    private async Task TrySyncDeliveredFeeAsync(Guid shipmentId,CancellationToken ct)
    {
        var shipment=await DeliveredFees().AsNoTracking().SingleOrDefaultAsync(s=>s.Id==shipmentId,ct);
        if(shipment==null)return;
        // Persist a bounded retry delay independently of invoice/delivery transactions.
        var tracked=await store.Set<Shipment>().SingleAsync(s=>s.Id==shipmentId,ct);
        await store.ReloadAsync(tracked,ct);
        tracked.NextAttemptAt=DateTimeOffset.UtcNow.AddMinutes(5);await store.SaveChangesAsync(ct);
        try
        {
            var verified=await client.ShipmentStateAsync(shipment.GhnShopId!.Value,shipment.TrackingCode,ct);
            if(verified.Status!="delivered")return;
            var firstVerifiedDelivery=await store.Set<ShipmentEvent>().Where(e=>e.ShipmentId==shipment.Id
                &&(e.Status=="delivered"||e.Status=="DELIVERED")&&(e.Type=="create"||e.Type=="switch_status"||e.Type=="cod"))
                .MinAsync(e=>(DateTimeOffset?)e.OccurredAt,ct);
            var at=firstVerifiedDelivery??verified.UpdatedAt??DateTimeOffset.UtcNow;
            if(at>DateTimeOffset.UtcNow.AddMinutes(5))throw new BusinessException("Mốc phí GHN chưa hợp lệ.",503);
            var fee=await client.ServiceFeeAsync(shipment.GhnShopId.Value,shipment.TrackingCode,ct);
            await ledger.RecordDeliveredGhnFeeAsync(shipmentId,fee,at,ct);
            // Pending contributions still need periodic invoice reconciliation.
            tracked.NextAttemptAt=DateTimeOffset.UtcNow.AddHours(Math.Clamp(config?.GetValue<int?>("Shipping:Ghn:DeliveredFeeRecheckHours")??24,1,168));
            await store.SaveChangesAsync(ct);
        }
        catch(BusinessException)
        {
            // Verified delivery/customer collection stay committed. The pending quote
            // remains visible and the worker retries without treating it as money owed.
        }
        catch(Exception ex) when(DatabaseConflicts.IsConcurrency(ex))
        {
            // A competing writer owns this fee. Its transaction must finish first;
            // our separately persisted retry time remains valid after rollback.
        }
    }

}
