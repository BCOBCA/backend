using System.Globalization;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using BCOBCA.BLL.Common;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace BCOBCA.BLL.Services;

public sealed record PayOsWebhook(long OrderCode,string LinkId,decimal Amount,string Reference,DateTimeOffset At);

public sealed class PayOsClient(HttpClient http,IConfiguration config,ILogger<PayOsClient>? logger=null)
{
    private const string Endpoint="https://api-merchant.payos.vn/v2/payment-requests";
    private string? Setting(string key)=>config["Payments:PayOS:"+key];
    public bool Available=>IsConfigured(config);
    public static bool IsConfigured(IConfiguration configuration)=>configuration.GetValue<bool>("Payments:PayOS:Enabled")
        &&new[]{"ClientId","ApiKey","ChecksumKey"}.All(k=>!string.IsNullOrWhiteSpace(configuration["Payments:PayOS:"+k]))
        &&Uri.TryCreate(configuration["App:PublicUrl"],UriKind.Absolute,out var uri)
        &&(uri.Scheme=="https"||uri.Scheme=="http"&&uri.IsLoopback)&&uri.UserInfo==""&&uri.Query==""&&uri.Fragment=="";
    private Uri? PublicUrl()=>Uri.TryCreate(config["App:PublicUrl"],UriKind.Absolute,out var uri)
        &&(uri.Scheme=="https"||uri.Scheme=="http"&&uri.IsLoopback)&&uri.UserInfo==""&&uri.Query==""&&uri.Fragment==""?uri:null;
    private void RequireAvailable(){if(!Available)throw new BusinessException("Thanh toán QR PayOS chưa được cấu hình.",503);}

    public async Task<JsonElement> CreateAsync(long orderCode,decimal amount,string description,Guid orderId,DateTimeOffset expiresAt,CancellationToken ct)
    {
        RequireAvailable();
        if(amount<=0||amount>2000000000||decimal.Truncate(amount)!=amount)throw new BusinessException("Số tiền PayOS phải là số nguyên đồng, không quá 2 tỷ đồng.",409);
        var destination=PublicUrl()!.AbsoluteUri.TrimEnd('/')+"/payment?orderId="+orderId;
        var canonical=$"amount={amount.ToString("0",CultureInfo.InvariantCulture)}&cancelUrl={destination}&description={description}&orderCode={orderCode}&returnUrl={destination}";
        var payload=JsonSerializer.Serialize(new{orderCode,amount=(long)amount,description,cancelUrl=destination,returnUrl=destination,expiredAt=expiresAt.ToUnixTimeSeconds(),signature=Sign(canonical)});
        var data=await SendAsync(HttpMethod.Post,Endpoint,payload,true,ct);ValidatePaymentData(data,orderCode,true);
        if(data.GetProperty("amount").GetDecimal()!=amount)throw new BusinessException("Số tiền PayOS không khớp yêu cầu.",409);
        return data;
    }

    public async Task<JsonElement> GetAsync(long orderCode,CancellationToken ct)
    {
        var data=await SendAsync(HttpMethod.Get,Endpoint+"/"+orderCode.ToString(CultureInfo.InvariantCulture),null,false,ct);
        ValidatePaymentData(data,orderCode,false);return data;
    }
    private static void ValidatePaymentData(JsonElement data,long orderCode,bool creation)
    {
        static bool Money(JsonElement data,string name)=>data.TryGetProperty(name,out var value)&&value.ValueKind==JsonValueKind.Number
            &&value.TryGetDecimal(out var amount)&&amount>=0&&amount<=9999999999999999m&&decimal.Truncate(amount)==amount;
        if(!data.TryGetProperty("orderCode",out var code)||code.ValueKind!=JsonValueKind.Number||!code.TryGetInt64(out var actual)||actual!=orderCode
            ||!Money(data,"amount")||!data.TryGetProperty(creation?"paymentLinkId":"id",out var link)||link.ValueKind!=JsonValueKind.String
            ||string.IsNullOrWhiteSpace(link.GetString())||link.GetString()!.Length>150
            ||!data.TryGetProperty("status",out var status)||status.ValueKind!=JsonValueKind.String||string.IsNullOrWhiteSpace(status.GetString())
            ||data.TryGetProperty("currency",out var currency)&&(currency.ValueKind!=JsonValueKind.String||currency.GetString()!="VND")
            ||!creation&&(!Money(data,"amountPaid")||!Money(data,"amountRemaining")))throw new BusinessException("Dữ liệu giao dịch PayOS không hợp lệ hoặc không khớp yêu cầu.",503);
    }

    private async Task<JsonElement> SendAsync(HttpMethod method,string url,string? payload,bool requireSignature,CancellationToken ct)
    {
        RequireAvailable();using var request=new HttpRequestMessage(method,url);
        request.Headers.Add("x-client-id",Setting("ClientId"));request.Headers.Add("x-api-key",Setting("ApiKey"));
        if(payload!=null)request.Content=new StringContent(payload,Encoding.UTF8,"application/json");
        try{
            using var response=await http.SendAsync(request,ct);
            var root=await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            if(!response.IsSuccessStatusCode||root.GetProperty("code").GetString()!="00"||!root.TryGetProperty("data",out var data)||data.ValueKind!=JsonValueKind.Object)
                throw new BusinessException("PayOS chưa xác nhận giao dịch. Vui lòng thử kiểm tra lại.",503);
            if(requireSignature||root.TryGetProperty("signature",out _))ValidateSignature(data,root.GetProperty("signature").GetString());
            return data;
        }
        catch(HttpRequestException){throw new BusinessException("Không kết nối được PayOS. Đơn hàng được giữ để kiểm tra lại.",503);}
        catch(TaskCanceledException)when(!ct.IsCancellationRequested){throw new BusinessException("PayOS phản hồi chậm. Vui lòng kiểm tra lại thanh toán.",503);}
        catch(Exception ex)when(ex is JsonException or InvalidOperationException or KeyNotFoundException or FormatException){throw new BusinessException("Phản hồi PayOS không hợp lệ.",503);}
    }

    public PayOsWebhook VerifyWebhook(string body)
    {
        RequireAvailable();
        var field="json";
        JsonElement Read(JsonElement parent,string name,string path){field=path;return parent.GetProperty(name);}
        string ReadText(JsonElement data,string name,int max){field="data."+name;return Text(data,name,max);}
        try{
            using var doc=JsonDocument.Parse(body);var root=doc.RootElement;var data=Read(root,"data","data");
            var signature=Read(root,"signature","signature").GetString();field="data";
            ValidateSignature(data,signature);
            // Dashboard webhook checks omit success; signed transaction data remains mandatory.
            if(Read(root,"code","code").GetString()!="00"||(root.TryGetProperty("success",out var success)&&success.ValueKind!=JsonValueKind.True)
                ||Read(data,"code","data.code").GetString()!="00"||Read(data,"currency","data.currency").GetString()!="VND")throw new BusinessException("Thông báo PayOS chưa xác nhận thanh toán thành công.",409);
            return new(Read(data,"orderCode","data.orderCode").GetInt64(),ReadText(data,"paymentLinkId",150),Read(data,"amount","data.amount").GetDecimal(),ReadText(data,"reference",150),ParseTime(ReadText(data,"transactionDateTime",100)));
        }
        catch(Exception ex)when(ex is JsonException or InvalidOperationException or KeyNotFoundException or FormatException){
            // Field paths are fixed by this parser; never include payload values or exception messages.
            logger?.LogWarning("PayOS webhook malformed at {Field}; failure {ExceptionType}",field,ex.GetType().Name);
            throw new BusinessException("Thông báo PayOS không hợp lệ.",400);
        }
    }

    internal static string Text(JsonElement data,string name,int max)
    {var value=data.GetProperty(name).GetString();return !string.IsNullOrWhiteSpace(value)&&value.Length<=max?value:throw new BusinessException("Dữ liệu PayOS không hợp lệ.",503);}
    internal static DateTimeOffset ParseTime(string value)
    {
        if(DateTime.TryParseExact(value,"yyyy-MM-dd HH:mm:ss",CultureInfo.InvariantCulture,DateTimeStyles.None,out var local))return new DateTimeOffset(DateTime.SpecifyKind(local,DateTimeKind.Unspecified),TimeSpan.FromHours(7)).ToUniversalTime();
        if(DateTimeOffset.TryParse(value,CultureInfo.InvariantCulture,DateTimeStyles.None,out var at)
            &&(value.EndsWith('Z')||value.Length>=6&&value[^3]==':'&&(value[^6]=='+'||value[^6]=='-')))return at.ToUniversalTime();
        throw new BusinessException("Thời gian giao dịch PayOS không hợp lệ.",503);
    }
    private string Sign(string text)=>Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Setting("ChecksumKey")!),Encoding.UTF8.GetBytes(text)));
    private void ValidateSignature(JsonElement data,string? signature)
    {
        if(signature==null||signature.Length!=64||!signature.All(Uri.IsHexDigit))throw new BusinessException("Chữ ký PayOS không hợp lệ.",401);
        var canonical=string.Join("&",data.EnumerateObject().OrderBy(p=>p.Name,StringComparer.Ordinal).Select(p=>p.Name+"="+Value(p.Value)));
        if(!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(Sign(canonical)),Convert.FromHexString(signature)))throw new BusinessException("Chữ ký PayOS không khớp.",401);
    }
    private static string Value(JsonElement value)=>value.ValueKind switch{
        JsonValueKind.Null=>"",JsonValueKind.String=>value.GetString() is null or "null" or "undefined"?"":value.GetString()!,
        JsonValueKind.Array or JsonValueKind.Object=>JsonSerializer.Serialize(Sorted(value),new JsonSerializerOptions{Encoder=JavaScriptEncoder.UnsafeRelaxedJsonEscaping}),
        JsonValueKind.True=>"true",JsonValueKind.False=>"false",_=>value.GetRawText()};
    private static object? Sorted(JsonElement value)=>value.ValueKind switch{
        JsonValueKind.Object=>value.EnumerateObject().OrderBy(p=>p.Name,StringComparer.Ordinal).ToDictionary(p=>p.Name,p=>Sorted(p.Value)),
        JsonValueKind.Array=>value.EnumerateArray().Select(Sorted).ToArray(),JsonValueKind.Null=>null,_=>value};
}
