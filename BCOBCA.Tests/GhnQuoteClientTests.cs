using System.Net;
using System.Text.Json;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Entities;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace BCOBCA.Tests;

public sealed class GhnQuoteClientTests
{
    [Theory]
    [InlineData(400,"Đơn hàng không tồn tại",true)]
    [InlineData(400,"CLIENT_NOT_OWNER_OF_SHOP",false)]
    [InlineData(403,"Permission denied",false)]
    [InlineData(500,"SERVER_ERROR_COMMON",false)]
    public async Task RecoveryLookupOnlyTreatsExplicitMissingOrderAsAbsent(int status,string message,bool absent)
    {
        using var http=new HttpClient(new Handler(request=>{
            Assert.Equal(HttpMethod.Get,request.Method);
            Assert.Equal("123",request.Headers.GetValues("ShopId").Single());
            Assert.Contains("detail-by-client-code?client_order_code=BCA-TEST",request.RequestUri!.AbsoluteUri);
            return Task.FromResult(new HttpResponseMessage((HttpStatusCode)status){Content=new StringContent(JsonSerializer.Serialize(new{code=status,message}))});
        }));
        var client=new GhnQuoteClient(http,Config());
        if(absent)Assert.Null(await client.FindShipmentByClientCodeAsync(123,"BCA-TEST",default));
        else await Assert.ThrowsAsync<BusinessException>(()=>client.FindShipmentByClientCodeAsync(123,"BCA-TEST",default));
    }

    [Theory]
    [InlineData(124,"BCA-TEST")]
    [InlineData(123,"OTHER")]
    public async Task RecoveryLookupRejectsAnotherShopOrClientOrder(int shop,string code)
    {
        using var http=new HttpClient(new Handler(_=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(JsonSerializer.Serialize(new{code=200,data=new{order_code="GHN-OTHER",shop_id=shop,client_order_code=code,status="ready_to_pick",cod_amount=100000}}))})));
        await Assert.ThrowsAsync<BusinessException>(()=>new GhnQuoteClient(http,Config()).FindShipmentByClientCodeAsync(123,"BCA-TEST",default));
    }

    [Theory]
    [InlineData("{\"code\":200,\"data\":[{\"order_code\":\"CANCEL1\",\"result\":true}]}", true)]
    [InlineData("{\"code\":200,\"data\":[{\"order_code\":\"CANCEL1\",\"result\":false}]}", false)]
    [InlineData("{\"code\":200,\"data\":[{\"order_code\":\"OTHER\",\"result\":true}]}", false)]
    [InlineData("{\"code\":200,\"data\":[]}", false)]
    [InlineData("{\"code\":200,\"data\":{\"result\":true}}", false)]
    [InlineData("{\"code\":400,\"data\":null}", false)]
    [InlineData("invalid-json", false)]
    public async Task CarrierCancellationChecksAuthenticatedPerOrderResult(string reply, bool confirmed)
    {
        using var http = new HttpClient(new Handler(async request => {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://dev-online-gateway.ghn.vn/shiip/public-api/v2/switch-status/cancel", request.RequestUri!.AbsoluteUri);
            Assert.Equal("test-token", request.Headers.GetValues("Token").Single());
            Assert.Equal("123", request.Headers.GetValues("ShopId").Single());
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            Assert.Equal("CANCEL1", body.RootElement.GetProperty("order_codes")[0].GetString());
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(reply) };
        }));
        var client = new GhnQuoteClient(http, Config());
        if (confirmed) await client.CancelAsync(123, "CANCEL1", default);
        else await Assert.ThrowsAsync<BusinessException>(() => client.CancelAsync(123, "CANCEL1", default));
    }

    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => respond(request);
    }
    private static readonly UserAddress Address = new() { RecipientName = "Test customer", Phone = "0901234567", AddressLine = "Test address", ProvinceCode = "79", WardCode = "26734" };
    private static readonly GhnPackage Package = new(123, 500, 20, 15, 10, 250000, [new { name = "Test item", quantity = 1, weight = 500, length = 20, width = 15, height = 10 }]);
    private static IConfiguration Config(string? token = "test-token") => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Shipping:Ghn:TestToken"] = token }).Build();

    [Theory]
    [InlineData("61900.00", "61900")]
    [InlineData("0.00", "0")]
    [InlineData("50000000.00", "50000000")]
    public async Task ShipmentCreationSendsWholeDongAsJsonIntegerIncludingExistingSnapshots(string storedAmount, string expected)
    {
        var payload = "{\"cod_amount\":" + storedAmount + ",\"client_order_code\":\"BCA-TEST\",\"payment_type_id\":1}";
        using var http = new HttpClient(new Handler(async request => {
            Assert.Equal("https://dev-online-gateway.ghn.vn/shiip/public-api/v2/shipping-order/create", request.RequestUri!.AbsoluteUri);
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            Assert.Equal(expected, body.RootElement.GetProperty("cod_amount").GetRawText());
            Assert.Equal("BCA-TEST", body.RootElement.GetProperty("client_order_code").GetString());
            Assert.Equal(1, body.RootElement.GetProperty("payment_type_id").GetInt32());
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"code":200,"data":{"order_code":"GHN-TEST"}}""") };
        }));
        Assert.Equal("GHN-TEST", await new GhnQuoteClient(http, Config()).CreateShipmentAsync(123, payload, default));
    }

    [Theory]
    [InlineData("61900.50")]
    [InlineData("-1")]
    [InlineData("50000001")]
    [InlineData("\"61900\"")]
    [InlineData("null")]
    public async Task ShipmentCreationNeverRoundsOrSendsInvalidCod(string amount)
    {
        var called = false;
        using var http = new HttpClient(new Handler(_ => { called = true; throw new InvalidOperationException("Unexpected carrier request"); }));
        await Assert.ThrowsAsync<BusinessException>(() => new GhnQuoteClient(http, Config()).CreateShipmentAsync(123, "{\"cod_amount\":" + amount + "}", default));
        Assert.False(called);
    }

    [Fact]
    public async Task CallsOnlyStagingPreviewWithItsStoreAndDoesNotCreateAnOrder()
    {
        var calls = 0;
        using var http = new HttpClient(new Handler(async request => {
            calls++; Assert.Equal(GhnQuoteClient.PreviewUrl, request.RequestUri!.AbsoluteUri);
            Assert.Equal("dev-online-gateway.ghn.vn", request.RequestUri.Host);
            Assert.Equal("test-token", Assert.Single(request.Headers.GetValues("Token")));
            Assert.Equal("123", Assert.Single(request.Headers.GetValues("ShopId")));
            var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync()).RootElement;
            Assert.Equal(500, body.GetProperty("weight").GetInt32());
            Assert.True(body.GetProperty("is_new_to_address").GetBoolean());
            Assert.Equal(250000, body.GetProperty("cod_amount").GetDecimal());
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"code":200,"data":{"order_code":"","total_fee":23000,"expected_delivery_time":"2026-11-15T12:00:00Z"}}""") };
        }));
        var rate = await new GhnQuoteClient(http, Config()).QuoteAsync(Address, "Hồ Chí Minh", "Phường Sài Gòn", Package, default);
        Assert.Equal(23000m, rate.Fee); Assert.NotNull(rate.ExpectedDeliveryAt); Assert.Equal(1, calls);
    }

    [Fact]
    public async Task SelectedWarehouseOverridesTheShopOriginWithoutCreatingAShipment()
    {
        using var http = new HttpClient(new Handler(async request => {
            Assert.Equal(GhnQuoteClient.PreviewUrl, request.RequestUri!.AbsoluteUri);
            var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync()).RootElement;
            Assert.Equal("Kho Đà Nẵng", body.GetProperty("from_name").GetString());
            Assert.Equal("0901234567", body.GetProperty("from_phone").GetString());
            Assert.Equal("12 Nguyễn Văn Linh", body.GetProperty("from_address").GetString());
            Assert.Equal("Đà Nẵng", body.GetProperty("from_province_name").GetString());
            Assert.Equal("Phường Hải Châu", body.GetProperty("from_ward_name").GetString());
            Assert.True(body.GetProperty("is_new_from_address").GetBoolean());
            Assert.Equal("Kho trả Hà Nội", body.GetProperty("return_name").GetString());
            Assert.Equal("34 Hoàn Kiếm", body.GetProperty("return_address").GetString());
            Assert.True(body.GetProperty("is_new_return_address").GetBoolean());
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"code":200,"data":{"order_code":"","total_fee":31000}}""") };
        }));
        var package = Package with { Pickup = new GhnPickup("Kho Đà Nẵng", "0901234567", "12 Nguyễn Văn Linh", "Đà Nẵng", "Phường Hải Châu"), Return = new GhnPickup("Kho trả Hà Nội", "0901234567", "34 Hoàn Kiếm", "Hà Nội", "Phường Hoàn Kiếm") };
        var rate = await new GhnQuoteClient(http, Config()).QuoteAsync(Address, "Hồ Chí Minh", "Phường Sài Gòn", package, default);
        Assert.Equal(31000m, rate.Fee);
    }

    [Theory]
    [InlineData("{\"code\":200,\"data\":{\"total_fee\":-1}}")]
    [InlineData("{\"code\":400,\"data\":null}")]
    [InlineData("{\"code\":200,\"data\":{}}")]
    [InlineData("{\"code\":\"200\",\"data\":{\"total_fee\":23000}}")]
    [InlineData("{\"code\":200,\"data\":{\"total_fee\":23000,\"order_code\":\"unexpected-order\"}}")]
    public async Task RejectsInvalidQuotesInsteadOfUsingAnInventedFlatFee(string json)
    {
        using var http = new HttpClient(new Handler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) })));
        await Assert.ThrowsAsync<BusinessException>(() => new GhnQuoteClient(http, Config()).QuoteAsync(Address, "Hồ Chí Minh", "Phường Sài Gòn", Package, default));
    }

    [Fact]
    public async Task InvalidRecipientPhoneIsAnActionableValidationError()
    {
        using var http = new HttpClient(new Handler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest) {
            Content = new StringContent("""{"code":400,"code_message":"PHONE_INVALID","message":"Sensitive provider details"}""")
        })));
        var error = await Assert.ThrowsAsync<BusinessException>(() => new GhnQuoteClient(http, Config()).QuoteAsync(Address, "Hồ Chí Minh", "Xã Bình Chánh", Package, default));
        Assert.Equal(422, error.StatusCode);
        Assert.Contains("Số điện thoại nhận hàng", error.Message);
        Assert.DoesNotContain("Sensitive provider details", error.Message);
    }

    [Fact]
    public async Task MissingTestCredentialsNeverMakesANetworkCall()
    {
        using var http = new HttpClient(new Handler(_ => throw new InvalidOperationException("Unexpected network request")));
        await Assert.ThrowsAsync<BusinessException>(() => new GhnQuoteClient(http, Config(null)).QuoteAsync(Address, "Hồ Chí Minh", "Phường Sài Gòn", Package, default));
    }

    [Theory]
    [InlineData(400, "{\"code_message\":\"OTHER_ERROR\"}")]
    [InlineData(400, "{\"code_message\":123}")]
    [InlineData(400, "not json")]
    [InlineData(401, "{\"code_message\":\"PHONE_INVALID\"}")]
    public async Task OtherProviderErrorsRemainUnavailableWithoutExposingDetails(int status, string body)
    {
        using var http = new HttpClient(new Handler(_ => Task.FromResult(new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(body) })));
        var error = await Assert.ThrowsAsync<BusinessException>(() => new GhnQuoteClient(http, Config()).QuoteAsync(Address, "Hồ Chí Minh", "Phường Sài Gòn", Package, default));
        Assert.Equal(503, error.StatusCode);
        Assert.DoesNotContain("PHONE_INVALID", error.Message);
        Assert.DoesNotContain("OTHER_ERROR", error.Message);
    }

    [Fact]
    public async Task AddressLookupNeverSendsTheCarrierTokenToTheLocationService()
    {
        using var http = new HttpClient(new Handler(request => {
            Assert.Equal("provinces.open-api.vn", request.RequestUri!.Host);
            Assert.False(request.Headers.Contains("Token"));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"code":79,"name":"Hồ Chí Minh","wards":[{"code":26734,"name":"Phường Sài Gòn"}]}""") });
        }));
        var names = await new GhnQuoteClient(http, Config()).AddressNamesAsync(Address, default);
        Assert.Equal("Phường Sài Gòn", names.Ward);
    }
}
