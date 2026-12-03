using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Common;

public static class ShippingChargeRules
{
    public sealed class RecordedFee
    {
        public ShippingCharge Charge { get; init; } = null!;
        public decimal Amount { get; init; }
        public decimal PlatformCost { get; init; }
        public decimal CustomerCost { get; init; }
        public decimal ShopCost { get; init; }
        public decimal UnassignedCost { get; init; }
        public decimal CarrierCost { get; init; }
        public Guid EventId { get; init; }
        public bool ActualInvoice { get; init; }
        public DateTimeOffset? At { get; init; }
    }
    public sealed class FeeBalance
    {
        public RecordedFee Fee { get; init; }=null!;
        public decimal Paid { get; init; }
        public decimal Offset { get; init; }
        public decimal Outstanding { get; init; }
    }

    // A checkout quote remains an estimate even after pickup/delivery. Only a
    // confirmed invoice (including an explicit zero) establishes the actual fee.
    // Existing separately recorded legacy fees retain their original effective dates.
    public static IQueryable<RecordedFee> LegacyFees(ICommerceStore store) =>
        from charge in store.Set<ShippingCharge>()
        join shipment in store.Set<Shipment>() on charge.ShipmentId equals shipment.Id
        join order in store.Set<Order>() on shipment.OrderId equals order.Id
        let amount = charge.ActualAmount??charge.EstimatedAmount
        let customerContribution = Math.Max(0m, order.ShippingFee-order.ShippingDiscountAmount)
        let checkoutPassThrough = charge.Payer=="PLATFORM" && charge.Kind=="OUTBOUND" && charge.Reference.StartsWith("estimate:")
        select new RecordedFee {
            Charge=charge,
            Amount=amount,
            PlatformCost=charge.Payer=="PLATFORM" ? checkoutPassThrough ? Math.Max(0m,amount-customerContribution) : amount : 0m,
            CustomerCost=checkoutPassThrough ? Math.Min(amount,customerContribution) : charge.Payer=="CUSTOMER" ? amount : 0m,
            ShopCost=charge.Payer=="SHOP"?amount:0m,
            UnassignedCost=charge.Payer=="UNASSIGNED"?amount:0m,
            CarrierCost=charge.Payer=="CARRIER"?amount:0m,
            EventId=charge.Id,
            ActualInvoice=charge.ActualAmount!=null||!charge.Reference.StartsWith("estimate:"),
            At=charge.ActualAmount!=null ? charge.ActualConfirmedAt??charge.CreatedAt
                : charge.Reference.StartsWith("estimate:") ? null : charge.CreatedAt
        };

    // Period reports consume individual immutable movements, never the mutable
    // current invoice/payment cache. Legacy records keep their exact projection.
    public static IQueryable<RecordedFee> Movements(ICommerceStore store)
    {
        var events=store.Set<ShippingChargeEvent>();
        var legacy=LegacyFees(store).Where(f=>!events.Any(e=>e.ShippingChargeId==f.Charge.Id));
        var journal=from e in events join charge in store.Set<ShippingCharge>() on e.ShippingChargeId equals charge.Id
            select new RecordedFee{Charge=charge,EventId=e.Id,Amount=e.Amount,PlatformCost=e.PlatformCost,
                CustomerCost=e.CustomerLiability,ShopCost=e.ShopLiability,UnassignedCost=e.UnassignedLiability,CarrierCost=e.CarrierLiability,At=e.OccurredAt,
                ActualInvoice=e.Kind=="INVOICE"||e.Kind=="BASELINE"&&!e.DetailsJson.Contains("\"OriginalAt\":null")};
        return legacy.Concat(journal);
    }

    // Current outstanding invoice is used only for payment caps/current charge
    // details. Its first date is not a substitute for the movement's own period.
    public static IQueryable<RecordedFee> Fees(ICommerceStore store)=>FeesAt(store,DateTimeOffset.MaxValue);

    public static IQueryable<RecordedFee> FeesAt(ICommerceStore store,DateTimeOffset at)
    {
        var totals=Movements(store).Where(e=>e.At==null||e.At<at).GroupBy(e=>e.Charge.Id)
            .Select(g=>new{Id=g.Key,Amount=g.Sum(e=>e.Amount),Platform=g.Sum(e=>e.PlatformCost),
                Shop=g.Sum(e=>e.ShopCost),Customer=g.Sum(e=>e.CustomerCost),Unassigned=g.Sum(e=>e.UnassignedCost),
                Carrier=g.Sum(e=>e.CarrierCost),At=g.Where(e=>e.ActualInvoice).Min(e=>e.At),Actual=g.Any(e=>e.ActualInvoice)});
        return from total in totals join charge in store.Set<ShippingCharge>() on total.Id equals charge.Id
            select new RecordedFee{Charge=charge,EventId=charge.Id,Amount=total.Amount,PlatformCost=total.Platform,
                ShopCost=total.Shop,CustomerCost=total.Customer,UnassignedCost=total.Unassigned,CarrierCost=total.Carrier,
                ActualInvoice=total.Actual,At=total.Actual?total.At:null};
    }

    public static IQueryable<FeeBalance> BalancesAt(ICommerceStore store,DateTimeOffset at)=>
        from fee in FeesAt(store,at)
        let paid=-(store.Set<ShopLedgerEntry>().Where(e=>e.Type=="CARRIER_CASH"&&e.SourceId==fee.Charge.Id&&e.CreatedAt<at).Sum(e=>(decimal?)e.CashAmount)??0)
        let offset=store.Set<CarrierChargeAllocation>().Where(a=>a.ShippingChargeId==fee.Charge.Id&&a.OccurredAt<at).Sum(a=>(decimal?)a.Amount)??0
        select new FeeBalance{Fee=fee,Paid=paid,Offset=offset,Outstanding=fee.Amount-fee.CarrierCost-paid-offset};

    public static async Task ValidateRefundDeductionAsync(ICommerceStore store,Refund refund,CancellationToken ct)
    {
        var plans=await store.Set<ShippingChargeEvent>().Where(e=>e.Kind=="CUSTOMER_DEDUCTION"&&e.CaseType=="REFUND"&&e.CaseId==refund.Id)
            .GroupBy(e=>e.ShippingChargeId).Select(g=>new{Id=g.Key,Amount=g.Sum(e=>e.CustomerRecoveryAmount)}).ToArrayAsync(ct);
        if(plans.Sum(p=>p.Amount)!=refund.ShippingDeductionAmount||plans.Any(p=>p.Amount<0))
            throw new BusinessException("Khấu trừ phí hoàn không khớp các quyết định có chứng từ.",409);
        foreach(var plan in plans.Where(p=>p.Amount>0))
        {
            var fee=await Fees(store).SingleAsync(f=>f.Charge.Id==plan.Id,ct);
            var reserved=await store.Set<ShippingChargeEvent>().Where(e=>e.ShippingChargeId==plan.Id&&e.Kind=="CUSTOMER_DEDUCTION"&&e.CaseType=="REFUND"
                &&store.Set<Refund>().Any(r=>r.Id==e.CaseId&&(r.Status=="PENDING"||r.Status=="APPROVED"||r.Status=="COMPLETED"))).SumAsync(e=>e.CustomerRecoveryAmount,ct);
            if(fee.Charge.ActualAmount==null||reserved>fee.CustomerCost)
                throw new BusinessException("Phí hoặc trách nhiệm hoàn hàng đã thay đổi. Cần điều chỉnh khoản khấu trừ trước khi thực hiện hoàn tiền.",409);
        }
    }
}
