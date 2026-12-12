using System.Net;
using System.Text;
using System.Text.Json;
using BCOBCA.API.Services;
using BCOBCA.BLL.Common;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace BCOBCA.Tests;

public sealed class AfterSalesMediaTests
{
    private static readonly byte[] Mp4 = [0,0,0,24,102,116,121,112,105,115,111,109];
    private static readonly byte[] Webm = [0x1A,0x45,0xDF,0xA3,0,0,0,0];
    private static IConfiguration Config => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> { ["Cloudinary:CloudName"] = "fixture",["Cloudinary:ApiKey"] = "test",["Cloudinary:ApiSecret"] = "test" }).Build();
    private static FormFile File(byte[] bytes,string mime,long? length=null) => new(new MemoryStream(bytes),0,length??bytes.Length,"file","private-proof") { Headers = new HeaderDictionary(),ContentType = mime };

    [Theory]
    [InlineData("video/mp4")]
    [InlineData("video/webm")]
    public async Task EvidenceVideoUsesVideoStorageAndVerifiedHttpsResult(string mime)
    {
        var format = mime.Split('/')[1];
        using var handler = new VideoHandler(format);
        using var http = new HttpClient(handler);
        var result = await new CloudinaryImageService(http,Config).UploadAfterSalesEvidenceAsync(File(format == "mp4" ? Mp4 : Webm,mime),default);
        Assert.StartsWith("https://res.cloudinary.com/fixture/video/upload/",result.Url);
        Assert.DoesNotContain("private-proof",result.Url);
        Assert.Equal(1,handler.Calls);
    }

    [Theory]
    [InlineData("empty")]
    [InlineData("oversized")]
    [InlineData("wrong-signature")]
    [InlineData("wrong-mime")]
    public async Task InvalidEvidenceIsRejectedBeforeAnyUpload(string scenario)
    {
        using var handler = new VideoHandler("mp4"); using var http = new HttpClient(handler);
        var file = scenario switch
        {
            "empty" => File([],"video/mp4"),
            "oversized" => File(Mp4,"video/mp4",25 * 1024 * 1024 + 1),
            "wrong-signature" => File(Encoding.UTF8.GetBytes("not a movie"),"video/mp4"),
            _ => File(Mp4,"text/html")
        };
        await Assert.ThrowsAsync<BusinessException>(() => new CloudinaryImageService(http,Config).UploadAfterSalesEvidenceAsync(file,default));
        Assert.Equal(0,handler.Calls);
    }

    [Fact]
    public async Task ProviderCannotChangeEvidenceIntoUnsupportedVideoFormat()
    {
        using var handler = new VideoHandler("mov"); using var http = new HttpClient(handler);
        var error = await Assert.ThrowsAsync<BusinessException>(() => new CloudinaryImageService(http,Config).UploadAfterSalesEvidenceAsync(File(Mp4,"video/mp4"),default));
        Assert.Equal(502,error.StatusCode);
    }

    private sealed class VideoHandler(string format) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            Calls++; Assert.Equal("https://api.cloudinary.com/v1_1/fixture/video/upload",request.RequestUri!.ToString());
            var parts = Assert.IsType<MultipartFormDataContent>(request.Content).ToDictionary(p => p.Headers.ContentDisposition!.Name!.Trim('"'));
            var id = await parts["public_id"].ReadAsStringAsync(ct);
            return new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(new { public_id = id,resource_type = "video",format,secure_url = $"https://res.cloudinary.com/fixture/video/upload/v1/{id}.{format}" })) };
        }
    }
}
