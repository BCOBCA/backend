using System.Net;
using System.Text;
using System.Text.Json;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.Services;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace BCOBCA.Tests;

public sealed class AccountEmailSenderTests
{
    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler
    { protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => send(request); }
    private static IConfiguration Configuration(params (string Key, string? Value)[] entries) => new ConfigurationBuilder()
        .AddInMemoryCollection(entries.ToDictionary(x => x.Key, x => x.Value)).Build();
    [Fact]
    public async Task ResendUsesHttpsAndValidatesTheAcceptedMessageId()
    {
        using var client = new HttpClient(new Handler(async request => {
            Assert.Equal("https://api.resend.com/emails",request.RequestUri!.ToString());
            Assert.Equal("Bearer",request.Headers.Authorization!.Scheme);
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            Assert.Equal("sender@example.test",json.RootElement.GetProperty("from").GetString());
            Assert.Equal("123456",json.RootElement.GetProperty("text").GetString());
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"id\":\"11111111-1111-4111-8111-111111111111\"}",Encoding.UTF8,"application/json") };
        }));
        var sender = new AccountEmailSender(client,Configuration(("Email:Provider","Resend"),("Email:From","sender@example.test"),("Email:ResendApiKey","test-key")));
        await sender.SendAsync("buyer@example.test","Code","123456",default);
    }
    [Theory]
    [InlineData(401,"{\"message\":\"secret-provider-detail\"}")]
    [InlineData(200,"{}")]
    [InlineData(200,"[]")]
    [InlineData(200,"not-json")]
    public async Task ProviderFailureNeverClaimsMailWasSentOrExposesProviderResponse(int status,string body)
    {
        using var client = new HttpClient(new Handler(_ => Task.FromResult(new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(body) })));
        var sender = new AccountEmailSender(client,Configuration(("Email:Provider","Resend"),("Email:From","sender@example.test"),("Email:ResendApiKey","test-key")));
        var error = await Assert.ThrowsAsync<BusinessException>(() => sender.SendAsync("buyer@example.test","Code","123456",default));
        Assert.Equal(503,error.StatusCode); Assert.DoesNotContain("secret-provider-detail",error.Message);
    }
    [Theory]
    [InlineData("Resend")]
    [InlineData("Smtp")]
    [InlineData("Unknown")]
    public void MissingConfigurationIsUnavailable(string provider)
    {
        using var client = new HttpClient();
        var sender = new AccountEmailSender(client,Configuration(("Email:Provider",provider)));
        Assert.Equal(503,Assert.Throws<BusinessException>(() => sender.RequireConfiguration()).StatusCode);
    }
}
