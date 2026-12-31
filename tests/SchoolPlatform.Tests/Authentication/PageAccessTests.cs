using System.Net;
using SchoolPlatform.Tests.Infrastructure;

namespace SchoolPlatform.Tests.Authentication;

public sealed class PageAccessTests(PlatformApiFactory factory)
{
    [Fact]
    public async Task Account_portal_without_authentication_redirects_to_login_with_return_url()
    {
        using var browser = factory.CreateBrowser();

        using var response = await browser.GetAsync("/hesap");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!.ToString();
        Assert.Contains("/login?returnUrl=%2Fhesap", location, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Removed_school_panel_address_leads_to_the_account_portal()
    {
        var owner = await factory.CreateUserWithIdAsync();
        await factory.CreateSchoolAsync(owner);
        using var browser = factory.CreateBrowser();
        using var login = await browser.LoginAsync(owner.UserName, PlatformApiFactory.TestPassword);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        using var response = await browser.GetAsync("/dashboard");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/hesap", response.Headers.Location!.ToString());
    }

    [Fact]
    public async Task Account_portal_with_authentication_is_served_uncached()
    {
        var owner = await factory.CreateUserWithIdAsync();
        await factory.CreateSchoolAsync(owner);
        using var browser = factory.CreateBrowser();
        using var login = await browser.LoginAsync(owner.UserName, PlatformApiFactory.TestPassword);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        using var response = await browser.GetAsync("/hesap");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.CacheControl?.NoStore, "Response must not be stored (Cache-Control: no-store)");
        Assert.Contains("account-schools.js", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Login_page_is_public()
    {
        using var browser = factory.CreateBrowser();

        using var response = await browser.GetAsync("/login");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("login-form", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Login_page_redirects_authenticated_user_only_to_local_urls()
    {
        var (userName, _) = await factory.CreateUserAsync();
        using var browser = factory.CreateBrowser();
        using var login = await browser.LoginAsync(userName, PlatformApiFactory.TestPassword);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        using var response = await browser.GetAsync("/login?returnUrl=https%3A%2F%2Fevil.example");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/hesap", response.Headers.Location!.ToString());
    }
}
