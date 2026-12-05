using System.Net;
using BCOBCA.API.Extensions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace BCOBCA.Tests;

public sealed class RegistrationProxyTests
{
    [Theory]
    [InlineData("192.0.2.20", "192.0.2.20")]
    [InlineData("192.0.2.10", "203.0.113.9")]
    public async Task OnlyExplicitTrustedPeerCanForwardClientAddress(string peer, string expected)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["Hosting:TrustedProxies:0"] = "192.0.2.10" }).Build();
        var options = TrustedProxyForwarding.Options(config)!;
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(peer);
        context.Request.Headers["X-Forwarded-For"] = "198.51.100.8, 203.0.113.9";
        var middleware = new ForwardedHeadersMiddleware(_ => Task.CompletedTask, NullLoggerFactory.Instance, Options.Create(options));
        await middleware.Invoke(context);
        Assert.Equal(expected, context.Connection.RemoteIpAddress!.ToString());
    }

    [Fact]
    public void NoProxyTrustIsEnabledByDefault()
        => Assert.Null(TrustedProxyForwarding.Options(new ConfigurationBuilder().Build()));

    [Theory]
    [InlineData("0.0.0.0")]
    [InlineData("::")]
    [InlineData("*")]
    [InlineData("192.0.2.0/24")]
    public void WildcardAndNetworkTrustCannotBeConfigured(string proxy)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["Hosting:TrustedProxies:0"] = proxy }).Build();
        Assert.Throws<InvalidOperationException>(() => TrustedProxyForwarding.Options(config));
    }
}
