using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using SchoolPlatform.Tests.Infrastructure;

namespace SchoolPlatform.Tests.Deployment;

/// <summary>HTTPS is terminated by a proxy: only the configured proxy may say who the client is.</summary>
public sealed class ReverseProxyTests(PlatformApiFactory factory)
{
    private const string Proxy = "10.0.0.5";

    [Fact]
    public async Task Https_at_the_known_proxy_is_not_redirected()
    {
        using var app = Behind(Proxy, ("ReverseProxy:KnownProxies:0", Proxy));
        using var response = await GetAsync(app, "/login", "https");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Proxy_can_be_given_as_a_network()
    {
        using var app = Behind(Proxy, ("ReverseProxy:KnownNetworks:0", "10.0.0.0/8"));
        using var response = await GetAsync(app, "/login", "https");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Http_is_redirected_to_the_public_https_address()
    {
        using var app = Behind(Proxy, ("ReverseProxy:KnownProxies:0", Proxy));
        using var response = await GetAsync(app, "/login", "http");
        Assert.Equal(HttpStatusCode.TemporaryRedirect, response.StatusCode);
        Assert.Equal("https://localhost/login", response.Headers.Location!.ToString());
    }

    [Theory]
    [InlineData("203.0.113.9", Proxy)] // not the configured proxy
    [InlineData(Proxy, null)]          // none configured
    public async Task Headers_from_anyone_else_are_ignored(string sender, string? knownProxy)
    {
        using var app = knownProxy is null ? Behind(sender) : Behind(sender, ("ReverseProxy:KnownProxies:0", knownProxy));
        using var response = await GetAsync(app, "/login", "https");
        Assert.Equal(HttpStatusCode.TemporaryRedirect, response.StatusCode);
    }

    [Fact]
    public async Task Rate_limit_counts_the_real_client_not_the_proxy()
    {
        using var app = Behind(Proxy, ("ReverseProxy:KnownProxies:0", Proxy), ("Security:PublicFormRateLimitPermits", "1"));

        Assert.NotEqual(HttpStatusCode.TooManyRequests, await PostAsync(app, "198.51.100.1"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await PostAsync(app, "198.51.100.1"));
        Assert.NotEqual(HttpStatusCode.TooManyRequests, await PostAsync(app, "198.51.100.2"));
        // A client cannot pick a new identity: only the address added by the proxy (the last one) counts.
        Assert.Equal(HttpStatusCode.TooManyRequests, await PostAsync(app, "192.0.2.77, 198.51.100.1"));
    }

    [Fact]
    public async Task Health_probe_over_plain_http_is_answered()
    {
        using var app = Behind(Proxy, ("ReverseProxy:KnownProxies:0", Proxy));
        using var response = await GetAsync(app, "/health/live", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<HttpResponseMessage> GetAsync(WebApplicationFactory<Program> app, string path, string? forwardedProto)
    {
        using var client = Client(app);
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (forwardedProto is not null)
        {
            request.Headers.Add("X-Forwarded-Proto", forwardedProto);
            request.Headers.Add("X-Forwarded-For", "198.51.100.1");
        }

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private static async Task<HttpStatusCode> PostAsync(WebApplicationFactory<Program> app, string forwardedFor)
    {
        using var client = Client(app);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/applications/validate");
        request.Headers.Add("X-Forwarded-Proto", "https");
        request.Headers.Add("X-Forwarded-For", forwardedFor);
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        return response.StatusCode;
    }

    private static HttpClient Client(WebApplicationFactory<Program> app) =>
        app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri("http://localhost") });

    private WebApplicationFactory<Program> Behind(string sender, params (string Key, string Value)[] settings) =>
        factory.WithWebHostBuilder(builder =>
        {
            foreach (var (key, value) in settings)
            {
                builder.UseSetting(key, value);
            }

            builder.ConfigureTestServices(services => services.AddSingleton<IStartupFilter>(new SenderAddress(IPAddress.Parse(sender))));
        });

    /// <summary>The in-memory server has no connection address; this sets the one the request "came from".</summary>
    private sealed class SenderAddress(IPAddress address) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, proceed) =>
            {
                context.Connection.RemoteIpAddress = address;
                return proceed(context);
            });
            next(app);
        };
    }
}
