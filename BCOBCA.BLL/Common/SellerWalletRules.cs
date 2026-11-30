using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Common;

public static class SellerWalletRules
{
    public const int HoldDays = 7;
    public static DateTimeOffset? Deadline(DateTimeOffset? deliveredAt) => deliveredAt?.AddDays(HoldDays);
    public static bool InReturnWindow(DateTimeOffset? deliveredAt, DateTimeOffset now)
        => deliveredAt.HasValue && deliveredAt <= now && now < Deadline(deliveredAt);
    public static bool IsAvailable(DateTimeOffset? deliveredAt, DateTimeOffset now, bool activeReturn)
        => deliveredAt.HasValue && now >= Deadline(deliveredAt) && !activeReturn;

    // Use the first successful delivery event per shipment: repeated callbacks cannot restart the window.
    public sealed class DeliveryRecord
    {
        public Guid OrderId { get; init; }
        public DateTimeOffset? DeliveredAt { get; init; }
    }
    public static IQueryable<DeliveryRecord> DeliveryRecords(ICommerceStore store) =>
        from shipment in store.Set<Shipment>().AsNoTracking()
        where shipment.Status == "DELIVERED" || shipment.Status == "delivered"
        let firstEvent = store.Set<ShipmentEvent>().Where(e => e.ShipmentId == shipment.Id && (e.Status == "DELIVERED" || e.Status == "delivered"))
            .Min(e => (DateTimeOffset?)e.OccurredAt)
        select new DeliveryRecord { OrderId = shipment.OrderId,
            DeliveredAt = firstEvent != null && (shipment.DeliveredAt == null || firstEvent < shipment.DeliveredAt) ? firstEvent : shipment.DeliveredAt };

    public static async Task<DateTimeOffset?> DeliveredAtAsync(ICommerceStore store, Guid orderId, DateTimeOffset? completedAt, CancellationToken ct)
        => await DeliveryRecords(store).Where(s => s.OrderId == orderId).MaxAsync(s => s.DeliveredAt, ct) ?? completedAt;
}
