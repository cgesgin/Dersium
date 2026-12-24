using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.HttpsPolicy;
using Microsoft.Extensions.Options;
using SchoolPlatform.Infrastructure.Security;
using SchoolPlatform.Infrastructure.Web;
using IPNetwork = System.Net.IPNetwork;

namespace SchoolPlatform.Infrastructure.Hosting;

/// <summary>
/// The proxies in front of the application, bound from the "ReverseProxy" section. X-Forwarded-For and
/// X-Forwarded-Proto are believed only from these; without any, the headers are ignored. X-Forwarded-Host
/// is never used: the proxy has to pass the original Host header.
/// </summary>
public sealed class ReverseProxyOptions
{
    public const string SectionName = "ReverseProxy";

    /// <summary>IP addresses.</summary>
    public IList<string> KnownProxies { get; } = [];

    /// <summary>Networks in CIDR notation (10.0.0.0/8), for proxies without a fixed address.</summary>
    public IList<string> KnownNetworks { get; } = [];

    /// <summary>Number of proxies in a row (2 with a CDN in front of the proxy).</summary>
    public int ForwardLimit { get; set; } = 1;
}

internal static class ReverseProxyExtensions
{
    public static IServiceCollection AddReverseProxySupport(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<ReverseProxyOptions>()
            .Bind(configuration.GetSection(ReverseProxyOptions.SectionName))
            .Validate(o => o.KnownProxies.All(p => IPAddress.TryParse(p, out _)), "ReverseProxy:KnownProxies must contain IP addresses.")
            .Validate(o => o.KnownNetworks.All(n => IPNetwork.TryParse(n, out _)), "ReverseProxy:KnownNetworks must contain networks such as 10.0.0.0/8.")
            .Validate(o => o.ForwardLimit > 0, "ReverseProxy:ForwardLimit must be at least 1.")
            .ValidateOnStart();

        services.AddOptions<ForwardedHeadersOptions>().Configure<IOptions<ReverseProxyOptions>>((options, proxy) =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = proxy.Value.ForwardLimit;
            options.KnownProxies.Clear();
            options.KnownIPNetworks.Clear();
            foreach (var address in proxy.Value.KnownProxies)
            {
                options.KnownProxies.Add(IPAddress.Parse(address));
            }

            foreach (var network in proxy.Value.KnownNetworks)
            {
                options.KnownIPNetworks.Add(IPNetwork.Parse(network));
            }
        });

        // Behind a proxy the application listens on http only and cannot know the public https port by itself.
        services.AddOptions<HttpsRedirectionOptions>().Configure<IOptions<AppOptions>, IOptions<SecurityOptions>>((options, app, security) =>
        {
            if (security.Value.RequireSecureCookies
                && Uri.TryCreate(app.Value.PublicBaseUrl, UriKind.Absolute, out var address)
                && address.Scheme == Uri.UriSchemeHttps)
            {
                options.HttpsPort = address.Port;
            }
        });
        return services;
    }

    /// <summary>Must run first: everything after it relies on the client address and scheme.</summary>
    public static IApplicationBuilder UseReverseProxySupport(this IApplicationBuilder app)
    {
        var proxy = app.ApplicationServices.GetRequiredService<IOptions<ReverseProxyOptions>>().Value;
        // With both lists empty the middleware would believe everyone.
        return proxy.KnownProxies.Count + proxy.KnownNetworks.Count > 0 ? app.UseForwardedHeaders() : app;
    }
}
