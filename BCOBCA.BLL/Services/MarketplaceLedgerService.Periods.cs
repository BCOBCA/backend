using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class MarketplaceLedgerService
{
    public async Task ClosePeriodAsync(Guid actor,CloseFinancePeriodInput input,CancellationToken ct)
    {
        Reference(input.Reference);Reason(input.Reason);
        var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var currentMonth=new DateOnly(today.Year,today.Month,1);
        if(input.Month.Day!=1||input.Month.Year<2000||input.Month>=currentMonth)throw new BusinessException("Chỉ khóa tháng đã kết thúc, theo ngày đầu tháng của giờ Việt Nam.",409);
        await using var tx=await store.BeginTransactionAsync(ct);await RequireAdminAsync(actor,ct);
        // Exclusive counterpart of the shared financial-save guard lock.
        await store.Set<MarketplaceFinanceConfiguration>().Where(c=>c.Id==MarketplaceFinanceConfiguration.SingletonId)
            .ExecuteUpdateAsync(s=>s.SetProperty(c=>c.Revision,Guid.NewGuid()),ct);
        var old=await store.Set<ClosedFinancePeriod>().AsNoTracking().SingleOrDefaultAsync(p=>p.Month==input.Month,ct);
        if(old!=null){if(old.Reference!=input.Reference||old.Reason!=input.Reason)throw new BusinessException("Tháng đã được khóa bằng chứng từ khác.",409);return;}
        store.Set<ClosedFinancePeriod>().Add(new(){Month=input.Month,ClosedByAccountId=actor,Reference=input.Reference,Reason=input.Reason});
        Audit(actor,"CLOSE_FINANCE_PERIOD",Guid.Empty,details:input);await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);
    }

    public async Task<ClosedFinancePeriodDto[]> ClosedPeriodsAsync(Guid actor,CancellationToken ct)
    {await RequireAdminAsync(actor,ct);return await store.Set<ClosedFinancePeriod>().AsNoTracking().OrderByDescending(p=>p.Month).Select(p=>new ClosedFinancePeriodDto(p.Month,p.ClosedAt,p.ClosedByAccountId,p.Reference,p.Reason)).ToArrayAsync(ct);}

    public async Task<ShippingChargeHistoryDto[]> ShippingHistoryAsync(Guid actor,Guid id,CancellationToken ct)
    {
        await RequireAdminAsync(actor,ct);
        if(!await store.Set<ShippingCharge>().AnyAsync(c=>c.Id==id,ct))throw new BusinessException("Không tìm thấy khoản phí.",404);
        return await store.Set<ShippingChargeEvent>().AsNoTracking().Where(e=>e.ShippingChargeId==id).OrderBy(e=>e.CreatedAt).ThenBy(e=>e.Id)
            .Select(e=>new ShippingChargeHistoryDto(e.Id,e.PreviousEventId,e.Kind,e.Reference,e.Amount,e.PlatformCost,e.ShopLiability,e.CustomerLiability,e.UnassignedLiability,
                e.CarrierLiability,e.OccurredAt,e.CreatedAt,e.ActorAccountId,e.Cause,e.CaseType,e.CaseId,e.EvidenceReference,e.DetailsJson,e.CustomerRecoveryAmount)).ToArrayAsync(ct);
    }

    public async Task<ShippingChargeDetailDto> ShippingDetailAsync(Guid actor,Guid id,CancellationToken ct)
    {
        await using var tx=await store.BeginTransactionAsync(ct);await RequireAdminAsync(actor,ct);var now=DateTimeOffset.UtcNow;
        var balance=await ShippingChargeRules.BalancesAt(store,now).AsNoTracking().SingleOrDefaultAsync(b=>b.Fee.Charge.Id==id,ct)
            ??throw new BusinessException("Không tìm thấy khoản phí.",404);
        var fee=balance.Fee;var charge=fee.Charge;
        var order=await store.Set<Shipment>().Where(s=>s.Id==charge.ShipmentId).Select(s=>s.OrderId).SingleAsync(ct);
        var recovered=await store.Set<ShopLedgerEntry>().Where(e=>e.Type=="SHIPPING_RECOVERY"&&e.SourceId==id).SumAsync(e=>e.OffsetAmount,ct);
        var historyVerified=fee.ShopCost==0||await store.Set<ShippingChargeEvent>().AnyAsync(e=>e.ShippingChargeId==id&&e.Kind=="BASELINE"&&e.ShopLiability==0,ct);
        var deductions=from e in store.Set<ShippingChargeEvent>() join refund in store.Set<Refund>() on e.CaseId equals refund.Id
            where e.ShippingChargeId==id&&e.Kind=="CUSTOMER_DEDUCTION"&&e.CaseType=="REFUND" select new{e.CustomerRecoveryAmount,refund.Status,refund.CompletedAt};
        var customerReserved=await deductions.Where(d=>d.Status=="PENDING"||d.Status=="APPROVED").SumAsync(d=>d.CustomerRecoveryAmount,ct);
        var customerRecovered=await deductions.Where(d=>d.Status=="COMPLETED"&&d.CompletedAt<=now).SumAsync(d=>d.CustomerRecoveryAmount,ct);
        var originalShipping=await store.Set<Order>().Where(o=>o.Id==order).Select(o=>Math.Max(0,o.ShippingFee-o.ShippingDiscountAmount)).SingleAsync(ct);
        if(!await CarrierCollectionRules.EarnedPayments(store).AnyAsync(e=>e.Payment.OrderId==order,ct))originalShipping=0;
        var shippingRefunds=await (from r in store.Set<Refund>() join p in store.Set<Payment>() on r.PaymentId equals p.Id
            where p.OrderId==order&&r.Mode!="RETURN_FEE_REFUND"&&(r.Status=="PENDING"||r.Status=="APPROVED"||r.Status=="COMPLETED")
            select new{r.Status,r.ShippingRefundAmount,IncludesLegacyShipping=r.ShippingRefundAmount==0&&r.Amount==p.Amount&&(r.Mode=="LEGACY_FULL"||r.Mode=="CANCELLATION"||r.Mode=="DELIVERY_FAILURE")}).ToArrayAsync(ct);
        var shippingReserved=shippingRefunds.Any(r=>r.IncludesLegacyShipping)?originalShipping:Math.Min(originalShipping,shippingRefunds.Sum(r=>r.ShippingRefundAmount));
        var shippingPaid=shippingRefunds.Any(r=>r.IncludesLegacyShipping&&r.Status=="COMPLETED")?originalShipping:Math.Min(originalShipping,shippingRefunds.Where(r=>r.Status=="COMPLETED").Sum(r=>r.ShippingRefundAmount));
        var cases=(await store.Set<OrderComplaint>().Where(c=>c.OrderId==order&&c.Status=="RESOLVED")
            .Select(c=>new ShippingCaseOptionDto(c.Id,"COMPLAINT",c.Subject,c.Status,"",c.CreatedAt,null,null)).ToArrayAsync(ct))
            .Concat(await store.Set<Refund>().Where(r=>(r.Status=="APPROVED"||r.Status=="COMPLETED")&&store.Set<Payment>().Any(p=>p.Id==r.PaymentId&&p.OrderId==order))
                .Select(r=>new ShippingCaseOptionDto(r.Id,"REFUND",r.Reason,r.Status,r.Mode,r.CreatedAt,r.Amount,r.Amount-r.ShippingDeductionAmount,r.ReturnReceivedAt!=null)).ToArrayAsync(ct)).ToArray();
        var shipment=await store.Set<Shipment>().AsNoTracking().SingleAsync(s=>s.Id==charge.ShipmentId,ct);
        var orderData=await store.Set<Order>().AsNoTracking().SingleAsync(o=>o.Id==order,ct);
        var workflow=new ShippingWorkflowDto(orderData.OrderCode,shipment.TrackingCode,shipment.Status,orderData.Status,orderData.DeliveredAt,
            await CarrierCollectionRules.EarnedPayments(store).AnyAsync(e=>e.Payment.OrderId==order,ct),
            await MarketplaceLedger.AfterSalesDisputedOrderIds(store).ContainsAsync(order,ct));
        var result=new ShippingChargeDetailDto(id,charge.ShipmentId,order,charge.Kind,charge.Reference,now,fee.ActualInvoice,fee.At==null?0:fee.Amount,charge.EstimatedAmount,
            fee.At==null?0:fee.PlatformCost,fee.At==null?0:fee.ShopCost,fee.At==null?0:fee.CustomerCost,fee.At==null?0:fee.UnassignedCost,fee.At==null?0:fee.CarrierCost,balance.Paid,balance.Offset,
            fee.At==null?0:Math.Max(0,balance.Outstanding),fee.At==null?0:Math.Max(0,-balance.Outstanding),recovered,historyVerified?Math.Max(0,fee.ShopCost-recovered):null,
            customerReserved,customerRecovered,Math.Max(0,fee.CustomerCost-customerRecovered),Math.Max(0,customerRecovered-fee.CustomerCost),await ShippingHistoryAsync(actor,id,ct),cases,
            originalShipping,shippingReserved,shippingPaid,workflow);
        await tx.CommitAsync(ct);return result;
    }
}
