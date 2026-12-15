using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.Services;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace BCOBCA.Tests;

public sealed class GmailEmailSenderTests
{
    private sealed class Handler(Func<HttpRequestMessage,CancellationToken,Task<HttpResponseMessage>> send) : HttpMessageHandler
    { protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct) => send(request,ct); }
    private static IConfiguration Settings(string? missing = null) => new ConfigurationBuilder().AddInMemoryCollection(
        new Dictionary<string,string?> {
            ["Email:Provider"]="Gmail", ["Email:From"]="Báo chí BCA <sender@example.test>",
            ["Email:Gmail:ClientId"]="test-client", ["Email:Gmail:ClientSecret"]="test-client-secret", ["Email:Gmail:RefreshToken"]="test-refresh"
        }.Where(x=>x.Key!=missing)).Build();
    private static HttpResponseMessage Reply(string json,HttpStatusCode status=HttpStatusCode.OK) => new(status) { Content=new StringContent(json,Encoding.UTF8,"application/json") };

    [Fact]
    public async Task RefreshesCredentialsThenSendsUtf8MimeToGmailOverHttps()
    {
        var calls=0; const string subject="BCOBCA — Mã xác minh đặt lại mật khẩu";
        using var client=new HttpClient(new Handler(async (request,_)=> {
            calls++;
            if(calls==1) {
                Assert.Equal("https://oauth2.googleapis.com/token",request.RequestUri!.ToString());
                Assert.Null(request.Headers.Authorization);
                Assert.Equal("application/x-www-form-urlencoded",request.Content!.Headers.ContentType!.MediaType);
                var form=await request.Content.ReadAsStringAsync();
                Assert.Contains("grant_type=refresh_token",form); Assert.Contains("client_id=test-client",form);
                Assert.Contains("client_secret=test-client-secret",form); Assert.Contains("refresh_token=test-refresh",form);
                return Reply("{\"access_token\":\"test-access-token\",\"token_type\":\"Bearer\"}");
            }
            Assert.Equal("https://gmail.googleapis.com/gmail/v1/users/me/messages/send",request.RequestUri!.ToString());
            Assert.Equal("Bearer",request.Headers.Authorization!.Scheme); Assert.Equal("test-access-token",request.Headers.Authorization.Parameter);
            using var json=JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            var raw=json.RootElement.GetProperty("raw").GetString()!; Assert.DoesNotContain("=",raw);
            var encoded=raw.Replace('-','+').Replace('_','/'); encoded=encoded.PadRight((encoded.Length+3)/4*4,'=');
            var mime=Encoding.UTF8.GetString(Convert.FromBase64String(encoded));
            Assert.Contains("To: buyer@example.test\r\n",mime); Assert.Contains("<sender@example.test>",mime);
            var header=mime.Split("Subject: ",2)[1].Split("\r\nMIME-Version:",2)[0];
            var words=Regex.Matches(header,@"=\?UTF-8\?B\?([^?]+)\?=");
            Assert.Equal(subject,string.Concat(words.Select(word=>Encoding.UTF8.GetString(Convert.FromBase64String(word.Groups[1].Value)))));
            Assert.All(words,word=>Assert.InRange(word.Length,1,75));
            Assert.Contains("Content-Type: text/plain; charset=utf-8\r\n",mime);
            Assert.Equal("Mã của bạn: 123456",Encoding.UTF8.GetString(Convert.FromBase64String(mime.Split("\r\n\r\n",2)[1])));
            Assert.DoesNotContain("test-client-secret",mime); Assert.DoesNotContain("test-refresh",mime);
            return Reply("{\"id\":\"18f123abc\",\"threadId\":\"18f123abc\"}");
        }));
        await new AccountEmailSender(client,Settings()).SendAsync("buyer@example.test",subject,"Mã của bạn: 123456",default);
        Assert.Equal(2,calls);
    }

    [Theory]
    [InlineData("Email:Gmail:ClientId")]
    [InlineData("Email:Gmail:ClientSecret")]
    [InlineData("Email:Gmail:RefreshToken")]
    [InlineData("Email:From")]
    public void MissingGmailSettingsAreUnavailable(string missing)
    {
        using var client=new HttpClient();
        Assert.Equal(503,Assert.Throws<BusinessException>(()=>new AccountEmailSender(client,Settings(missing)).RequireConfiguration()).StatusCode);
    }

    [Theory]
    [InlineData(400,"{\"error\":\"invalid_grant\",\"detail\":\"test-client-secret\"}")]
    [InlineData(200,"{}")]
    [InlineData(200,"{\"access_token\":\"test\",\"token_type\":\"Basic\"}")]
    [InlineData(200,"{\"access_token\":\"bad\\r\\ntoken\",\"token_type\":\"Bearer\"}")]
    [InlineData(200,"not-json")]
    [InlineData(200,"[]")]
    public async Task InvalidOAuthResponseNeverSendsMailOrLeaksSecrets(int status,string body)
    {
        var calls=0;
        using var client=new HttpClient(new Handler((_,_)=> { calls++;return Task.FromResult(Reply(body,(HttpStatusCode)status)); }));
        var error=await Assert.ThrowsAsync<BusinessException>(()=>new AccountEmailSender(client,Settings()).SendAsync("buyer@example.test","Code","123456",default));
        Assert.Equal(503,error.StatusCode); Assert.Equal(1,calls);
        Assert.DoesNotContain("test-client-secret",error.Message); Assert.DoesNotContain("invalid_grant",error.Message);
    }

    [Theory]
    [InlineData(403,"{\"error\":\"test-refresh\"}")]
    [InlineData(200,"{}")]
    [InlineData(200,"[]")]
    [InlineData(200,"{\"id\":\"\"}")]
    [InlineData(200,"not-json")]
    public async Task RejectedOrMalformedSendNeverClaimsSuccess(int status,string body)
    {
        var calls=0;
        using var client=new HttpClient(new Handler((_,_)=>Task.FromResult(++calls==1?Reply("{\"access_token\":\"test-access\",\"token_type\":\"Bearer\"}"):Reply(body,(HttpStatusCode)status))));
        var error=await Assert.ThrowsAsync<BusinessException>(()=>new AccountEmailSender(client,Settings()).SendAsync("buyer@example.test","Code","123456",default));
        Assert.Equal(503,error.StatusCode); Assert.Equal(2,calls); Assert.DoesNotContain("test-refresh",error.Message);
    }

    [Theory]
    [InlineData("buyer@example.test\r\nBcc: attacker@example.test","Code")]
    [InlineData("buyer@example.test","Code\r\nBcc: attacker@example.test")]
    public async Task RejectsHeaderInjectionBeforeAnyGoogleRequest(string recipient,string subject)
    {
        var calls=0;
        using var client=new HttpClient(new Handler((_,_)=> { calls++;return Task.FromResult(Reply("{}")); }));
        await Assert.ThrowsAsync<BusinessException>(()=>new AccountEmailSender(client,Settings()).SendAsync(recipient,subject,"123456",default));
        Assert.Equal(0,calls);
    }

    [Fact]
    public async Task CallerCancellationStopsTheGoogleRequestWithoutRetry()
    {
        using var cancellation=new CancellationTokenSource(); var calls=0;
        using var client=new HttpClient(new Handler((_,ct)=> { calls++;cancellation.Cancel();ct.ThrowIfCancellationRequested();return Task.FromResult(Reply("{}")); }));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>new AccountEmailSender(client,Settings()).SendAsync("buyer@example.test","Code","123456",cancellation.Token));
        Assert.Equal(1,calls);
    }
}
