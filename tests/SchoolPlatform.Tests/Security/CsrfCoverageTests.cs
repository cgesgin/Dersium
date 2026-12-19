using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using SchoolPlatform.Infrastructure.Security;
using SchoolPlatform.Tests.Infrastructure;

namespace SchoolPlatform.Tests.Security;

/// <summary>Every state-changing endpoint must check the CSRF token (it is opt-in per endpoint).</summary>
public sealed class CsrfCoverageTests(PlatformApiFactory factory)
{
    private static readonly HashSet<string> UnsafeMethods = new(StringComparer.OrdinalIgnoreCase) { "POST", "PUT", "PATCH", "DELETE" };

    [Fact]
    public void Every_state_changing_endpoint_requires_the_csrf_token()
    {
        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToList();

        var unsafeEndpoints = endpoints
            .Where(e => e.Metadata.GetMetadata<IHttpMethodMetadata>() is { } methods
                && (methods.HttpMethods.Count == 0 || methods.HttpMethods.Any(UnsafeMethods.Contains)))
            .ToList();
        var unprotected = unsafeEndpoints
            .Where(e => e.Metadata.GetMetadata<CsrfProtection.ProtectedMetadata>() is null)
            .Select(e => $"{string.Join(',', e.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods)} {e.RoutePattern.RawText}")
            .ToList();

        Assert.NotEmpty(unsafeEndpoints);
        Assert.Contains(unsafeEndpoints, e => e.RoutePattern.RawText == "/api/site/contact");
        Assert.Empty(unprotected);
    }
}
