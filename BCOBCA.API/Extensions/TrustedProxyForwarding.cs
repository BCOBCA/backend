using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace BCOBCA.API.Extensions;

public static class TrustedProxyForwarding
{
    public static ForwardedHeadersOptions? Options(IConfiguration configuration)
    {
        var proxies = configuration.GetSection("Hosting:TrustedProxies").Get<string[]>() ?? [];
        if (proxies.Length == 0) return null;
        if (proxies.Length > 32) throw new InvalidOperationException("Configure at most 32 Hosting:TrustedProxies addresses.");

        var options = new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
            ForwardLimit = 1
        };
        options.KnownProxies.Clear();
        options.KnownIPNetworks.Clear();
        foreach (var value in proxies)
        {
            if (!IPAddress.TryParse(value, out var proxy) || proxy.Equals(IPAddress.Any) || proxy.Equals(IPAddress.IPv6Any))
                throw new InvalidOperationException("Hosting:TrustedProxies must contain explicit proxy IP addresses.");
            options.KnownProxies.Add(proxy);
        }
        return options;
    }
}
