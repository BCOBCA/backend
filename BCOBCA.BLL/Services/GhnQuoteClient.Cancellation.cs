using System.Net.Http.Json;
using System.Text.Json;
using BCOBCA.BLL.Common;

namespace BCOBCA.BLL.Services;

public sealed partial class GhnQuoteClient
{
    public async Task CancelAsync(int shopId, string trackingCode, CancellationToken ct)
    {
        var token = config["Shipping:Ghn:TestToken"];
        if (shopId <= 0 || string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(trackingCode) || trackingCode.Length > 100)
            throw new BusinessException("Chưa đủ thông tin để xác nhận hủy vận đơn GHN.", 503);
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://dev-online-gateway.ghn.vn/shiip/public-api/v2/switch-status/cancel");
        request.Headers.Add("Token", token);
        request.Headers.Add("ShopId", shopId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        request.Content = JsonContent.Create(new { order_codes = new[] { trackingCode } });
        try
        {
            using var response = await client.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode) throw new BusinessException("GHN chưa xác nhận hủy vận đơn. Chưa hủy đơn hoặc hoàn tiền.", 503);
            var envelope = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            if (envelope.ValueKind != JsonValueKind.Object || !envelope.TryGetProperty("code", out var code) || !code.TryGetInt32(out var status) || status != 200
                || !envelope.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array || data.GetArrayLength() != 1)
                throw new BusinessException("Chưa xác minh được phản hồi hủy vận đơn GHN.", 503);
            var result = data[0];
            if (result.ValueKind != JsonValueKind.Object || !result.TryGetProperty("order_code", out var orderCode) || orderCode.GetString() != trackingCode
                || !result.TryGetProperty("result", out var accepted) || accepted.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                throw new BusinessException("Kết quả hủy vận đơn GHN không khớp.", 503);
            if (!accepted.GetBoolean()) throw new BusinessException("GHN từ chối hủy vận đơn. Cần kiểm tra tiến trình lấy hàng.", 409);
        }
        catch (HttpRequestException) { throw new BusinessException("Chưa kết nối được GHN để xác nhận hủy vận đơn.", 503); }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { throw new BusinessException("Chưa rõ kết quả hủy vận đơn GHN. Cần kiểm tra lại trước khi xử lý.", 503); }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        { throw new BusinessException("Chưa xác minh được kết quả hủy vận đơn GHN.", 503); }
    }
}
