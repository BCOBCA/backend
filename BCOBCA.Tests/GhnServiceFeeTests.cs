using System.Net;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.Services;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace BCOBCA.Tests;

public sealed class GhnServiceFeeTests
{
    [Fact]
    public async Task FailedOrderInvoiceSeparatesOnlyActuallyChargedReturnComponents()
    {
        using var http=new HttpClient(new Handler("{\"code\":200,\"data\":{\"order_code\":\"FEE1\",\"detail\":{\"main_service\":32000,\"return\":15000,\"total\":47000}}}"));
        var invoice=await new GhnQuoteClient(http,Config()).ServiceInvoiceAsync(123,"FEE1",default);
        Assert.Equal(32000,invoice.OutboundAmount);Assert.Equal(15000,invoice.ReturnAmount);
    }

    [Theory]
    [InlineData("{\"main_service\":32000,\"insurance\":1000,\"coupon\":-2000,\"total\":31000}",31000)]
    [InlineData("{\"main_service\":32000,\"coupon\":2000,\"total\":30000}",30000)]
    [InlineData("{\"main_service\":0}",0)]
    [InlineData("{\"main_service\":32000,\"r2s\":1000}",33000)]
    public async Task UsesAuthenticatedActualComponentsIncludingCouponAndRedelivery(string detail,int expected)
    {
        using var http=new HttpClient(new Handler("{\"code\":200,\"data\":{\"order_code\":\"FEE1\",\"detail\":"+detail+"}}"));
        var fee=await new GhnQuoteClient(http,Config()).ServiceFeeAsync(123,"FEE1",default);
        Assert.Equal(expected,fee.Amount);Assert.Contains("FEE1",fee.EvidenceJson);
    }

    [Theory]
    [InlineData("{\"main_service\":32000,\"total\":1}")]
    [InlineData("{\"main_service\":32000,\"coupon\":2000,\"total\":34000}")]
    [InlineData("{\"main_service\":-1}")]
    [InlineData("{\"main_service\":1.5}")]
    [InlineData("{\"main_service\":32000,\"unexpected_fee\":100}")]
    [InlineData("{\"main_service\":32000,\"return\":1000,\"total\":33000}")]
    [InlineData("{\"main_service\":0,\"coupon\":-1}")]
    [InlineData("{\"main_service\":null}")]
    [InlineData("{\"total\":32000}")]
    [InlineData("{\"main_service\":50000001}")]
    [InlineData("{\"main_service\":32000,\"main_service\":32000}")]
    public async Task RejectsAmbiguousOrUnsupportedInvoicesWithoutQuoteFallback(string detail)
    {
        using var http=new HttpClient(new Handler("{\"code\":200,\"data\":{\"order_code\":\"FEE1\",\"detail\":"+detail+"}}"));
        await Assert.ThrowsAsync<BusinessException>(()=>new GhnQuoteClient(http,Config()).ServiceFeeAsync(123,"FEE1",default));
    }

    [Fact]
    public async Task RejectsAnotherTrackingCode()
    {
        using var http=new HttpClient(new Handler("{\"code\":200,\"data\":{\"order_code\":\"OTHER\",\"detail\":{\"main_service\":32000}}}"));
        await Assert.ThrowsAsync<BusinessException>(()=>new GhnQuoteClient(http,Config()).ServiceFeeAsync(123,"FEE1",default));
    }

    private static IConfiguration Config()=>new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{["Shipping:Ghn:TestToken"]="fixture-token"}).Build();
    private sealed class Handler(string json):HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            Assert.Equal(HttpMethod.Get,request.Method);Assert.EndsWith("/soc?order_code=FEE1",request.RequestUri!.AbsoluteUri);
            Assert.Equal("123",request.Headers.GetValues("ShopId").Single());Assert.Equal("fixture-token",request.Headers.GetValues("Token").Single());
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(json)});
        }
    }
}
