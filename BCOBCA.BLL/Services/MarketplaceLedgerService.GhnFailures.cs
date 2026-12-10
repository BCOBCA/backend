using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class MarketplaceLedgerService
{
    internal async Task RecordVerifiedGhnFailureAsync(Guid shipmentId,string status,string? reasonCode,DateTimeOffset at,CancellationToken ct)
    {
        await using var tx=await store.BeginTransactionAsync(ct);
        _=await store.Set<Shipment>().FromSqlInterpolated($"SELECT *, xmin FROM \"Shipments\" WHERE \"Id\"={shipmentId} FOR UPDATE").AsNoTracking().SingleAsync(ct);
        var shipment=await store.Set<Shipment>().AsNoTracking().SingleAsync(s=>s.Id==shipmentId,ct);
        var previous=await store.Set<AuditLog>().Where(a=>a.EntityType=="Shipment"&&a.EntityId==shipmentId&&a.Action=="GHN_FAILURE_REASON_VERIFIED")
            .OrderByDescending(a=>a.CreatedAt).FirstOrDefaultAsync(ct);
        var old=previous?.Details==null?null:JsonSerializer.Deserialize<ShippingSource>(previous.Details);
        if(old?.ProviderAt>at)return;
        var code=reasonCode??"";
        if(code.Length>100)throw new BusinessException("Mã lý do GHN không hợp lệ.",400);
        if(string.IsNullOrEmpty(code)&&(status is "return" or "returning" or "returned"))code=old?.ProviderReasonCode??"";
        var cause=status is "lost" or "damage" or "scrap"?"CARRIER_INCIDENT":ShippingOutcomeRules.GhnCause(code);
        if(old?.ProviderAt==at&&old.ProviderReasonCode==code&&old.Conclusion.Cause==cause)return;
        var snapshot=new ShippingSource(shipment.OrderId,"GHN",shipmentId,null,new(cause,"GHN:callback:"+shipment.TrackingCode),"Lý do vận chuyển được xác thực từ GHN.",code,at);
        var recordedAt=DateTimeOffset.UtcNow;if(previous!=null&&recordedAt<=previous.CreatedAt)recordedAt=previous.CreatedAt.AddTicks(10);
        store.Set<AuditLog>().Add(new(){EntityType="Shipment",EntityId=shipmentId,Action="GHN_FAILURE_REASON_VERIFIED",CreatedAt=recordedAt,Details=JsonSerializer.Serialize(snapshot)});
        await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);
    }

    internal async Task RecordFailedGhnInvoiceAsync(Guid shipmentId,string status,GhnServiceInvoice invoice,DateTimeOffset providerAt,CancellationToken ct)
    {
        await using var tx=await store.BeginTransactionAsync(ct);
        var shipment=await store.Set<Shipment>().AsNoTracking().SingleAsync(s=>s.Id==shipmentId,ct);
        if(shipment.Carrier!="GHN"||status is not("returned" or "lost" or "damage" or "scrap" or "cancel"))throw new BusinessException("Chờ kết quả vận chuyển đã được GHN xác thực.",409);
        var outbound=await store.Set<ShippingCharge>().SingleOrDefaultAsync(c=>c.ShipmentId==shipmentId&&c.Kind=="OUTBOUND"&&c.Reference=="estimate:"+shipmentId,ct);
        if(outbound?.StoreId==null)return;
        await MarketplaceLedger.CoordinateAsync(store,outbound.StoreId.Value,ct);
        if(invoice.ReturnAmount>0&&status!="returned"&&!await store.Set<ShipmentEvent>().AnyAsync(e=>e.ShipmentId==shipmentId
            &&(e.Status=="return"||e.Status=="returning"||e.Status=="return_transporting")&&e.Type=="switch_status",ct))
            throw new BusinessException("Chưa đủ bằng chứng vận chuyển hoàn thực tế; cần đối soát phần phí hoàn GHN.",409);
        var charges=new List<(ShippingCharge Charge,decimal Amount)>{(outbound,invoice.OutboundAmount)};
        var returnReference="estimate:"+shipmentId+":return";
        if(invoice.ReturnAmount>0||await store.Set<ShippingCharge>().AnyAsync(c=>c.ShipmentId==shipmentId&&c.Reference==returnReference,ct))
        {
            var returning=await store.Set<ShippingCharge>().SingleOrDefaultAsync(c=>c.ShipmentId==shipmentId&&c.Reference==returnReference,ct);
            if(returning==null)
            {
                // Start as an unconfirmed estimate so baseline cannot invent an invoice.
                returning=new ShippingCharge{ShipmentId=shipmentId,StoreId=outbound.StoreId,Kind="RETURN_TO_SENDER",Payer="UNASSIGNED",Reference=returnReference};
                store.Set<ShippingCharge>().Add(returning);await store.SaveChangesAsync(ct);
                // The immutable reference remains an estimate marker until actual events exist.
            }
            charges.Add((returning,invoice.ReturnAmount));
        }
        foreach(var item in charges.OrderBy(c=>c.Charge.Id))
        {
            var state=await ShippingStateAsync(null,item.Charge.Id,null,ct);
            var manual=await store.Set<ShippingChargeEvent>().AnyAsync(e=>e.ShippingChargeId==item.Charge.Id&&e.Kind=="INVOICE"&&!e.Reference.StartsWith("ghn-"),ct);
            if(manual)continue;
            if(state.Fee.ActualInvoice&&!await store.Set<ShippingChargeEvent>().AnyAsync(e=>e.ShippingChargeId==item.Charge.Id&&e.Kind=="INVOICE"&&e.Reference.StartsWith("ghn-"),ct))continue;
            if(state.Fee.ActualInvoice&&state.Fee.Amount==item.Amount)continue;
            var now=DateTimeOffset.UtcNow;
            var day=CommerceRules.VietnamDate(providerAt);var month=new DateOnly(day.Year,day.Month,1);
            var adjusted=state.Fee.ActualInvoice||await store.Set<ClosedFinancePeriod>().AnyAsync(p=>p.Month==month,ct)||await CarrierMonthlyRules.IsClosedAsync(store,providerAt,ct);
            var at=adjusted?now:providerAt;await FinancialPeriodRules.RequireOpenAsync(store,at,ct);
            var before=Allocation(state.Fee);
            var lastDecision=await store.Set<ShippingChargeEvent>().Where(e=>e.ShippingChargeId==item.Charge.Id&&e.Kind=="LIABILITY")
                .OrderByDescending(e=>e.CreatedAt).ThenByDescending(e=>e.Id).FirstOrDefaultAsync(ct);
            var target=lastDecision?.Cause switch{
                "SHOP_FAULT"=>new ShippingAllocation(0,item.Amount,0,0,0),
                "PLATFORM_FAULT" or "CUSTOMER_REFUSAL" or "CUSTOMER_UNREACHABLE" or "CUSTOMER_CHANGE_IN_TRANSIT"=>new ShippingAllocation(item.Amount,0,0,0,0),
                _=>lastDecision!=null&&(lastDecision.Reference.StartsWith("shipping-liability:")||lastDecision.Reference.StartsWith("shipping-related:"))
                    ?ScaleAllocation(before,state.Fee.Amount,item.Amount):new ShippingAllocation(0,0,0,item.Amount,0)};
            var hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new{Status=status,item.Amount,providerAt,Previous=state.Last.Id}))));
            await ShippingMovementAsync(null,state.Charge,state.Order,state.Last,"INVOICE","ghn-failed-fee:"+item.Charge.Id+":"+hash[..24],item.Amount-state.Fee.Amount,
                before,target,at,"GHN_VERIFIED_FAILURE","GHN:soc:"+shipment.TrackingCode,
                JsonSerializer.Serialize(new{OriginalAt=providerAt,PostedAsAdjustment=adjusted,Invoice=JsonSerializer.Deserialize<JsonElement>(invoice.EvidenceJson)}),
                "Tự động ghi nhận phí thực tế của vận đơn giao không thành công.",ct);
            item.Charge.ActualAmount=item.Amount;item.Charge.ActualConfirmedAt=at;
            await store.SaveChangesAsync(ct);
        }
        await tx.CommitAsync(ct);
    }
}
