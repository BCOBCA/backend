using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed class PayOsClientTests
{
    [Fact]
    public void MalformedWebhookLogsOnlyFailingFieldAndExceptionType()
    {
        var logger = new WebhookLogger();
        using var services = new ServiceCollection().AddSingleton<ILogger<PayOsClient>>(logger).BuildServiceProvider();
        using var http = new HttpClient(new Handler(_ => throw new InvalidOperationException("No provider request expected")));
        var client = ActivatorUtilities.CreateInstance<PayOsClient>(services, http, Config());
        var data = JsonSerializer.SerializeToElement(new {
            orderCode = "private-order",
            amount = 3000, currency = "VND", code = "00", paymentLinkId = "private-link",
            reference = "private-reference", transactionDateTime = "2023-02-04 18:25:00"
        });
        var signature = Signature(data);
        var body = JsonSerializer.Serialize(new { code = "00", success = true, data, signature });

        var error = Assert.Throws<BusinessException>(() => client.VerifyWebhook(body));

        Assert.Equal(400, error.StatusCode);
        var entry = Assert.Single(logger.Entries);
        Assert.Contains("data.orderCode", entry);
        Assert.Contains("InvalidOperationException", entry);
        Assert.DoesNotContain("private", entry);
        Assert.DoesNotContain(signature, entry);
        Assert.DoesNotContain("test-checksum", entry);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SignedWebhookAcceptsMissingOrTrueSuccess(bool includeSuccess)
    {
        using var http = new HttpClient(new Handler(_ => throw new InvalidOperationException("No provider request expected")));
        var data = WebhookData();
        var envelope = new Dictionary<string, object?> { ["code"] = "00", ["data"] = data, ["signature"] = Signature(data) };
        if (includeSuccess) envelope["success"] = true;

        var result = new PayOsClient(http, Config()).VerifyWebhook(JsonSerializer.Serialize(envelope));

        Assert.Equal(123, result.OrderCode);
        Assert.Equal(3000m, result.Amount);
        Assert.Equal("bank-ref", result.Reference);
    }

    [Theory]
    [InlineData("false")]
    [InlineData("null")]
    [InlineData("\"true\"")]
    [InlineData("1")]
    public void SignedWebhookRejectsExplicitUnsuccessfulOrMalformedSuccess(string successJson)
    {
        using var http = new HttpClient(new Handler(_ => throw new InvalidOperationException("No provider request expected")));
        var data = WebhookData();
        var body = JsonSerializer.Serialize(new { code = "00", data, signature = Signature(data), success = JsonSerializer.Deserialize<JsonElement>(successJson) });
        Assert.Equal(409, Assert.Throws<BusinessException>(() => new PayOsClient(http, Config()).VerifyWebhook(body)).StatusCode);
    }

    [Theory]
    [InlineData(false, "00", "00", "VND")]
    [InlineData(true, "01", "00", "VND")]
    [InlineData(true, "00", "01", "VND")]
    [InlineData(true, "00", "00", "USD")]
    public void MissingSuccessNeverBypassesSignatureOrSuccessfulVndPayment(bool validSignature, string code, string dataCode, string currency)
    {
        using var http = new HttpClient(new Handler(_ => throw new InvalidOperationException("No provider request expected")));
        var data = WebhookData(dataCode, currency);
        var body = JsonSerializer.Serialize(new { code, data, signature = validSignature ? Signature(data) : new string('0', 64) });
        Assert.Equal(validSignature ? 409 : 401, Assert.Throws<BusinessException>(() => new PayOsClient(http, Config()).VerifyWebhook(body)).StatusCode);
    }

    private static JsonElement WebhookData(string code = "00", string currency = "VND") => JsonSerializer.SerializeToElement(new {
        orderCode = 123, amount = 3000, currency, code, paymentLinkId = "link", reference = "bank-ref", transactionDateTime = "2023-02-04 18:25:00"
    });

    private sealed class WebhookLogger : ILogger<PayOsClient>
    {
        public List<string> Entries { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<TState>(LogLevel level, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Entries.Add(formatter(state, exception));
    }

    [Fact]
    public void PayOsUsesExistingPaymentsWithoutSessionTableOrNewColumns()
    {
        using var db=new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql("Host=127.0.0.1;Port=55433;Database=postgres;Username=postgres").Options);
        Assert.Null(db.Model.FindEntityType("BCOBCA.DAL.Entities.PayOsCheckoutSession"));
        Assert.Null(db.Model.FindEntityType(typeof(Payment))!.FindProperty("PayOsSessionId"));
    }
    [Theory]
    [InlineData("{\"orderCode\":\"123\",\"amount\":100000,\"amountPaid\":0,\"amountRemaining\":100000,\"status\":\"PENDING\",\"id\":\"link\"}")]
    [InlineData("{\"orderCode\":123,\"amount\":100000,\"amountPaid\":-1,\"amountRemaining\":100000,\"status\":\"PENDING\",\"id\":\"link\"}")]
    [InlineData("{\"orderCode\":123,\"amount\":100000,\"amountPaid\":0,\"amountRemaining\":100000,\"status\":\"PENDING\",\"id\":\"link\",\"currency\":\"USD\"}")]
    public async Task PayOsRejectsMalformedAuthenticatedProviderState(string data)
    {
        using var http=new HttpClient(new Handler(_=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("{\"code\":\"00\",\"data\":"+data+"}")})));
        await Assert.ThrowsAsync<BusinessException>(()=>new PayOsClient(http,Config()).GetAsync(123,default));
    }
    internal static IConfiguration Config()=>new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{
        ["Payments:PayOS:Enabled"]="true",["Payments:PayOS:ClientId"]="test-client",["Payments:PayOS:ApiKey"]="test-api",
        ["Payments:PayOS:ChecksumKey"]="test-checksum",["App:PublicUrl"]="https://shop.example.test"}).Build();
    internal static string Signature(JsonElement data)=>Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes("test-checksum"),Encoding.UTF8.GetBytes(string.Join("&",data.EnumerateObject().OrderBy(p=>p.Name,StringComparer.Ordinal).Select(p=>$"{p.Name}={(p.Value.ValueKind==JsonValueKind.String?p.Value.GetString():p.Value.GetRawText())}")))));
    internal sealed class Handler(Func<HttpRequestMessage,Task<HttpResponseMessage>> respond):HttpMessageHandler{
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)=>respond(request);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PayOsWebhookRejectsUnsignedOrTamperedAmounts(bool tampered)
    {
        using var http=new HttpClient(new Handler(_=>throw new InvalidOperationException("No HTTP during signature verification")));
        var client=new PayOsClient(http,Config());
        var data=JsonSerializer.SerializeToElement(new{orderCode=123,amount=100000,currency="VND",paymentLinkId="link",reference="bank-ref",transactionDateTime="2026-12-10 10:00:00",code="00"});
        var signature=tampered?Signature(data):"";
        var body=JsonSerializer.Serialize(new{code="00",success=true,data=JsonSerializer.SerializeToElement(new{orderCode=123,amount=200000,currency="VND",paymentLinkId="link",reference="bank-ref",transactionDateTime="2026-12-10 10:00:00",code="00"}),signature});
        Assert.Throws<BusinessException>(()=>client.VerifyWebhook(body));
    }

    [Fact]
    public async Task PayOsCreationSignsTheFrozenAmountAndChecksResponseSignature()
    {
        using var http=new HttpClient(new Handler(async request=>{
            Assert.Equal("https://api-merchant.payos.vn/v2/payment-requests",request.RequestUri!.AbsoluteUri);
            Assert.Equal("test-client",request.Headers.GetValues("x-client-id").Single());
            using var payload=JsonDocument.Parse(await request.Content!.ReadAsStringAsync());var p=payload.RootElement;
            var canonical=$"amount=100000&cancelUrl=https://shop.example.test/payment?orderId={Guid.Empty}&description=BCA123456&orderCode=123&returnUrl=https://shop.example.test/payment?orderId={Guid.Empty}";
            var expected=Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes("test-checksum"),Encoding.UTF8.GetBytes(canonical)));
            Assert.Equal(expected,p.GetProperty("signature").GetString());
            var data=JsonSerializer.SerializeToElement(new{orderCode=123,amount=100000,currency="VND",paymentLinkId="link",status="PENDING",checkoutUrl="https://pay.payos.vn/web/link",qrCode="bank-qr",bin="970422",accountNumber="123",accountName="TEST",description="BCA123456"});
            return new(HttpStatusCode.OK){Content=new StringContent(JsonSerializer.Serialize(new{code="00",data,signature=Signature(data)}))};
        }));
        var result=await new PayOsClient(http,Config()).CreateAsync(123,100000,"BCA123456",Guid.Empty,DateTimeOffset.UtcNow.AddMinutes(15),default);
        Assert.Equal("bank-qr",result.GetProperty("qrCode").GetString());
    }
}
