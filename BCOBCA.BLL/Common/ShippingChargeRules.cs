using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;

namespace BCOBCA.BLL.Common;

public static class ShippingChargeRules
{
    public sealed class RecordedFee
    {
        public ShippingCharge Charge { get; init; } = null!;
        public decimal Amount { get; init; }
        public decimal PlatformCost { get; init; }
        public decimal CustomerCost { get; init; }
        public DateTimeOffset? At { get; init; }
    }

    // A checkout quote becomes a fee on pickup/delivery, not merely on order creation.
    // Existing explicit amounts (including zero) and their effective dates take priority.
    public static IQueryable<RecordedFee> Fees(ICommerceStore store) =>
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
            At=charge.ActualAmount!=null ? charge.ActualConfirmedAt??charge.CreatedAt
                : charge.Reference.StartsWith("estimate:") ? shipment.ShippedAt??shipment.DeliveredAt : charge.CreatedAt
        };
}
