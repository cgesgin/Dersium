using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SchoolPlatform.Modules.Authentication.Accounts;
using SchoolPlatform.Modules.Authentication.Persistence;
using SchoolPlatform.Tests.Infrastructure;

namespace SchoolPlatform.Tests.Authentication;

public sealed class SessionTests(PlatformApiFactory factory)
{
    private const string Password = PlatformApiFactory.TestPassword;

    [Fact]
    public async Task Status_when_logged_out_reports_anonymous()
    {
        using var browser = factory.CreateBrowser();

        using var response = await browser.GetAsync("/api/auth/status");

        var json = await HttpAssert.JsonAsync(response, HttpStatusCode.OK);
        Assert.False(json.GetProperty("isAuthenticated").GetBoolean());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, json.GetProperty("user").ValueKind);
    }

    [Fact]
    public async Task Status_when_logged_in_returns_only_safe_user_information()
    {
        var (userName, email) = await factory.CreateUserAsync(displayName: "Ayşe Yılmaz");
        using var browser = factory.CreateBrowser();
        using var login = await browser.LoginAsync(userName, Password);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        using var response = await browser.GetAsync("/api/auth/status");
        var body = await response.Content.ReadAsStringAsync();
        var json = await HttpAssert.JsonAsync(response, HttpStatusCode.OK);

        Assert.True(json.GetProperty("isAuthenticated").GetBoolean());
        var user = json.GetProperty("user");
        Assert.Equal(userName, user.GetProperty("userName").GetString());
        Assert.Equal(email, user.GetProperty("email").GetString());
        Assert.Equal("Ayşe Yılmaz", user.GetProperty("displayName").GetString());
        HttpAssert.NoSensitiveFields(body);
        Assert.True(response.Headers.CacheControl?.NoStore, "Response must not be stored (Cache-Control: no-store)");
    }

    [Fact]
    public async Task Logout_ends_session_and_old_cookie_cannot_be_replayed()
    {
        var (userName, _) = await factory.CreateUserAsync();
        using var browser = factory.CreateBrowser();
        using var login = await browser.LoginAsync(userName, Password, rememberMe: true);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var stolenCookie = browser.GetCookie(TestBrowser.AuthCookie);
        Assert.NotNull(stolenCookie);

        using var logout = await browser.LogoutAsync();

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        var cleared = browser.LastSetCookie(TestBrowser.AuthCookie);
        Assert.NotNull(cleared);
        Assert.True(cleared.Expires < DateTimeOffset.UtcNow, "Logout must expire the auth cookie");
        Assert.False((await browser.GetStatusAsync()).GetProperty("isAuthenticated").GetBoolean());

        // A copy of the old cookie is useless: the server-side session was deleted.
        using var attacker = factory.CreateBrowser();
        attacker.SetCookie(TestBrowser.AuthCookie, stolenCookie);
        Assert.False((await attacker.GetStatusAsync()).GetProperty("isAuthenticated").GetBoolean());
        using var dashboard = await attacker.GetAsync("/dashboard");
        Assert.Equal(HttpStatusCode.Redirect, dashboard.StatusCode);
    }

    [Fact]
    public async Task Logout_without_session_is_idempotent()
    {
        using var browser = factory.CreateBrowser();

        using var response = await browser.LogoutAsync();

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task Sessions_are_stored_server_side_and_removed_on_logout()
    {
        var (userName, _) = await factory.CreateUserAsync();
        using var browser = factory.CreateBrowser();
        using var login = await browser.LoginAsync(userName, Password);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        Assert.Equal(1, await CountSessionsAsync(userName));

        using var logout = await browser.LogoutAsync();
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(0, await CountSessionsAsync(userName));
    }

    [Fact]
    public async Task Deactivating_an_account_revokes_its_active_sessions()
    {
        var (userName, _) = await factory.CreateUserAsync();
        using var browser = factory.CreateBrowser();
        using var login = await browser.LoginAsync(userName, Password);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        await factory.WithServicesAsync(async services =>
            Assert.True(await services.GetRequiredService<UserAccountAdmin>().SetActiveAsync(userName, false)));

        Assert.False((await browser.GetStatusAsync()).GetProperty("isAuthenticated").GetBoolean());
        using var dashboard = await browser.GetAsync("/dashboard");
        Assert.Equal(HttpStatusCode.Redirect, dashboard.StatusCode);
    }

    [Fact]
    public async Task Relogin_replaces_previous_session()
    {
        var (userName, _) = await factory.CreateUserAsync();
        using var browser = factory.CreateBrowser();
        using var first = await browser.LoginAsync(userName, Password);
        var firstCookie = browser.GetCookie(TestBrowser.AuthCookie);

        using var second = await browser.LoginAsync(userName, Password);

        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.NotEqual(firstCookie, browser.GetCookie(TestBrowser.AuthCookie));
        Assert.Equal(1, await CountSessionsAsync(userName));
        Assert.True((await browser.GetStatusAsync()).GetProperty("isAuthenticated").GetBoolean());

        // The cookie of the replaced session no longer works.
        using var other = factory.CreateBrowser();
        other.SetCookie(TestBrowser.AuthCookie, firstCookie!);
        Assert.False((await other.GetStatusAsync()).GetProperty("isAuthenticated").GetBoolean());
    }

    [Fact]
    public async Task Login_with_stale_cookie_in_browser_creates_a_fresh_working_session()
    {
        var (userName, _) = await factory.CreateUserAsync();
        using var browser = factory.CreateBrowser();
        using var first = await browser.LoginAsync(userName, Password);
        var staleCookie = browser.GetCookie(TestBrowser.AuthCookie)!;
        await factory.WithServicesAsync(async services =>
        {
            // e.g. expired/revoked on the server (only this test's user: tests run in parallel)
            var db = services.GetRequiredService<AuthDbContext>();
            var userId = await db.Users.Where(u => u.UserName == userName).Select(u => u.Id).SingleAsync();
            await db.UserSessions.Where(s => s.UserId == userId).ExecuteDeleteAsync();
        });

        // Browser still sends the stale cookie while logging in again.
        browser.SetCookie(TestBrowser.AuthCookie, staleCookie);
        using var second = await browser.LoginAsync(userName, Password);

        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.NotEqual(staleCookie, browser.GetCookie(TestBrowser.AuthCookie));
        Assert.True((await browser.GetStatusAsync()).GetProperty("isAuthenticated").GetBoolean());
        Assert.Equal(1, await CountSessionsAsync(userName));
    }

    private async Task<int> CountSessionsAsync(string userName)
    {
        var count = 0;
        await factory.WithServicesAsync(async services =>
        {
            var db = services.GetRequiredService<AuthDbContext>();
            var userId = await db.Users.Where(u => u.UserName == userName).Select(u => u.Id).SingleAsync();
            count = await db.UserSessions.CountAsync(s => s.UserId == userId);
        });
        return count;
    }
}
