using BCOBCA.BLL.Common;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace BCOBCA.BLL.Services;

public sealed partial class ReturnShipmentService(ICommerceStore store,GhnQuoteClient client,MarketplaceLedgerService ledger,IConfiguration? config = null)
{
    public async Task<bool> SyncOneFeeAsync(CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var shipment = await store.Set<ReturnShipment>().Where(s => (s.Status == "DELIVERED" || s.Status == "CANCELLED" || s.Status == "FAILED") && s.TrackingCode != "" && (s.NextAttemptAt == null || s.NextAttemptAt <= now) && !store.Set<ShippingCharge>().Any(c => c.Reference == "return-waybill:" + s.Id)).OrderBy(s => s.NextAttemptAt).ThenBy(s => s.Id).FirstOrDefaultAsync(ct);
        if (shipment == null) return false;
        shipment.NextAttemptAt = now.AddMinutes(5); await store.SaveChangesAsync(ct);
        try
        {
            var invoice = await client.ServiceInvoiceAsync(shipment.GhnShopId,shipment.TrackingCode,ct);
            // All verified legs belong to this physical return waybill, including
            // its return to the buyer after an unsuccessful handover to the shop.
            await ledger.RecordReturnWaybillFeeAsync(shipment.Id,new(invoice.OutboundAmount + invoice.ReturnAmount,invoice.EvidenceJson),ct);
        }
        catch (BusinessException) { /* A delivery remains valid while its invoice is retried. */ }
        return true;
    }
}
