using System.Text.Json;
using BCOBCA.BLL.Common;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class MarketplaceLedgerService
{
    internal async Task RecordDeliveredGhnFeeAsync(Guid shipmentId,GhnServiceFee invoice,DateTimeOffset deliveredAt,CancellationToken ct)
    {
        await using var tx=await store.BeginTransactionAsync(ct);
        var charge=await store.Set<ShippingCharge>().SingleOrDefaultAsync(c=>c.ShipmentId==shipmentId&&c.Kind=="OUTBOUND"&&c.Reference=="estimate:"+shipmentId,ct);
        if(charge==null)return;
        var state=await ShippingStateAsync(null,charge.Id,null,ct);
        await MarketplaceLedger.CoordinateAsync(store,charge.StoreId!.Value,ct);
        var now=DateTimeOffset.UtcNow;
        var paid=await CarrierCollectionRules.EarnedPayments(store).AnyAsync(e=>e.Payment.OrderId==state.Order.Id,ct);
        var disputed=await MarketplaceLedger.AfterSalesDisputedOrderIds(store).ContainsAsync(state.Order.Id,ct);
        var decision=await store.Set<ShippingChargeEvent>().Where(e=>e.ShippingChargeId==charge.Id&&e.Kind=="LIABILITY")
            .OrderByDescending(e=>e.CreatedAt).ThenByDescending(e=>e.Id).FirstOrDefaultAsync(ct);
        if(state.Fee.ActualInvoice)
        {
            // A later full COD collection changes contributions, never the invoice
            // amount/date or a responsibility decision already made by an admin.
            if(!paid||disputed||decision!=null
                ||await store.Set<ShippingChargeEvent>().AnyAsync(e=>e.ShippingChargeId==charge.Id&&e.Kind=="INVOICE"&&e.Reference!="ghn-delivered-fee:"+charge.Id,ct)
                ||!await store.Set<ShippingChargeEvent>().AnyAsync(e=>e.ShippingChargeId==charge.Id&&e.Cause=="GHN_DELIVERY_PAYMENT_PENDING",ct))return;
            await FinancialPeriodRules.RequireOpenAsync(store,now,ct);
            await ShippingMovementAsync(null,charge,state.Order,state.Last,"LIABILITY","ghn-payment-allocation:"+charge.Id,0,
                Allocation(state.Fee),SuccessfulShippingAllocation(state.Order,state.Fee.Amount),now,"SUCCESS","GHN:payment:"+state.Shipment.TrackingCode,
                JsonSerializer.Serialize(new{Source="GHN_PAYMENT_ALLOCATION"}),"Tự động phân bổ phí sau khi có đủ bằng chứng khách thanh toán.",ct);
            await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);return;
        }
        var day=CommerceRules.VietnamDate(deliveredAt);var month=new DateOnly(day.Year,day.Month,1);
        var adjusted=await store.Set<ClosedFinancePeriod>().AnyAsync(p=>p.Month==month,ct)||await CarrierMonthlyRules.IsClosedAsync(store,deliveredAt,ct);
        var at=adjusted?now:deliveredAt;
        await FinancialPeriodRules.RequireOpenAsync(store,at,ct);
        var cause=decision?.Cause;
        if(cause==null&&paid&&!disputed)cause="SUCCESS";
        var after=cause switch{
            "SUCCESS"=>SuccessfulShippingAllocation(state.Order,invoice.Amount),
            "SHOP_FAULT"=>new ShippingAllocation(0,invoice.Amount,0,0,0),
            "PLATFORM_FAULT" or "CUSTOMER_REFUSAL" or "CUSTOMER_UNREACHABLE" or "CUSTOMER_CHANGE_IN_TRANSIT"=>new ShippingAllocation(invoice.Amount,0,0,0,0),
            _=>new ShippingAllocation(0,0,0,invoice.Amount,0)};
        var details=JsonSerializer.Serialize(new{Source="GHN_SOC",OriginalAt=deliveredAt,PostedAsAdjustment=adjusted,Invoice=JsonSerializer.Deserialize<JsonElement>(invoice.EvidenceJson)});
        await ShippingMovementAsync(null,charge,state.Order,state.Last,"INVOICE","ghn-delivered-fee:"+charge.Id,invoice.Amount-state.Fee.Amount,
            Allocation(state.Fee),after,at,cause==null&&(!paid||disputed)?"GHN_DELIVERY_PAYMENT_PENDING":"GHN_VERIFIED_DELIVERY","GHN:soc:"+state.Shipment.TrackingCode,details,"Tự động ghi nhận phí dịch vụ GHN khi giao thành công.",ct);
        charge.ActualAmount=invoice.Amount;charge.ActualConfirmedAt=at;
        Audit(null,"GHN_SERVICE_FEE_RECORDED",charge.Id,details:new{invoice.Amount,OriginalAt=deliveredAt,OccurredAt=at});
        await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);
    }
}
