using System.Text.Json;
using BCOBCA.BLL.Common;

namespace BCOBCA.BLL.Services;

public sealed record GhnServiceFee(decimal Amount,string EvidenceJson);
public sealed record GhnServiceInvoice(decimal OutboundAmount,decimal ReturnAmount,string EvidenceJson);

public sealed partial class GhnQuoteClient
{
    private static readonly HashSet<string> FeeComponents = ["main_service","insurance","cod_fee","station_do","station_pu","return","r2s","return_again","coupon","document_return","double_check","double_check_deliver","pick_remote_areas_fee","deliver_remote_areas_fee","pick_remote_areas_fee_return","deliver_remote_areas_fee_return","cod_failed_fee","change_to_address_fee","change_return_address_fee"];

    public async Task<GhnServiceFee> ServiceFeeAsync(int shopId,string code,CancellationToken ct)
    {
        var invoice=await ReadServiceInvoiceAsync(shopId,code,false,ct);
        return new(invoice.OutboundAmount,invoice.EvidenceJson);
    }
    public Task<GhnServiceInvoice> ServiceInvoiceAsync(int shopId,string code,CancellationToken ct)=>ReadServiceInvoiceAsync(shopId,code,true,ct);

    private async Task<GhnServiceInvoice> ReadServiceInvoiceAsync(int shopId,string code,bool allowReturn,CancellationToken ct)
    {
        var data=await SendOrderAsync(HttpMethod.Get,"soc?order_code="+Uri.EscapeDataString(code),shopId,null,ct);
        try
        {
            if(data.GetProperty("order_code").GetString()!=code)throw new BusinessException("Phí GHN không khớp vận đơn.",503);
            var detail=data.GetProperty("detail");
            if(detail.ValueKind!=JsonValueKind.Object||!detail.TryGetProperty("main_service",out _))throw new BusinessException("GHN chưa trả chi tiết phí thực tế.",503);
            decimal total=0,returnTotal=0,discount=0;
            var seen=new HashSet<string>();
            foreach(var part in detail.EnumerateObject())
            {
                if(!seen.Add(part.Name)||part.Value.ValueKind!=JsonValueKind.Number||!part.Value.TryGetDecimal(out var amount)
                    ||decimal.Truncate(amount)!=amount||Math.Abs(amount)>50000000||amount<0&&part.Name!="coupon")
                    throw new BusinessException("Chi tiết phí GHN không hợp lệ.",503);
                if(part.Name=="total")continue;
                if(!FeeComponents.Contains(part.Name)&&amount!=0)throw new BusinessException("Có phụ phí GHN cần đối soát riêng.",503);
                // A successful outbound invoice must not silently absorb return transport.
                var returning=part.Name is "return" or "return_again" or "pick_remote_areas_fee_return" or "deliver_remote_areas_fee_return" or "change_return_address_fee";
                if(returning&&amount!=0&&!allowReturn)
                    throw new BusinessException("Phí hoàn GHN cần ghi riêng theo vận chuyển hoàn thực tế.",503);
                if(returning)returnTotal+=amount;
                if(part.Name=="coupon")discount=Math.Abs(amount);
                // Coupon is a discount; reconcile either signed representation
                // against the provider's total rather than adding it as a surcharge.
                total+=part.Name=="coupon"?-Math.Abs(amount):amount;
            }
            if(total<0||total>50000000||detail.TryGetProperty("total",out var supplied)&&supplied.GetDecimal()!=total)
                throw new BusinessException("Tổng phí GHN không khớp chi tiết.",503);
            if(returnTotal>0&&discount>0)throw new BusinessException("Cần đối soát phân bổ giảm phí GHN giữa lượt giao và lượt hoàn.",503);
            return new(total-returnTotal,returnTotal,data.GetRawText());
        }
        catch(Exception ex) when(ex is KeyNotFoundException or InvalidOperationException or FormatException)
        {throw new BusinessException("GHN chưa trả phí thực tế hợp lệ.",503);}
    }
}
