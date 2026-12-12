using System.Text.Json.Nodes;
using BCOBCA.BLL.Common;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class AfterSalesService
{
    public async Task<Guid> CreateReturnShipmentAsync(Guid actor,Guid shop,Guid id,CancellationToken ct)
    {
        await using var tx = await store.BeginTransactionAsync(ct);
        var (r,o) = await CaseAsync(id,ct); await ShopOrderAsync(actor,shop,o.Id,ct);
        var existing = await store.Set<ReturnShipment>().SingleOrDefaultAsync(s => s.RefundId == id,ct);
        if (existing != null) return existing.Id;
        if (r.Status != "PENDING" || r.ReturnStage != "WAITING_RETURN" || r.Mode != "RETURN_REFUND") throw new BusinessException("Shop phải xác nhận yêu cầu hoàn trước khi tạo vận đơn.",409);
        var outbound = await store.Set<Shipment>().Where(s => s.OrderId == o.Id && s.Carrier == "GHN" && s.GhnShopId > 0 && s.RequestJson != null).SingleOrDefaultAsync(ct)
            ?? throw new BusinessException("Đơn chưa có địa chỉ GHN gốc để tạo vận đơn hoàn. Cần admin xác minh địa chỉ.",409);
        JsonObject original;
        try { original = JsonNode.Parse(outbound.RequestJson!)!.AsObject(); }
        catch (System.Text.Json.JsonException) { throw new BusinessException("Địa chỉ vận chuyển gốc không hợp lệ.",409); }
        var body = new JsonObject();
        string Read(string key) => original[key] is JsonValue v && v.TryGetValue<string>(out var value) && !string.IsNullOrWhiteSpace(value) ? value : throw new BusinessException("Thiếu địa chỉ nhận/gửi hoàn trong đơn gốc. Cần admin xác minh.",409);
        var fields = new[] { "name","phone","address","province_name","ward_name" };
        var destinationPrefix = fields.All(f => original["return_"+f] is JsonValue v && v.TryGetValue<string>(out var value) && !string.IsNullOrWhiteSpace(value)) ? "return_"
            : fields.All(f => original["from_"+f] is JsonValue v && v.TryGetValue<string>(out var value) && !string.IsNullOrWhiteSpace(value)) ? "from_" : null;
        var branch = destinationPrefix != null ? null : await store.Set<StoreBranch>().Where(b => b.StoreId == shop && b.IsActive && (b.IsReturn || b.IsPickup)).OrderByDescending(b => b.IsReturn).ThenByDescending(b => b.IsMain).ThenBy(b => b.Id).FirstOrDefaultAsync(ct);
        string Destination(string field) => destinationPrefix != null ? Read(destinationPrefix+field) : field switch
        {
            "name" => branch?.Name ?? "", "phone" => branch?.Phone ?? "", "address" => branch?.Address ?? "", "province_name" => branch?.ProvinceName ?? "", "ward_name" => branch?.WardName ?? "", _ => ""
        };
        foreach (var field in new[] { "name","phone","address","province_name","ward_name" })
        {
            body["from_"+field] = Read("to_"+field);
            var destination = Destination(field);
            if (string.IsNullOrWhiteSpace(destination)) throw new BusinessException("Shop cần cập nhật kho nhận hàng hoàn đủ địa chỉ và số điện thoại.",409);
            body["to_"+field] = destination;
        }
        foreach (var field in new[] { "weight","length","width","height","service_type_id" })
            body[field] = original[field]?.DeepClone() ?? throw new BusinessException("Thiếu thông tin kiện hàng gốc.",409);
        var items = await (from line in store.Set<RefundLine>() join item in store.Set<OrderItem>() on line.OrderItemId equals item.Id where line.RefundId == id select new { name = item.ProductName,quantity = line.Quantity }).ToArrayAsync(ct);
        body["items"] = System.Text.Json.JsonSerializer.SerializeToNode(items);
        body["is_new_from_address"] = true; body["is_new_to_address"] = true;
        body["cod_amount"] = 0; body["payment_type_id"] = 1; body["required_note"] = "CHOXEMHANGKHONGTHU";
        var shipment = new ReturnShipment { RefundId = id,StoreId = shop,RequestedByAccountId = actor,GhnShopId = outbound.GhnShopId!.Value,ClientReference = "RF" + id.ToString("N") };
        body["client_order_code"] = shipment.ClientReference; shipment.RequestJson = body.ToJsonString();
        store.Set<ReturnShipment>().Add(shipment); r.ReturnStage = "RETURN_CREATING";
        Event(actor,o.Id,"RETURN_WAYBILL_REQUESTED","Shop đã yêu cầu tạo vận đơn hoàn hàng.",id);
        await NotifyCaseAsync(o,"Đang tạo vận đơn hoàn hàng","Vui lòng chờ mã vận đơn và hướng dẫn lấy hàng.",ct);
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct); return shipment.Id;
    }
}
