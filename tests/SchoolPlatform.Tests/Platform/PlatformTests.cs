using System.Net;
using SchoolPlatform.Infrastructure.Security;
using SchoolPlatform.Tests.Infrastructure;

namespace SchoolPlatform.Tests.Platform;

/// <summary>Phase 0 functionality that must keep working, plus cross-cutting security helpers.</summary>
public sealed class PlatformTests(PlatformApiFactory factory)
{
    [Fact]
    public async Task Liveness_endpoint_is_healthy()
    {
        using var browser = factory.CreateBrowser();
        using var response = await browser.GetAsync("/health/live");
        var json = await HttpAssert.JsonAsync(response, HttpStatusCode.OK);
        Assert.Equal("Healthy", json.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Readiness_endpoint_reports_database_healthy()
    {
        using var browser = factory.CreateBrowser();
        using var response = await browser.GetAsync("/health/ready");
        var json = await HttpAssert.JsonAsync(response, HttpStatusCode.OK);
        Assert.Equal("Healthy", json.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Static_entry_page_and_scripts_are_served()
    {
        using var browser = factory.CreateBrowser();

        using var index = await browser.GetAsync("/");
        using var loginScript = await browser.GetAsync("/js/pages/login.js");

        Assert.Equal(HttpStatusCode.OK, index.StatusCode);
        Assert.Equal(HttpStatusCode.OK, loginScript.StatusCode);
    }

    [Fact]
    public async Task Security_headers_are_present()
    {
        using var browser = factory.CreateBrowser();

        using var response = await browser.GetAsync("/login");

        var csp = string.Join(";", response.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("script-src 'self'", csp, StringComparison.Ordinal);
        Assert.Contains("frame-ancestors 'none'", csp, StringComparison.Ordinal);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
    }

    [Theory]
    [InlineData("/", true)]
    [InlineData("/dashboard", true)]
    [InlineData("/a/b?c=d#e", true)]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("dashboard", false)]
    [InlineData("//evil.example", false)]
    [InlineData("/\\evil.example", false)]
    [InlineData("/ok\\..\\x", false)]
    [InlineData("https://evil.example", false)]
    [InlineData("/line\nbreak", false)]
    public void LocalRedirect_accepts_only_same_site_paths(string? url, bool expected)
    {
        Assert.Equal(expected, LocalRedirect.IsLocalUrl(url));
    }
}
