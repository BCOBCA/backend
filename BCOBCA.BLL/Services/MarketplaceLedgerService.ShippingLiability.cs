using System.Text.Json;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class MarketplaceLedgerService
{
    private sealed record ShippingAllocation(decimal Platform,decimal Shop,decimal Customer,decimal Unassigned,decimal Carrier);

    private static ShippingAllocation Allocation(ShippingChargeRules.RecordedFee fee)=>new(fee.PlatformCost,fee.ShopCost,fee.CustomerCost,fee.UnassignedCost,fee.CarrierCost);

    private static ShippingAllocation ScaleAllocation(ShippingAllocation before,decimal total,decimal newTotal)
    {
        if(total==0)return new(0,0,0,newTotal,0);
        decimal[] parts=[before.Platform,before.Shop,before.Customer,before.Unassigned,before.Carrier];
        var scaled=parts.Select(p=>decimal.Round(p*newTotal/total,2,MidpointRounding.AwayFromZero)).ToArray();
        var largest=Array.IndexOf(parts,parts.Max());scaled[largest]+=newTotal-scaled.Sum();
        if(scaled.Any(p=>p<0))throw new BusinessException("Phân bổ phí theo tỷ lệ không hợp lệ; cần đối chiếu chứng từ.",409);
        return new(scaled[0],scaled[1],scaled[2],scaled[3],scaled[4]);
    }

    private async Task<ShippingChargeEvent> EnsureShippingBaselineAsync(Guid? actor,ShippingCharge charge,CancellationToken ct)
    {
        var baseline=await store.Set<ShippingChargeEvent>().SingleOrDefaultAsync(e=>e.ShippingChargeId==charge.Id&&e.Kind=="BASELINE",ct);
        if(baseline!=null)return baseline;
        var fee=await ShippingChargeRules.LegacyFees(store).AsNoTracking().SingleAsync(f=>f.Charge.Id==charge.Id,ct);
        var allocation=fee.At==null?new ShippingAllocation(0,0,0,0,0):Allocation(fee);
        baseline=new ShippingChargeEvent{ShippingChargeId=charge.Id,Kind="BASELINE",Reference="shipping-baseline:"+charge.Id,
            Amount=fee.At==null?0:fee.Amount,PlatformCost=allocation.Platform,ShopLiability=allocation.Shop,CustomerLiability=allocation.Customer,
            UnassignedLiability=allocation.Unassigned,CarrierLiability=allocation.Carrier,OccurredAt=fee.At??DateTimeOffset.UtcNow,
            ActorAccountId=actor,EvidenceReference=charge.Reference,Cause="HISTORICAL_BASELINE",
            DetailsJson=JsonSerializer.Serialize(new{Source=charge.ActualAmount==null?"LEGACY_ESTIMATE":"LEGACY_RECORDED_FEE",PreservesExistingProjection=true,charge.Reference,OriginalAt=fee.At})};
        store.Set<ShippingChargeEvent>().Add(baseline);await store.SaveChangesAsync(ct);return baseline;
    }

    private async Task<(ShippingCharge Charge,Shipment Shipment,Order Order,ShippingChargeRules.RecordedFee Fee,ShippingChargeEvent Last)> ShippingStateAsync(Guid? actor,Guid id,Guid? expected,CancellationToken ct)
    {
        var shop=await store.Set<ShippingCharge>().AsNoTracking().Where(c=>c.Id==id).Select(c=>c.StoreId).SingleOrDefaultAsync(ct);
        if(shop==null)throw new BusinessException("Cần xác minh cửa hàng của khoản phí.",409);
        // All fee writers coordinate the shop before locking individual charges.
        await MarketplaceLedger.CoordinateAsync(store,shop.Value,ct);
        _=await store.Set<ShippingCharge>().FromSqlInterpolated($"SELECT *, xmin FROM \"ShippingCharges\" WHERE \"Id\" = {id} FOR UPDATE").AsNoTracking().SingleOrDefaultAsync(ct);
        var charge=await store.Set<ShippingCharge>().SingleOrDefaultAsync(c=>c.Id==id,ct)??throw new BusinessException("Không tìm thấy khoản phí.",404);
        var shipment=await store.Set<Shipment>().SingleAsync(s=>s.Id==charge.ShipmentId,ct);
        if(shipment.Carrier!="GHN"||charge.StoreId==null)throw new BusinessException("Cần xác minh vận đơn GHN và cửa hàng.",409);
        var order=await store.Set<Order>().SingleAsync(o=>o.Id==shipment.OrderId,ct);
        await EnsureShippingBaselineAsync(actor,charge,ct);
        // The chain has one leaf; rows are never rewritten and same-charge writers
        // serialize before reading the leaf and calculating any monetary delta.
        var last=await store.Set<ShippingChargeEvent>().SingleAsync(e=>e.ShippingChargeId==id&&!store.Set<ShippingChargeEvent>().Any(next=>next.PreviousEventId==e.Id),ct);
        if(expected!=null&&expected!=last.Id)throw new BusinessException("Phân bổ phí vừa thay đổi; cần tải lại trước khi xác nhận.",409);
        var fee=await ShippingChargeRules.Fees(store).AsNoTracking().SingleAsync(f=>f.Charge.Id==id,ct);
        return(charge,shipment,order,fee,last);
    }

    private async Task<bool> ShippingReplayAsync(string reference,Guid chargeId,string details,CancellationToken ct)
    {
        var old=await store.Set<ShippingChargeEvent>().AsNoTracking().SingleOrDefaultAsync(e=>e.Reference==reference,ct);
        if(old==null)return false;
        if(old.ShippingChargeId!=chargeId||old.DetailsJson!=details)throw new BusinessException("Mã giao dịch đã dùng cho nội dung khác.",409);
        return true;
    }

    private async Task ShippingMovementAsync(Guid? actor,ShippingCharge charge,Order order,ShippingChargeEvent previous,string kind,string reference,decimal amount,
        ShippingAllocation before,ShippingAllocation after,DateTimeOffset at,string cause,string evidence,string details,string reason,CancellationToken ct,Guid? caseId=null,string caseType="")
    {
        if(await CarrierMonthlyRules.IsClosedAsync(store,at,ct)&&await store.Set<Shipment>().AnyAsync(s=>s.Id==charge.ShipmentId&&s.Carrier=="GHN",ct))
            throw new BusinessException("Kỳ GHN đã chốt. Ghi điều chỉnh phí vào kỳ đang mở và giữ chứng từ gốc để đối chiếu.",409);
        var entry=new ShippingChargeEvent{ShippingChargeId=charge.Id,PreviousEventId=previous.Id,Kind=kind,Reference=reference,Amount=amount,
            PlatformCost=after.Platform-before.Platform,ShopLiability=after.Shop-before.Shop,CustomerLiability=after.Customer-before.Customer,
            UnassignedLiability=after.Unassigned-before.Unassigned,CarrierLiability=after.Carrier-before.Carrier,OccurredAt=at,ActorAccountId=actor,
            Cause=cause,EvidenceReference=evidence,DetailsJson=details,CaseId=caseId,CaseType=caseType};
        store.Set<ShippingChargeEvent>().Add(entry);
        if(entry.ShopLiability!=0)
        {
            var available=Math.Max(0,await MarketplaceLedger.NetAsync(store,charge.StoreId!.Value,ct));
            var recovered=await store.Set<ShopLedgerEntry>().Where(e=>e.Type=="SHIPPING_RECOVERY"&&e.SourceId==charge.Id).SumAsync(e=>e.OffsetAmount,ct);
            var legacyReference="charge:"+charge.Id;
            var debited=Math.Max(0,-await store.Set<ShopLedgerEntry>().Where(e=>e.Type=="SHIPPING_DEBIT"&&(e.SourceId==charge.Id||e.Reference==legacyReference)).SumAsync(e=>e.Amount,ct));
            var walletChange=entry.ShopLiability>0?-entry.ShopLiability:Math.Min(-entry.ShopLiability,debited);
            var applied=entry.ShopLiability>0?Math.Min(entry.ShopLiability,available)
                :-Math.Max(0,walletChange-Math.Max(0,debited-recovered));
            MarketplaceLedger.Post(store,charge.StoreId.Value,"SHIPPING_DEBIT",walletChange,"shipping-recovery:"+entry.Id,reason,order.Id,actor:actor,sourceId:charge.Id);
            if(entry.ShopLiability<0&&walletChange < -entry.ShopLiability)
                Audit(actor,"LEGACY_SHIPPING_DEBIT_EVIDENCE_REVIEW",charge.Id,"ShippingCharge",new{UnverifiedOriginalDebit=-entry.ShopLiability-walletChange});
            if(applied!=0)MarketplaceLedger.Post(store,charge.StoreId.Value,"SHIPPING_RECOVERY",0,"shipping-available-recovery:"+entry.Id,
                "Shipping fee recovered from unreserved balance, or returned after a linked fee correction.",order.Id,actor:actor,sourceId:charge.Id,offset:applied);
        }
    }

    public async Task AdjustShippingInvoiceAsync(Guid actor,Guid id,ShippingInvoiceAdjustmentInput input,CancellationToken ct)
    {
        if(input.CommandId==Guid.Empty)throw new BusinessException("Cần mã giao dịch điều chỉnh phí.");
        MarketplaceMoneyRules.Money(input.ActualTotal);Reference(input.InvoiceReference);Reference(input.EvidenceReference);Reason(input.Reason);Occurred(input.OccurredAt);
        await using var tx=await store.BeginTransactionAsync(ct);await RequireAdminAsync(actor,ct);
        var reference="shipping-invoice:"+input.CommandId;var details=JsonSerializer.Serialize(input);
        if(await ShippingReplayAsync(reference,id,details,ct))return;
        var state=await ShippingStateAsync(actor,id,input.PreviousEventId,ct);
        await EnsureShippingRefundNotExecutingAsync(id,ct);
        await MarketplaceLedger.CoordinateAsync(store,state.Charge.StoreId!.Value,ct);
        await FinancialPeriodRules.RequireOpenAsync(store,input.OccurredAt,ct);
        var before=Allocation(state.Fee);var total=state.Fee.Amount;
        var after=ScaleAllocation(before,total,input.ActualTotal);
        var responsibility=await store.Set<ShippingChargeEvent>().Where(e=>e.ShippingChargeId==id&&e.Kind=="LIABILITY").OrderByDescending(e=>e.CreatedAt).ThenByDescending(e=>e.Id).FirstOrDefaultAsync(ct);
        var cause=responsibility?.Cause;
        if(cause==null&&state.Charge.Reference.StartsWith("estimate:")&&state.Order.DeliveredAt!=null&&(state.Order.Status is "DELIVERED" or "COMPLETED")
            &&await CarrierCollectionRules.EarnedPayments(store).AnyAsync(e=>e.Payment.OrderId==state.Order.Id,ct)
            &&!await MarketplaceLedger.DisputedOrderIds(store).ContainsAsync(state.Order.Id,ct))cause="SUCCESS";
        after=cause switch{
            "SHOP_FAULT"=>new(0,input.ActualTotal,0,0,0),
            "PLATFORM_FAULT" or "CUSTOMER_REFUSAL" or "CUSTOMER_UNREACHABLE" or "CUSTOMER_CHANGE_IN_TRANSIT"=>new(input.ActualTotal,0,0,0,0),
            "SUCCESS"=>SuccessfulShippingAllocation(state.Order,input.ActualTotal),
            "UNDETERMINED" or "CARRIER_INCIDENT"=>new(0,0,0,input.ActualTotal,0),
            _=>after};
        await ShippingMovementAsync(actor,state.Charge,state.Order,state.Last,"INVOICE",reference,input.ActualTotal-total,before,after,input.OccurredAt.ToUniversalTime(),
            "INVOICE_CORRECTION",input.EvidenceReference,details,input.Reason,ct);
        state.Charge.ActualAmount=input.ActualTotal;state.Charge.ActualConfirmedAt=input.OccurredAt.ToUniversalTime();
        Audit(actor,"ADJUST_SHIPPING_INVOICE",id,details:input);await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);
    }

    public async Task DecideShippingLiabilityAsync(Guid actor,Guid id,ShippingLiabilityInput input,CancellationToken ct)
    {
        if(input.CommandId==Guid.Empty)throw new BusinessException("Cần mã quyết định trách nhiệm.");
        Reference(input.EvidenceReference);Reason(input.Reason);
        await using var tx=await store.BeginTransactionAsync(ct);await RequireAdminAsync(actor,ct);
        var reference="shipping-liability:"+input.CommandId;var details=JsonSerializer.Serialize(input);
        if(await ShippingReplayAsync(reference,id,details,ct))return;
        var state=await ShippingStateAsync(actor,id,input.PreviousEventId,ct);
        await EnsureShippingRefundNotExecutingAsync(id,ct);
        var pendingInvoice=!state.Fee.ActualInvoice;
        await MarketplaceLedger.CoordinateAsync(store,state.Charge.StoreId!.Value,ct);
        var now=DateTimeOffset.UtcNow;await FinancialPeriodRules.RequireOpenAsync(store,now,ct);
        var total=state.Fee.Amount;var before=Allocation(state.Fee);ShippingAllocation after;
        var caseCreatedAt=await VerifyShippingCaseAsync(state.Order.Id,input.CaseType,input.CaseId,ct);
        switch(input.Cause)
        {
            case "SUCCESS":
                if(state.Charge.Kind!="OUTBOUND"||state.Order.DeliveredAt==null||state.Order.Status is not("DELIVERED" or "COMPLETED"))throw new BusinessException("Chỉ áp dụng phân bổ giao thành công cho phí giao của đơn đã giao.",409);
                if(!await CarrierCollectionRules.EarnedPayments(store).AnyAsync(e=>e.Payment.OrderId==state.Order.Id,ct))throw new BusinessException("Cần bằng chứng khách đã thanh toán trước khi phân bổ phần phí khách trả.",409);
                after=SuccessfulShippingAllocation(state.Order,total);break;
            case "CUSTOMER_REFUSAL":case "CUSTOMER_UNREACHABLE":case "CUSTOMER_CHANGE_IN_TRANSIT":
                if(state.Order.DeliveredAt!=null||state.Shipment.Status is not("returned" or "return" or "returning" or "delivery_fail" or "cancel" or "CANCELLED"))throw new BusinessException("Cần kết quả giao thất bại/hoàn trước khi nhận hàng.",409);
                after=new(total,0,0,0,0);break;
            case "SHOP_FAULT":
                if(caseCreatedAt==null)throw new BusinessException("Cần kết luận hồ sơ xác định lỗi shop trước khi thu hồi phí.",409);
                after=new(0,total,0,0,0);break;
            case "PLATFORM_FAULT":
                if(caseCreatedAt==null)throw new BusinessException("Cần kết luận hồ sơ xác định lỗi sàn.",409);
                after=new(total,0,0,0,0);break;
            case "CUSTOMER_CHANGE_AFTER_DELIVERY":
                if(pendingInvoice||state.Order.DeliveredAt==null||state.Charge.Kind!="CUSTOMER_RETURN"||input.CaseType!="REFUND"||caseCreatedAt==null||input.CustomerPolicy==null)
                    throw new BusinessException("Cần phí hoàn thực tế, hồ sơ trả hàng hợp lệ và bằng chứng chính sách/đã thông báo.",409);
                var policy=input.CustomerPolicy;Reference(policy.Version);Reference(policy.PublicationReference);Reference(policy.DisclosureReference);
                if(policy.PublishedAt==default||policy.DisclosedAt==default||policy.PublishedAt>state.Order.CreatedAt||policy.DisclosedAt>caseCreatedAt||policy.DisclosedAt<policy.PublishedAt)
                    throw new BusinessException("Chính sách phải được công bố áp dụng và thông báo trước yêu cầu trả hàng.",409);
                after=new(0,0,total,0,0);break;
            case "UNDETERMINED":case "CARRIER_INCIDENT":after=new(0,0,0,total,0);break;
            default:throw new BusinessException("Nguyên nhân phân bổ phí không hợp lệ.");
        }
        if(pendingInvoice)after=new(0,0,0,total,0);
        await ShippingMovementAsync(actor,state.Charge,state.Order,state.Last,"LIABILITY",reference,0,before,after,now,input.Cause,input.EvidenceReference,details,input.Reason,ct,input.CaseId,input.CaseType);
        if(input.Cause is "SHOP_FAULT" or "PLATFORM_FAULT")
        {
            await ApproveOriginalShippingRefundAsync(actor,state.Order,input,ct);
            await store.SaveChangesAsync(ct);
            await ApplyRelatedFaultChargesAsync(actor,id,state.Order,input,now,ct);
        }
        Audit(actor,"DECIDE_SHIPPING_LIABILITY",id,details:input);await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);
    }

    private static ShippingAllocation SuccessfulShippingAllocation(Order order,decimal total)
    {
        var customer=Math.Min(total,Math.Max(0,order.ShippingFee-order.ShippingDiscountAmount));
        var sponsored=Math.Min(total-customer,order.ShippingDiscountAmount);
        return new(sponsored,0,customer,total-customer-sponsored,0);
    }

    private async Task ApplyRelatedFaultChargesAsync(Guid actor,Guid primary,Order order,ShippingLiabilityInput decision,DateTimeOffset at,CancellationToken ct)
    {
        var ids=await (from charge in store.Set<ShippingCharge>() join shipment in store.Set<Shipment>() on charge.ShipmentId equals shipment.Id
            where shipment.OrderId==order.Id&&charge.Id!=primary&&(charge.Kind=="OUTBOUND"
                ||store.Set<ShippingChargeEvent>().Any(e=>e.ShippingChargeId==charge.Id&&e.CaseId==decision.CaseId&&e.CaseType==decision.CaseType))
            orderby charge.Id select charge.Id).ToArrayAsync(ct);
        foreach(var id in ids)
        {
            var state=await ShippingStateAsync(actor,id,null,ct);await EnsureShippingRefundNotExecutingAsync(id,ct);
            var total=state.Fee.Amount;
            var target=!state.Fee.ActualInvoice?new ShippingAllocation(0,0,0,total,0)
                :decision.Cause=="SHOP_FAULT"?new ShippingAllocation(0,total,0,0,0):new ShippingAllocation(total,0,0,0,0);
            await ShippingMovementAsync(actor,state.Charge,order,state.Last,"LIABILITY",$"shipping-related:{decision.CommandId}:{id}",0,Allocation(state.Fee),target,at,
                decision.Cause,decision.EvidenceReference,JsonSerializer.Serialize(new{PrimaryChargeId=primary,Decision=decision}),decision.Reason,ct,decision.CaseId,decision.CaseType);
            await store.SaveChangesAsync(ct);
        }
    }

    private async Task<DateTimeOffset?> VerifyShippingCaseAsync(Guid orderId,string type,Guid? id,CancellationToken ct)
    {
        if(id==null){if(type!="")throw new BusinessException("Cần mã hồ sơ trách nhiệm.");return null;}
        if(type=="COMPLAINT")return await store.Set<OrderComplaint>().Where(c=>c.Id==id&&c.OrderId==orderId&&c.Status=="RESOLVED").Select(c=>(DateTimeOffset?)c.CreatedAt).SingleOrDefaultAsync(ct)
            ??throw new BusinessException("Cần khiếu nại của đúng đơn đã được kết luận.",409);
        if(type=="REFUND")return await store.Set<Refund>().Where(r=>r.Id==id&&(r.Status=="APPROVED"||r.Status=="COMPLETED")&&store.Set<Payment>().Any(p=>p.Id==r.PaymentId&&p.OrderId==orderId)).Select(r=>(DateTimeOffset?)r.CreatedAt).SingleOrDefaultAsync(ct)
            ??throw new BusinessException("Cần yêu cầu trả hàng của đúng đơn đã được chấp nhận.",409);
        throw new BusinessException("Loại hồ sơ trách nhiệm không hợp lệ.");
    }

    private async Task EnsureShippingRefundNotExecutingAsync(Guid id,CancellationToken ct)
    {
        var refunds=await store.Set<Refund>().Where(r=>r.Status=="APPROVED"&&r.ShippingDeductionAmount>0
            &&store.Set<ShippingChargeEvent>().Where(e=>e.ShippingChargeId==id&&e.Kind=="CUSTOMER_DEDUCTION"&&e.CaseId==r.Id).Sum(e=>(decimal?)e.CustomerRecoveryAmount)>0)
            .Select(r=>r.Id).ToArrayAsync(ct);
        foreach(var refund in refunds)
        {
            var online=await store.Set<AuditLog>().Where(a=>a.EntityType=="Refund"&&a.EntityId==refund&&a.Action.StartsWith("ONLINE_REFUND_"))
                .OrderByDescending(a=>a.CreatedAt).Select(a=>a.Action).FirstOrDefaultAsync(ct);
            if(online is "ONLINE_REFUND_PROCESSING" or "ONLINE_REFUND_UNKNOWN" or "ONLINE_REFUND_SUCCEEDED"
                ||await store.Set<MarketplaceTransfer>().AnyAsync(t=>t.SubjectType=="REFUND"&&t.SubjectId==refund&&t.Status!="VERIFIED_FAILED",ct))
                throw new BusinessException("Khoản hoàn có phí khấu trừ đang được thực hiện. Cần đối soát kết quả trước khi điều chỉnh phí hoặc trách nhiệm.",409);
        }
    }

    private async Task AllocateShippingDebtRecoveryAsync(Guid shop,Guid settlement,decimal recovered,Guid orderId,CancellationToken ct)
    {
        if(recovered<=0)return;
        // Existing legacy shop-funded baselines have no verified per-fee recovery
        // history. Do not invent one during migration or a later settlement.
        var debts=await (from fee in ShippingChargeRules.Fees(store)
            where fee.Charge.StoreId==shop&&fee.ShopCost>0
                &&store.Set<ShippingChargeEvent>().Any(e=>e.ShippingChargeId==fee.Charge.Id&&e.Kind=="BASELINE"&&e.ShopLiability==0)
            let already=store.Set<ShopLedgerEntry>().Where(e=>e.Type=="SHIPPING_RECOVERY"&&e.SourceId==fee.Charge.Id).Sum(e=>(decimal?)e.OffsetAmount)??0
            where fee.ShopCost>already orderby fee.At,fee.Charge.Id
            select new{fee.Charge.Id,Remaining=fee.ShopCost-already}).ToArrayAsync(ct);
        foreach(var debt in debts)
        {
            var amount=Math.Min(recovered,debt.Remaining);if(amount<=0)break;
            MarketplaceLedger.Post(store,shop,"SHIPPING_RECOVERY",0,$"shipping-settlement-recovery:{settlement}:{debt.Id}",
                "Thu hồi công nợ phí từ khoản quyết toán mới; không tạo thêm doanh thu hoặc tiền ngân hàng.",orderId,sourceId:debt.Id,offset:amount);
            recovered-=amount;
        }
    }

    public Task DeductCustomerReturnFeeAsync(Guid actor,Guid id,ShippingDeductionInput input,CancellationToken ct)=>CustomerReturnDeductionAsync(actor,id,input,false,ct);
    public Task ReleaseCustomerReturnDeductionAsync(Guid actor,Guid id,ShippingDeductionInput input,CancellationToken ct)=>CustomerReturnDeductionAsync(actor,id,input,true,ct);

    private async Task CustomerReturnDeductionAsync(Guid actor,Guid id,ShippingDeductionInput input,bool release,CancellationToken ct)
    {
        if(input.CommandId==Guid.Empty||input.RefundId==Guid.Empty||input.Amount<=0)throw new BusinessException("Cần khoản khấu trừ và hồ sơ hoàn tiền hợp lệ.");
        MarketplaceMoneyRules.Money(input.Amount);Reference(input.EvidenceReference);Reason(input.Reason);
        await using var tx=await store.BeginTransactionAsync(ct);await RequireAdminAsync(actor,ct);
        var reference=(release?"shipping-deduction-release:":"shipping-deduction:")+input.CommandId;var details=JsonSerializer.Serialize(input);
        if(await ShippingReplayAsync(reference,id,details,ct))return;
        var state=await ShippingStateAsync(actor,id,input.PreviousEventId,ct);
        await store.Set<Refund>().Where(r=>r.Id==input.RefundId).ExecuteUpdateAsync(s=>s.SetProperty(r=>r.Amount,r=>r.Amount),ct);
        var refund=await store.Set<Refund>().SingleOrDefaultAsync(r=>r.Id==input.RefundId&&r.Status=="APPROVED"&&r.Mode=="RETURN_REFUND"
            &&store.Set<Payment>().Any(p=>p.Id==r.PaymentId&&p.OrderId==state.Order.Id),ct)
            ??throw new BusinessException("Cần yêu cầu trả hàng đã nhận hàng hoàn và đã được duyệt của đúng đơn.",409);
        if(refund.ReturnReceivedAt==null||state.Charge.Kind!="CUSTOMER_RETURN"||!state.Fee.ActualInvoice)
            throw new BusinessException("Chưa đủ bằng chứng hoàn hàng và phí hoàn thực tế.",409);
        var decision=await store.Set<ShippingChargeEvent>().Where(e=>e.ShippingChargeId==id&&e.Kind=="LIABILITY").OrderByDescending(e=>e.CreatedAt).ThenByDescending(e=>e.Id).FirstOrDefaultAsync(ct);
        if(!release&&(decision?.Cause!="CUSTOMER_CHANGE_AFTER_DELIVERY"||decision.CaseType!="REFUND"||decision.CaseId!=refund.Id||state.Fee.CustomerCost<=0))
            throw new BusinessException("Cần quyết định khách chịu phí hoàn có chính sách công bố và thông báo trước.",409);
        var onlineState=await store.Set<AuditLog>().Where(a=>a.EntityType=="Refund"&&a.EntityId==refund.Id&&a.Action.StartsWith("ONLINE_REFUND_"))
            .OrderByDescending(a=>a.CreatedAt).Select(a=>a.Action).FirstOrDefaultAsync(ct);
        if(await store.Set<MarketplaceTransfer>().AnyAsync(t=>t.SubjectType=="REFUND"&&t.SubjectId==refund.Id&&t.Status!="VERIFIED_FAILED",ct)
            ||onlineState is "ONLINE_REFUND_PROCESSING" or "ONLINE_REFUND_UNKNOWN" or "ONLINE_REFUND_SUCCEEDED")
            throw new BusinessException("Khoản hoàn đã hoặc đang thực hiện; không thay đổi số tiền khi kết quả chưa được đối soát.",409);
        var reserved=await store.Set<ShippingChargeEvent>().Where(e=>e.ShippingChargeId==id&&e.Kind=="CUSTOMER_DEDUCTION"&&e.CaseType=="REFUND"
            &&store.Set<Refund>().Any(r=>r.Id==e.CaseId&&(r.Status=="PENDING"||r.Status=="APPROVED"||r.Status=="COMPLETED"))).SumAsync(e=>e.CustomerRecoveryAmount,ct);
        var caseReserved=await store.Set<ShippingChargeEvent>().Where(e=>e.ShippingChargeId==id&&e.Kind=="CUSTOMER_DEDUCTION"&&e.CaseType=="REFUND"&&e.CaseId==refund.Id).SumAsync(e=>e.CustomerRecoveryAmount,ct);
        if(release?(input.Amount>caseReserved||input.Amount>refund.ShippingDeductionAmount)
            :(input.Amount>state.Fee.CustomerCost-reserved||input.Amount>refund.Amount-refund.ShippingDeductionAmount))
            throw new BusinessException("Tổng khấu trừ vượt phí khách chịu còn lại hoặc quyền lợi hoàn tiền đã duyệt.",409);
        var now=DateTimeOffset.UtcNow;await FinancialPeriodRules.RequireOpenAsync(store,now,ct);
        var signed=release?-input.Amount:input.Amount;refund.ShippingDeductionAmount+=signed;
        store.Set<ShippingChargeEvent>().Add(new(){ShippingChargeId=id,PreviousEventId=state.Last.Id,Kind="CUSTOMER_DEDUCTION",Reference=reference,
            CustomerRecoveryAmount=signed,OccurredAt=now,ActorAccountId=actor,Cause="CUSTOMER_CHANGE_AFTER_DELIVERY",CaseType="REFUND",CaseId=refund.Id,
            EvidenceReference=input.EvidenceReference,DetailsJson=details});
        Audit(actor,release?"RELEASE_CUSTOMER_RETURN_DEDUCTION":"PREPARE_CUSTOMER_RETURN_DEDUCTION",refund.Id,"Refund",input);await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);
    }
}
