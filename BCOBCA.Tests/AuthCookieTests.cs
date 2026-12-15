using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using BCOBCA.API.Controllers;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Interfaces;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace BCOBCA.Tests;

public sealed class AuthCookieTests
{
    [Fact]
    public async Task BuyerSellerAndAdminCookiesDoNotOverwriteOrRefreshEachOthersSessions()
    {
        var origins = new[] { "https://baochibca.ankt.vn", "https://seller.baochibca.ankt.vn", "https://admin.baochibca.ankt.vn" };
        var issued = new List<string>();
        foreach (var origin in origins)
        {
            var (controller, _) = Create(); controller.Request.Headers.Origin = origin;
            await controller.Login(new("user", "password"), default);
            issued.Add(controller.Response.Headers.SetCookie.Last(h => h!.Contains("issued-refresh"))!.Split(';')[0].Split('=')[0]);
        }
        Assert.Equal(3, issued.Distinct().Count());
        var jar = string.Join("; ", issued.Select((name, index) => $"{name}=token-{index}"));
        for (var i = 0; i < origins.Length; i++)
        {
            var (controller, auth) = Create(); controller.Request.Headers.Origin = origins[i]; controller.Request.Headers.Cookie = jar;
            await controller.Refresh(new("ignored"), default);
            Assert.Equal($"token-{i}", auth.LastRefresh);
            Assert.All(controller.Response.Headers.SetCookie, h => Assert.StartsWith(issued[i] + "=", h));
            var (logout, logoutAuth) = Create(); logout.Request.Headers.Origin = origins[i]; logout.Request.Headers.Cookie = jar;
            await logout.Logout(new("ignored"), default);
            Assert.Equal($"token-{i}", logoutAuth.LastLogout);
            Assert.All(logout.Response.Headers.SetCookie, h => Assert.StartsWith(issued[i] + "=", h));
            Assert.All(logout.Response.Headers.SetCookie, h => Assert.Contains("max-age=0", h));
        }
    }

    [Fact]
    public async Task BrowserDoesNotAdoptTheLegacyCookieOrAnotherApplicationsCookie()
    {
        var (buyer, _) = Create(); buyer.Request.Headers.Origin = "https://baochibca.ankt.vn";
        await buyer.Login(new("user", "password"), default);
        var buyerCookie = buyer.Response.Headers.SetCookie.Last(h => h!.Contains("issued-refresh"))!.Split(';')[0];
        var (seller, auth) = Create(); seller.Request.Headers.Origin = "https://seller.baochibca.ankt.vn";
        seller.Request.Headers.Cookie = $"{buyerCookie}; bcobca_refresh=legacy-session";
        var reply = Assert.IsType<OkObjectResult>(await seller.Restore(new(null), default));
        Assert.Equal(0, auth.Calls);
        Assert.Contains("\"data\":null", JsonSerializer.Serialize(reply.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GoogleLoginUsesTheExistingWebCookieAndNativeRefreshRules(bool native)
    {
        var (controller, _) = Create();
        if (native) controller.Request.Headers["X-Client-Platform"] = "native";
        var response = Assert.IsType<OkObjectResult>(await controller.GoogleLogin(new("synthetic-token"), default));
        var body = JsonSerializer.Serialize(response.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        if (native) { Assert.Contains("issued-refresh", body); Assert.Empty(controller.Response.Headers.SetCookie.ToArray()); }
        else { Assert.Contains("httponly", Cookie(controller)); Assert.DoesNotContain("issued-refresh", body); }
    }

    [Fact]
    public async Task GoogleLinkStepDoesNotSetSessionCookies()
    {
        var (controller, auth) = Create(); auth.GoogleRequiresPassword = true;
        var response = Assert.IsType<OkObjectResult>(await controller.GoogleLogin(new("synthetic-token"), default));
        Assert.Contains("requiresPassword", JsonSerializer.Serialize(response.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        Assert.Empty(controller.Response.Headers.SetCookie.ToArray());
    }

    [Fact]
    public async Task GoogleLoginRejectsUntrustedOriginsBeforeCallingAuthentication()
    {
        var (controller, auth) = Create(); controller.Request.Headers.Origin = "https://untrusted.example";
        var error = await Assert.ThrowsAsync<BusinessException>(() => controller.GoogleLogin(new("synthetic-token"), default));
        Assert.Equal(403, error.StatusCode); Assert.Equal(0, auth.Calls);
    }
    [Fact]
    public async Task HostedLoginSetsPersistentCrossSiteCookieWithoutExposingRefreshTokenToJavaScript()
    {
        var (controller, _) = Create();
        var response = Assert.IsType<OkObjectResult>(await controller.Login(new("user", "password"), default));
        var cookie = Cookie(controller);
        Assert.Contains("httponly", cookie);
        Assert.Contains("secure", cookie);
        Assert.Contains("samesite=none", cookie);
        Assert.Contains("partitioned", cookie);
        Assert.Contains("path=/api/auth", cookie);
        Assert.Contains("max-age=2592000", cookie);
        var body = JsonSerializer.Serialize(response.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Contains("\"refreshToken\":null", body);
        Assert.DoesNotContain("issued-refresh", body);
    }

    [Fact]
    public async Task PlainHttpDevelopmentUsesAUsableSameSiteCookie()
    {
        var (controller, _) = Create(development: true);
        controller.Request.Scheme = "http";
        await controller.Login(new("user", "password"), default);
        var cookie = Cookie(controller);
        Assert.Contains("samesite=lax", cookie);
        Assert.DoesNotContain("; secure", cookie);
        Assert.DoesNotContain("partitioned", cookie);
        Assert.Contains("httponly", cookie);
    }

    [Fact]
    public async Task RefreshReadsTheHttpOnlyCookieRatherThanBrowserSuppliedBodyCredentials()
    {
        var (controller, service) = Create();
        controller.Request.Headers.Cookie = BrowserCookie(controller, "browser-cookie");
        await controller.Refresh(new("body-must-be-ignored"), default);
        Assert.Equal("browser-cookie", service.LastRefresh);
        Assert.Contains("samesite=none", Cookie(controller));
    }

    [Fact]
    public async Task ReloadRecoversTheUserAndRotatesTheCookie()
    {
        var (controller, service) = Create();
        controller.Request.Headers.Cookie = BrowserCookie(controller, "browser-cookie");
        var response = Assert.IsType<OkObjectResult>(await controller.Restore(new(null), default));
        Assert.Equal("browser-cookie", service.LastRefresh);
        Assert.Contains("partitioned", Cookie(controller));
        var body = JsonSerializer.Serialize(response.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Contains("access-token", body);
        Assert.Contains("\"refreshToken\":null", body);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LogoutAndExpiredSessionDeleteTheSamePartitionedCookie(bool rejected)
    {
        var (controller, service) = Create();
        controller.Request.Headers.Cookie = BrowserCookie(controller, "browser-cookie");
        if (rejected) { service.RejectRefresh = true; await controller.Restore(new(null), default); }
        else await controller.Logout(new(null), default);
        var cookie = Cookie(controller);
        Assert.Contains("expires=thu, 01 jan 1970", cookie);
        Assert.Contains("samesite=none", cookie);
        Assert.Contains("partitioned", cookie);
        Assert.Contains("secure", cookie);
        Assert.Contains("path=/api/auth", cookie);
    }

    [Theory]
    [InlineData("login")]
    [InlineData("refresh")]
    [InlineData("session")]
    [InlineData("logout")]
    public async Task CrossSiteSessionEndpointsRejectUnapprovedOriginsBeforeCallingAuth(string action)
    {
        var (controller, service) = Create();
        controller.Request.Headers.Origin = "https://unapproved.example.test";
        var error = await Assert.ThrowsAsync<BusinessException>(() => action switch
        {
            "login" => controller.Login(new("user", "password"), default),
            "refresh" => controller.Refresh(new(null), default),
            "session" => controller.Restore(new(null), default),
            _ => controller.Logout(new(null), default),
        });
        Assert.Equal(403, error.StatusCode);
        Assert.Equal(0, service.Calls);
        Assert.Equal(0, controller.Response.Headers.SetCookie.Count);
    }

    [Fact]
    public async Task NativeRefreshKeepsSecureStoreBodyTransportAndDoesNotSetBrowserCookie()
    {
        var (controller, service) = Create();
        controller.Request.Headers["X-Client-Platform"] = "native";
        controller.Request.Headers.Cookie = "bcobca_refresh=browser-cookie";
        var response = Assert.IsType<OkObjectResult>(await controller.Refresh(new("native-token"), default));
        Assert.Equal("native-token", service.LastRefresh);
        Assert.Equal(0, controller.Response.Headers.SetCookie.Count);
        Assert.Contains("issued-refresh", JsonSerializer.Serialize(response.Value));
    }

    private static string Cookie(AuthController controller) => controller.Response.Headers.SetCookie.ToString().ToLowerInvariant();
    private static string BrowserCookie(AuthController controller, string value) => "bcobca_refresh_" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(controller.Request.Headers.Origin.ToString())))[..24].ToLowerInvariant() + "=" + value;

    private static (AuthController, StubAuth) Create(bool development = false)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:RefreshTokenDays"] = "30", ["Cors:Origins:0"] = "http://localhost:8082",
            ["Cors:Origins:1"] = "https://baochibca.ankt.vn", ["Cors:Origins:2"] = "https://seller.baochibca.ankt.vn", ["Cors:Origins:3"] = "https://admin.baochibca.ankt.vn",
        }).Build();
        var context = new DefaultHttpContext();
        context.Request.Scheme = "https"; context.Request.Host = new HostString("api.example.test");
        context.Request.Headers.Origin = "http://localhost:8082";
        var service = new StubAuth();
        var environment = new StubEnvironment { EnvironmentName = development ? Environments.Development : Environments.Production };
        return (new AuthController(service, environment, config) { ControllerContext = new ControllerContext { HttpContext = context } }, service);
    }

    private sealed class StubEnvironment : IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Production;
        public string ApplicationName { get; set; } = "Tests";
        public string WebRootPath { get; set; } = "";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class StubAuth : IAuthService
    {
        public bool GoogleRequiresPassword { get; set; }
        public Task<GoogleLoginResult> GoogleLoginAsync(GoogleLoginRequest input, CancellationToken ct) { Calls++; return Task.FromResult(new GoogleLoginResult(GoogleRequiresPassword, GoogleRequiresPassword ? null : Result)); }
        public int Calls { get; private set; }
        public string? LastRefresh { get; private set; }
        public string? LastLogout { get; private set; }
        public bool RejectRefresh { get; set; }
        private static AuthResult Result => new("access-token", "issued-refresh", DateTimeOffset.UtcNow.AddMinutes(15),
            new ProfileDto(Guid.NewGuid(), Guid.NewGuid(), "test@example.test", "", "Test", "", "CODE", ["Customer"]));
        public Task<AuthResult> LoginAsync(LoginRequest input, CancellationToken ct) { Calls++; return Task.FromResult(Result); }
        public Task<AuthResult> RefreshAsync(string token, CancellationToken ct)
        {
            Calls++; LastRefresh = token;
            if (RejectRefresh) throw new BusinessException("Expired", 401);
            return Task.FromResult(Result);
        }
        public Task LogoutAsync(string token, CancellationToken ct) { Calls++; LastLogout = token; return Task.CompletedTask; }
        public Task<RegistrationResult> RegisterAsync(RegisterRequest input, CancellationToken ct) => throw new NotSupportedException();
        public Task<RegistrationResult> RegisterSellerAsync(RegisterRequest input, CancellationToken ct) => throw new NotSupportedException();
        public Task<ProfileDto> GetProfileAsync(Guid accountId, CancellationToken ct) => throw new NotSupportedException();
        public Task<ProfileDto> UpdateProfileAsync(Guid accountId, UpdateProfileRequest input, CancellationToken ct) => throw new NotSupportedException();
        public Task<Guid> GetUserIdAsync(Guid accountId, CancellationToken ct) => throw new NotSupportedException();
    }
}
