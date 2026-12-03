using BCOBCA.BLL.Common;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class GhnFulfillmentService
{
    public async Task<bool> SyncOneFailedFeeAsync(CancellationToken ct)
    {
        var now=DateTimeOffset.UtcNow;
        var shipment=await store.Set<Shipment>().AsNoTracking().Where(s=>s.Carrier=="GHN"&&s.GhnShopId!=null&&s.TrackingCode!=""
            &&(s.Status=="returned"||s.Status=="lost"||s.Status=="damage"||s.Status=="scrap"||s.Status=="cancel")
            &&(s.NextAttemptAt==null||s.NextAttemptAt<=now)
            &&store.Set<ShippingCharge>().Any(c=>c.ShipmentId==s.Id&&c.Reference=="estimate:"+s.Id))
            .OrderBy(s=>s.NextAttemptAt).ThenBy(s=>s.Id).FirstOrDefaultAsync(ct);
        if(shipment==null)return false;
        await TrySyncFailedFeesAsync(new(shipment.GhnShopId!.Value,shipment.TrackingCode,"","update_fee",shipment.Status,shipment.ProviderUpdatedAt??now),ct);
        return true;
    }

    private async Task TrySyncFailedFeesAsync(GhnCallback input,CancellationToken ct)
    {
        if(input.ReasonCode?.Length>100)throw new BusinessException("Mã lý do GHN không hợp lệ.",400);
        var shipment=await store.Set<Shipment>().SingleOrDefaultAsync(s=>s.Carrier=="GHN"&&s.TrackingCode==input.OrderCode&&s.GhnShopId==input.ShopID,ct);
        if(shipment==null)return;
        if(!string.IsNullOrEmpty(input.ClientOrderCode)&&!await store.Set<Order>().AnyAsync(o=>o.Id==shipment.OrderId&&o.OrderCode==input.ClientOrderCode,ct))
            throw new BusinessException("Mã đơn GHN không khớp.",400);
        await store.ReloadAsync(shipment,ct);shipment.NextAttemptAt=DateTimeOffset.UtcNow.AddMinutes(5);await store.SaveChangesAsync(ct);
        try
        {
            var verified=await client.ShipmentStateAsync(input.ShopID,input.OrderCode,ct);
            if(verified.Status!=input.Status)return;
            var at=verified.UpdatedAt??DateTimeOffset.UtcNow;
            if(at>DateTimeOffset.UtcNow.AddMinutes(5))throw new BusinessException("Thời điểm phí GHN chưa hợp lệ.",503);
            // A callback reason belongs to the provider version carrying that time.
            var reasonCurrent=string.IsNullOrEmpty(input.ReasonCode)||verified.UpdatedAt!=null&&Math.Abs((verified.UpdatedAt.Value-input.Time).TotalSeconds)<=1;
            if(reasonCurrent)await ledger.RecordVerifiedGhnFailureAsync(shipment.Id,verified.Status,input.ReasonCode,at,ct);
            if(input.Status is not("returned" or "lost" or "damage" or "scrap" or "cancel"))return;
            if(!await store.Set<ShippingCharge>().AnyAsync(c=>c.ShipmentId==shipment.Id&&c.Reference=="estimate:"+shipment.Id,ct))return;
            var invoice=await client.ServiceInvoiceAsync(input.ShopID,input.OrderCode,ct);
            await ledger.RecordFailedGhnInvoiceAsync(shipment.Id,verified.Status,invoice,at,ct);
            shipment.NextAttemptAt=at<DateTimeOffset.UtcNow.AddDays(-93)?DateTimeOffset.UtcNow.AddDays(1):DateTimeOffset.UtcNow.AddMinutes(30);await store.SaveChangesAsync(ct);
        }
        catch(BusinessException)
        {
            // Keep verified operational state, pending fees and the retry schedule.
        }
        catch(Exception ex) when(DatabaseConflicts.IsConcurrency(ex))
        {
            // Preserve the independent retry schedule; never replay a failed
            // financial transaction in a context carrying rolled-back changes.
        }
    }
}
