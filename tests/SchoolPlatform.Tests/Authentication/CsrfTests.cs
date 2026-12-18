using System.Net;
using SchoolPlatform.Tests.Infrastructure;

namespace SchoolPlatform.Tests.Authentication;

public sealed class CsrfTests(PlatformApiFactory factory)
{
    private const string Password = PlatformApiFactory.TestPassword;

    [Fact]
    public async Task Csrf_token_endpoint_sets_httponly_secure_strict_cookie()
    {
        using var browser = factory.CreateBrowser();

        using var response = await browser.GetAsync("/api/security/csrf-token");

        var json = await HttpAssert.JsonAsync(response, HttpStatusCode.OK);
        Assert.False(string.IsNullOrEmpty(json.GetProperty("token").GetString()));
        Assert.Equal(TestBrowser.CsrfHeader, json.GetProperty("headerName").GetString());
        var cookie = browser.LastSetCookie(TestBrowser.CsrfCookie);
        Assert.NotNull(cookie);
        Assert.True(cookie.HttpOnly && cookie.Secure);
        Assert.Equal(Microsoft.Net.Http.Headers.SameSiteMode.Strict, cookie.SameSite);
    }

    [Fact]
    public async Task Login_without_csrf_token_is_rejected()
    {
        var (userName, _) = await factory.CreateUserAsync();
        using var browser = factory.CreateBrowser();

        using var response = await browser.LoginAsync(userName, Password, csrfToken: "");

        await HttpAssert.ProblemAsync(response, HttpStatusCode.BadRequest, "csrf_invalid");
        Assert.Null(browser.LastSetCookie(TestBrowser.AuthCookie));
    }

    [Fact]
    public async Task Login_with_token_from_another_browser_is_rejected()
    {
        var (userName, _) = await factory.CreateUserAsync();
        using var victim = factory.CreateBrowser();
        using var attacker = factory.CreateBrowser();
        var attackerToken = await attacker.GetCsrfTokenAsync();

        // Victim's browser has no matching antiforgery cookie for the attacker's token.
        using var response = await victim.LoginAsync(userName, Password, csrfToken: attackerToken);

        await HttpAssert.ProblemAsync(response, HttpStatusCode.BadRequest, "csrf_invalid");
    }

    [Fact]
    public async Task Logout_without_csrf_token_is_rejected_and_session_survives()
    {
        var (userName, _) = await factory.CreateUserAsync();
        using var browser = factory.CreateBrowser();
        using var login = await browser.LoginAsync(userName, Password);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        using var response = await browser.LogoutAsync(csrfToken: "");

        await HttpAssert.ProblemAsync(response, HttpStatusCode.BadRequest, "csrf_invalid");
        Assert.True((await browser.GetStatusAsync()).GetProperty("isAuthenticated").GetBoolean());
    }

    [Fact]
    public async Task Token_issued_before_login_is_not_valid_for_the_authenticated_user()
    {
        var (userName, _) = await factory.CreateUserAsync();
        using var browser = factory.CreateBrowser();
        var anonymousToken = await browser.GetCsrfTokenAsync();
        using var login = await browser.LoginAsync(userName, Password, csrfToken: anonymousToken);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        using var logout = await browser.LogoutAsync(csrfToken: anonymousToken);

        await HttpAssert.ProblemAsync(logout, HttpStatusCode.BadRequest, "csrf_invalid");
        Assert.True((await browser.GetStatusAsync()).GetProperty("isAuthenticated").GetBoolean());
    }
}
