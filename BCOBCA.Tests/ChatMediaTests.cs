using System.Net;
using System.Text;
using BCOBCA.API.Services;
using BCOBCA.BLL.Common;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace BCOBCA.Tests;

public sealed class ChatMediaTests
{
    private sealed class Provider : HttpMessageHandler
    {
        public int Calls;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            var fields = (MultipartFormDataContent)request.Content!;
            var values = new Dictionary<string, string>();
            foreach (var field in fields) if (field.Headers.ContentDisposition?.Name?.Trim('"') is string key && key != "file") values[key] = await field.ReadAsStringAsync(ct);
            Assert.Equal("authenticated", values["type"]);
            Assert.Equal("Basic", request.Headers.Authorization!.Scheme);
            return new(HttpStatusCode.OK) { Content = new StringContent(System.Text.Json.JsonSerializer.Serialize(new { public_id = values["public_id"], format = "png", resource_type = "image", type = "authenticated", width = 2, height = 3, bytes = 32 }), Encoding.UTF8, "application/json") };
        }
    }
    private static IConfiguration Settings() => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
        ["Cloudinary:CloudName"] = "chat-test", ["Cloudinary:ApiKey"] = "test-key", ["Cloudinary:ApiSecret"] = "test-secret",
        ["Jwt:SigningKey"] = new string('x', 64)
    }).Build();
    [Fact]
    public async Task AuthenticatedUploadProducesBoundTokenAndTemporaryDisplayUrl()
    {
        using var provider = new Provider(); using var http = new HttpClient(provider);
        var service = new CloudinaryChatMedia(http, Settings());
        var actor = Guid.NewGuid(); var conversation = Guid.NewGuid(); var client = Guid.NewGuid();
        var bytes = new byte[32]; new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }.CopyTo(bytes, 0);
        var file = new FormFile(new MemoryStream(bytes), 0, bytes.Length, "file", "sample.png") { Headers = new HeaderDictionary(), ContentType = "image/png" };
        var upload = await service.UploadAsync(actor, conversation, client, file, default);
        var attachment = service.Verify(upload.Token, actor, conversation, client);
        Assert.Equal(2, attachment.Width); Assert.Equal(3, attachment.Height); Assert.Equal("image", attachment.Type);
        var display = service.Display(attachment);
        Assert.StartsWith("https://api.cloudinary.com/v1_1/chat-test/image/download?", display.Url);
        Assert.Contains("type=authenticated", display.Url); Assert.Contains("expires_at=", display.Url); Assert.DoesNotContain("test-secret", display.Url);
        Assert.Throws<BusinessException>(() => service.Verify(upload.Token, Guid.NewGuid(), conversation, client));
        Assert.Throws<BusinessException>(() => service.Verify(upload.Token, actor, Guid.NewGuid(), client));
        Assert.Throws<BusinessException>(() => service.Verify(upload.Token, actor, conversation, Guid.NewGuid()));
        Assert.Throws<BusinessException>(() => service.Verify("x" + upload.Token, actor, conversation, client));
        Assert.Equal(1, provider.Calls);
    }
    [Fact]
    public async Task InvalidMediaIsRejectedBeforeProviderIsCalled()
    {
        using var provider = new Provider(); using var http = new HttpClient(provider);
        var service = new CloudinaryChatMedia(http, Settings());
        var file = new FormFile(new MemoryStream("not-an-image"u8.ToArray()), 0, 12, "file", "bad.png") { Headers = new HeaderDictionary(), ContentType = "image/png" };
        await Assert.ThrowsAsync<BusinessException>(() => service.UploadAsync(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), file, default));
        Assert.Equal(0, provider.Calls);
    }
}
