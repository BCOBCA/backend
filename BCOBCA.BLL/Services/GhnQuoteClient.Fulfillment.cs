using System.Net.Http.Json;
using System.Text.Json;
using BCOBCA.BLL.Common;
using Microsoft.Extensions.Configuration;

namespace BCOBCA.BLL.Services;

public sealed record GhnOrderState(string OrderCode, int ShopId, string Status, bool CodCollected, decimal CodAmount,DateTimeOffset? UpdatedAt = null);
public sealed partial class GhnQuoteClient
{
    private const string StagingOrders = "https://dev-online-gateway.ghn.vn/shiip/public-api/v2/shipping-order/";
    private async Task<JsonElement> SendOrderAsync(HttpMethod method, string operation, int shopId, string? payload, CancellationToken ct,bool allowMissing=false)
    {
        var token = config["Shipping:Ghn:TestToken"];
        if (string.IsNullOrWhiteSpace(token) || shopId <= 0) throw new BusinessException("Chưa cấu hình vận chuyển GHN test", 503);
        using var request = new HttpRequestMessage(method, StagingOrders + operation);
        request.Headers.Add("Token", token); request.Headers.Add("ShopId", shopId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (payload is not null) request.Content = new StringContent(payload, System.Text.Encoding.UTF8, "application/json");
        try
        {
            using var response = await client.SendAsync(request, ct);
            var envelope = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            if(allowMissing&&response.StatusCode==System.Net.HttpStatusCode.BadRequest&&envelope.TryGetProperty("code",out var missingCode)&&missingCode.TryGetInt32(out var missing)&&missing==400
                &&envelope.TryGetProperty("message",out var message)&&message.ValueKind==JsonValueKind.String&&message.GetString()!.Trim().TrimEnd('.')=="Đơn hàng không tồn tại")return default;
            if (!response.IsSuccessStatusCode||!envelope.TryGetProperty("code", out var code) || code.GetInt32() != 200 || !envelope.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
                throw new BusinessException("Phản hồi vận đơn GHN không hợp lệ", 503);
            return data;
        }
        catch (HttpRequestException) { throw new BusinessException("Không kết nối được GHN. Hệ thống sẽ thử lại.", 503); }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { throw new BusinessException("GHN phản hồi chậm. Hệ thống sẽ thử lại.", 503); }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        { throw new BusinessException("Phản hồi vận đơn GHN không hợp lệ", 503); }
    }

    public async Task<string> CreateShipmentAsync(int shopId, string payload, CancellationToken ct)
    {
        // Existing snapshots can contain decimal scale from PostgreSQL money columns.
        // GHN's create endpoint decodes COD into an integer and rejects 61900.00.
        try
        {
            var body = System.Text.Json.Nodes.JsonNode.Parse(payload)?.AsObject();
            if (body?["cod_amount"] is not System.Text.Json.Nodes.JsonValue value || !value.TryGetValue<decimal>(out var amount)
                || amount is < 0 or > 50000000 || decimal.Truncate(amount) != amount)
                throw new BusinessException("Tổng tiền thu COD cần là số nguyên đồng trong hạn mức GHN", 409);
            body["cod_amount"] = (int)amount;
            payload = body.ToJsonString();
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        { throw new BusinessException("Dữ liệu tạo vận đơn GHN không hợp lệ", 409); }
        var data = await SendOrderAsync(HttpMethod.Post, "create", shopId, payload, ct);
        if (!data.TryGetProperty("order_code", out var code) || code.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(code.GetString()) || code.GetString()!.Length > 100)
            throw new BusinessException("GHN chưa cấp mã vận đơn hợp lệ", 503);
        return code.GetString()!;
    }

    public async Task<GhnOrderState> ShipmentStateAsync(int shopId, string code, CancellationToken ct)
    {
        var data = await SendOrderAsync(HttpMethod.Get, "detail?order_code=" + Uri.EscapeDataString(code), shopId, null, ct);
        return ReadOrderState(data,shopId,code);
    }

    public async Task<GhnOrderState?> FindShipmentByClientCodeAsync(int shopId,string clientCode,CancellationToken ct)
    {
        if(string.IsNullOrWhiteSpace(clientCode)||clientCode.Length>50)throw new BusinessException("Mã đơn đối chiếu GHN không hợp lệ.",409);
        var data=await SendOrderAsync(HttpMethod.Get,"detail-by-client-code?client_order_code="+Uri.EscapeDataString(clientCode),shopId,null,ct,true);
        if(data.ValueKind==JsonValueKind.Undefined)return null;
        if(!data.TryGetProperty("client_order_code",out var actual)||actual.ValueKind!=JsonValueKind.String||actual.GetString()!=clientCode)
            throw new BusinessException("Mã đơn đối chiếu GHN không khớp.",409);
        var result=ReadOrderState(data,shopId,null);GhnLifecycleRules.Label(result.Status);return result;
    }

    private static GhnOrderState ReadOrderState(JsonElement data,int shopId,string? code)
    {
        try
        {
            var result = new GhnOrderState(data.GetProperty("order_code").GetString()!, data.GetProperty("shop_id").GetInt32(),
                data.GetProperty("status").GetString()!, data.TryGetProperty("is_cod_collected", out var collected) && collected.ValueKind == JsonValueKind.True,
                data.GetProperty("cod_amount").GetDecimal(),data.TryGetProperty("updated_date",out var updated)&&updated.ValueKind==JsonValueKind.String&&updated.TryGetDateTimeOffset(out var timestamp)?timestamp.ToUniversalTime():null);
            if (string.IsNullOrWhiteSpace(result.OrderCode)||result.OrderCode.Length>100||code!=null&&result.OrderCode != code || result.ShopId != shopId) throw new BusinessException("Vận đơn GHN không khớp cửa hàng", 409);
            if(string.IsNullOrWhiteSpace(result.Status))throw new BusinessException("Trạng thái vận đơn GHN không hợp lệ",503);
            return result;
        }
        catch (Exception ex) when (ex is KeyNotFoundException or InvalidOperationException or FormatException)
        { throw new BusinessException("Phản hồi vận đơn GHN không hợp lệ", 503); }
    }
}
