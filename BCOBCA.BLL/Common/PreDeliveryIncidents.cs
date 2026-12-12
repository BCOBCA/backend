using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Common;

public static class PreDeliveryIncidents
{
    public const string RefundMode = "PRE_DELIVERY_INCIDENT";
    public static Task<bool> VerifiedAsync(ICommerceStore store,Order order,CancellationToken ct)
        => store.Set<Shipment>().AnyAsync(s => s.OrderId == order.Id && order.DeliveredAt == null && order.CompletedAt == null
            && (s.Status == "lost" || s.Status == "damage" || s.Status == "scrap")
            && store.Set<ShipmentEvent>().Any(e => e.ShipmentId == s.Id && e.Status == s.Status && (e.Type == "switch_status" || e.Type == "create" || e.Type == "cod")),ct);

    public static async Task WriteOffAsync(ICommerceStore store,Order order,Guid actor,CancellationToken ct)
    {
        if (!store.HasTransaction || !await VerifiedAsync(store,order,ct)) throw new BusinessException("Cần xác minh sự cố trước giao trước khi xử lý hàng hóa.",409);
        if (await store.Set<InventoryReservation>().AnyAsync(r => r.OrderId == order.Id && r.Status == "CONSUMED",ct)) throw new BusinessException("Hàng đã ghi nhận bán; cần đối soát trước khi ghi hao hụt.",409);
        foreach (var held in await store.Set<InventoryReservation>().Where(r => r.OrderId == order.Id && r.Status == "HELD").OrderBy(r => r.VariantId).ToArrayAsync(ct))
        {
            var variant = await store.Set<ProductVariant>().SingleAsync(v => v.Id == held.VariantId,ct);
            if (variant.ReservedQuantity < held.Quantity || variant.StockQuantity < held.Quantity) throw new BusinessException("Tồn kho sự cố không khớp số lượng đã giữ.",409);
            variant.ReservedQuantity -= held.Quantity;variant.StockQuantity -= held.Quantity;held.Status = "WRITTEN_OFF";
            store.Set<InventoryMovement>().Add(new() { OrderId = order.Id,VariantId = held.VariantId,Quantity = -held.Quantity,Type = "CARRIER_INCIDENT",CreatedAt = DateTimeOffset.UtcNow });
        }
        if(order.Status!="DELIVERY_FAILED")
        {
            store.Set<OrderStatusHistory>().Add(new(){OrderId=order.Id,OldStatus=order.Status,NewStatus="DELIVERY_FAILED",ChangedByAccountId=actor,Note="Admin đã xác minh sự cố trước giao; hàng hóa và tiền hoàn được xử lý riêng.",CreatedAt=DateTimeOffset.UtcNow});
            order.Status="DELIVERY_FAILED";
            foreach(var seller in await store.Set<SellerOrder>().Where(s=>s.OrderId==order.Id).ToArrayAsync(ct))seller.Status="DELIVERY_FAILED";
        }
        store.Set<AuditLog>().Add(new() { AccountId = actor,Action = "PRE_DELIVERY_INCIDENT_RESOLVED",CreatedAt = DateTimeOffset.UtcNow,EntityType = "Order",EntityId = order.Id,Details = "Hàng mất/hỏng không được đưa lại thành hàng bán được; bồi thường carrier theo hồ sơ riêng." });
    }
}
