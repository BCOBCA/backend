using System.Text.Json;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class MarketplaceLedgerService
{
    private static string AutoShippingReference(Guid source,Guid charge)=>$"shipping-auto:{source}:{charge}";

    public async Task<ShippingAutomationWork[]> PendingAutomaticShippingAsync(CancellationToken ct)
    {
        var retryAfter=DateTimeOffset.UtcNow.AddMinutes(-5);
        var retry=store.Set<AuditLog>().Where(a=>a.Action=="SHIPPING_AUTO_RETRY"&&a.CreatedAt>retryAfter);
        var sources=ShippingSources();
        var fees=await (from source in sources join shipment in store.Set<Shipment>() on source.OrderId equals shipment.OrderId
            join fee in ShippingChargeRules.Fees(store) on shipment.Id equals fee.Charge.ShipmentId
            where fee.ActualInvoice
                &&(source.CaseType!="GHN"||source.CaseId==shipment.Id)
                &&!retry.Any(a=>a.EntityId==fee.Charge.Id)
                &&!store.Set<ShippingChargeEvent>().Any(e=>e.ShippingChargeId==fee.Charge.Id&&((e.Reference.StartsWith("shipping-liability:")||e.Reference.StartsWith("shipping-related:"))||e.Reference=="shipping-auto:"+source.Id+":"+fee.Charge.Id))
                &&!store.Set<AuditLog>().Any(a=>a.EntityId==source.Id&&a.EntityType=="ShippingAuto:"+fee.Charge.Id&&a.Action=="SHIPPING_AUTO_NOT_APPLICABLE")
            orderby source.At,fee.Charge.Id
            select new ShippingAutomationWork(source.Id,fee.Charge.Id)).Take(60).ToArrayAsync(ct);
        // Customer's original shipping refund entitlement does not wait for a carrier invoice.
        var refunds=await (from source in sources join order in store.Set<Order>() on source.OrderId equals order.Id
            where order.ShippingFee>order.ShippingDiscountAmount
                &&CarrierCollectionRules.EarnedPayments(store).Any(p=>p.Payment.OrderId==order.Id)
                &&!retry.Any(a=>a.EntityId==source.Id)
                &&!store.Set<AuditLog>().Any(a=>a.EntityId==source.Id&&a.Action=="SHIPPING_SOURCE_REFUND_READY")
            orderby source.At select new ShippingAutomationWork(source.Id,null)).Take(40).ToArrayAsync(ct);
        return fees.Concat(refunds).ToArray();
    }

    public async Task MarkAutomaticShippingRetryAsync(ShippingAutomationWork work,string message,CancellationToken ct)
    {
        store.Set<AuditLog>().Add(new(){EntityType="ShippingAutomation",EntityId=work.ChargeId??work.SourceId,Action="SHIPPING_AUTO_RETRY",
            Details=JsonSerializer.Serialize(new{work.SourceId,work.ChargeId,Reason=message}),CreatedAt=DateTimeOffset.UtcNow});
        await store.SaveChangesAsync(ct);
    }

    public async Task ProcessAutomaticShippingAsync(ShippingAutomationWork work,CancellationToken ct)
    {
        await using var tx=await store.BeginTransactionAsync(ct);
        var row=await ShippingSources().SingleOrDefaultAsync(a=>a.Id==work.SourceId,ct);
        if(row==null)return;
        var source=ReadShippingSource(row);var order=await store.Set<Order>().SingleAsync(o=>o.Id==row.OrderId,ct);
        var now=DateTimeOffset.UtcNow;await FinancialPeriodRules.RequireOpenAsync(store,now,ct);
        if(work.ChargeId==null)
        {
            if(await store.Set<AuditLog>().AnyAsync(a=>a.EntityId==row.Id&&a.Action=="SHIPPING_SOURCE_REFUND_READY",ct))return;
            var shops=await store.Set<OrderItem>().Where(i=>i.OrderId==order.Id&&i.StoreId!=null).Select(i=>i.StoreId!.Value).Distinct().OrderBy(x=>x).ToArrayAsync(ct);
            foreach(var shop in shops)await MarketplaceLedger.CoordinateAsync(store,shop,ct);
            if(source.Conclusion.Cause is "SHOP_FAULT" or "PLATFORM_FAULT")
            {
                if(!await CarrierCollectionRules.EarnedPayments(store).AnyAsync(p=>p.Payment.OrderId==order.Id,ct))return;
                await ApproveOriginalShippingRefundAsync(null,order,new(row.Id,source.Conclusion.Cause,source.Conclusion.EvidenceReference,source.Reason,source.CaseType,source.CaseId),ct);
            }
            store.Set<AuditLog>().Add(new(){EntityType="ShippingConclusion",EntityId=row.Id,Action="SHIPPING_SOURCE_REFUND_READY",CreatedAt=now});
            await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);return;
        }
        var id=work.ChargeId.Value;var reference=AutoShippingReference(row.Id,id);
        if(await store.Set<ShippingChargeEvent>().AnyAsync(e=>e.Reference==reference||e.ShippingChargeId==id&&(e.Reference.StartsWith("shipping-liability:")||e.Reference.StartsWith("shipping-related:")),ct))return;
        var state=await ShippingStateAsync(null,id,null,ct);
        if(await store.Set<ShippingChargeEvent>().AnyAsync(e=>e.Reference==reference||e.ShippingChargeId==id&&(e.Reference.StartsWith("shipping-liability:")||e.Reference.StartsWith("shipping-related:")),ct))return;
        if(state.Order.Id!=source.OrderId||!state.Fee.ActualInvoice)throw new BusinessException("Nguồn kết luận chưa khớp phí GHN thực tế.",409);
        if(source.CaseType=="GHN"&&source.CaseId!=state.Shipment.Id)return;
        await EnsureShippingRefundNotExecutingAsync(id,ct);
        var cause=source.Conclusion.Cause;
        var applicable=true;
        if(cause=="CUSTOMER_CHANGE_AFTER_DELIVERY"&&state.Charge.Kind!="CUSTOMER_RETURN")applicable=false;
        if(cause=="SUCCESS"&&state.Charge.Kind!="OUTBOUND")applicable=false;
        if(state.Charge.Kind=="CUSTOMER_RETURN")
        {
            if(source.RefundId==null)applicable=false;
            else
            {
                var links=await store.Set<ShippingChargeEvent>().Where(e=>e.ShippingChargeId==id&&e.CaseType=="REFUND"&&e.CaseId!=null).Select(e=>e.CaseId!.Value).Distinct().ToArrayAsync(ct);
                if(links.Length>0){if(links.Length!=1||links[0]!=source.RefundId)throw new BusinessException("Cần đối soát liên kết phí với hồ sơ trả hàng.",409);}
                else
                {
                    var returns=await store.Set<Refund>().Where(r=>r.Mode=="RETURN_REFUND"&&r.Status!="REJECTED"
                        &&store.Set<Payment>().Any(p=>p.Id==r.PaymentId&&p.OrderId==order.Id)).Select(r=>r.Id).ToArrayAsync(ct);
                    if(returns.Length!=1||returns[0]!=source.RefundId)throw new BusinessException("Chờ xác minh phí thuộc hồ sơ trả hàng nào.",409);
                }
            }
        }
        if(!applicable)
        {
            store.Set<AuditLog>().Add(new(){EntityType="ShippingAuto:"+id,EntityId=row.Id,Action="SHIPPING_AUTO_NOT_APPLICABLE",CreatedAt=now,
                Details="Phí không thuộc phạm vi hồ sơ hoặc cần xác minh liên kết hồ sơ trả hàng."});
            await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);return;
        }
        var peerRows=await ShippingSources().Where(s=>s.OrderId==order.Id).ToArrayAsync(ct);
        var manualSources=peerRows.Where(r=>r.CaseType!="GHN").Select(ReadShippingSource).ToArray();
        if(source.CaseType=="GHN"&&manualSources.Any(s=>!ShippingOutcomeRules.Interim(s.Conclusion.Cause)))
        {
            store.Set<AuditLog>().Add(new(){EntityType="ShippingAuto:"+id,EntityId=row.Id,Action="SHIPPING_AUTO_NOT_APPLICABLE",CreatedAt=now,Details="Áp dụng kết luận hồ sơ admin thay cho lý do vận chuyển ban đầu."});
            await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);return;
        }
        var peerCauses=(manualSources.Any(s=>!ShippingOutcomeRules.Interim(s.Conclusion.Cause))?manualSources:peerRows.Select(ReadShippingSource))
            .Where(s=>state.Charge.Kind!="CUSTOMER_RETURN"||s.RefundId==source.RefundId)
            .Select(s=>s.Conclusion.Cause).Where(c=>!ShippingOutcomeRules.Interim(c)&&(state.Charge.Kind=="CUSTOMER_RETURN"||c!="CUSTOMER_CHANGE_AFTER_DELIVERY")).Distinct().ToArray();
        if(ShippingOutcomeRules.Interim(cause)&&peerCauses.Length==1)
        {
            store.Set<AuditLog>().Add(new(){EntityType="ShippingAuto:"+id,EntityId=row.Id,Action="SHIPPING_AUTO_NOT_APPLICABLE",CreatedAt=now,
                Details="Giữ kết luận cụ thể đã xác thực của hồ sơ liên quan; không thay bằng kết luận chưa xác định."});
            await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);return;
        }
        if(peerCauses.Length>1)cause="UNDETERMINED";
        if(cause=="CUSTOMER_CHANGE_AFTER_DELIVERY")
        {
            var refund=await store.Set<Refund>().AsNoTracking().SingleAsync(r=>r.Id==source.RefundId,ct);
            if(refund.ReturnReceivedAt==null||refund.Status is not("APPROVED" or "COMPLETED"))throw new BusinessException("Chờ nhận lại hàng và chấp nhận hồ sơ hoàn trước khi khách chịu phí hoàn.",409);
        }
        if(cause=="SUCCESS"&&(order.DeliveredAt==null||!await CarrierCollectionRules.EarnedPayments(store).AnyAsync(e=>e.Payment.OrderId==order.Id,ct)
            ||await MarketplaceLedger.AfterSalesDisputedOrderIds(store).ContainsAsync(order.Id,ct)))
            throw new BusinessException("Chờ bằng chứng giao thành công và khách thanh toán.",409);
        if(cause is "CUSTOMER_REFUSAL" or "CUSTOMER_UNREACHABLE" or "CUSTOMER_CHANGE_IN_TRANSIT")
        {
            if(order.DeliveredAt!=null||state.Shipment.Status is not("returned" or "return" or "returning" or "delivery_fail" or "cancel" or "CANCELLED"))
                throw new BusinessException("Chờ xác thực kết quả giao thất bại trước khi nhận hàng.",409);
        }
        var total=state.Fee.Amount;
        var target=cause switch{
            "SUCCESS"=>SuccessfulShippingAllocation(order,total),
            "SHOP_FAULT"=>new ShippingAllocation(0,total,0,0,0),
            "PLATFORM_FAULT" or "CUSTOMER_REFUSAL" or "CUSTOMER_UNREACHABLE" or "CUSTOMER_CHANGE_IN_TRANSIT"=>new ShippingAllocation(total,0,0,0,0),
            "CUSTOMER_CHANGE_AFTER_DELIVERY"=>new ShippingAllocation(0,0,total,0,0),
            _=>new ShippingAllocation(0,0,0,total,0)};
        await ShippingMovementAsync(null,state.Charge,order,state.Last,"LIABILITY",reference,0,Allocation(state.Fee),target,now,cause,
            source.Conclusion.EvidenceReference,JsonSerializer.Serialize(new{SourceId=row.Id,Case=source,ConflictingSources=peerCauses.Length>1}),
            "Tự động phân bổ phí theo kết luận hồ sơ đã xác thực.",ct,source.CaseId,source.CaseType);
        await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);
    }
}
