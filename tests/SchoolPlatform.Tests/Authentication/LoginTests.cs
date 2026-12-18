using System.Net;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;
using SchoolPlatform.Modules.Authentication.Domain;
using SchoolPlatform.Tests.Infrastructure;

namespace SchoolPlatform.Tests.Authentication;

public sealed class LoginTests(PlatformApiFactory factory)
{
    private const string Password = PlatformApiFactory.TestPassword;

    [Fact]
    public async Task Login_with_username_succeeds_and_sets_secure_session_cookie()
    {
        var (userName, email) = await factory.CreateUserAsync();
        using var browser = factory.CreateBrowser();

        using var response = await browser.LoginAsync(userName, Password);

        var json = await HttpAssert.JsonAsync(response, HttpStatusCode.OK);
        Assert.Equal(userName, json.GetProperty("user").GetProperty("userName").GetString());
        Assert.Equal(email, json.GetProperty("user").GetProperty("email").GetString());
        // The user has no school membership yet → the "no membership" page (see Schools tests for 1/n schools).
        Assert.Equal("/no-school", json.GetProperty("redirectUrl").GetString());

        var cookie = browser.LastSetCookie(TestBrowser.AuthCookie);
        Assert.NotNull(cookie);
        Assert.True(cookie.HttpOnly, "Auth cookie must be HttpOnly");
        Assert.True(cookie.Secure, "Auth cookie must be Secure");
        Assert.Equal(SameSiteMode.Lax, cookie.SameSite);
        Assert.Equal("/", cookie.Path.Value);
        Assert.Null(cookie.Expires); // session cookie: not persisted without "Remember Me"
        Assert.Null(cookie.MaxAge);
        Assert.True(response.Headers.CacheControl?.NoStore, "Response must not be stored (Cache-Control: no-store)");
    }

    [Fact]
    public async Task Login_with_email_is_case_insensitive()
    {
        var (userName, email) = await factory.CreateUserAsync();
        using var browser = factory.CreateBrowser();

        using var response = await browser.LoginAsync(email.ToUpperInvariant(), Password);

        var json = await HttpAssert.JsonAsync(response, HttpStatusCode.OK);
        Assert.Equal(userName, json.GetProperty("user").GetProperty("userName").GetString());
    }

    [Fact]
    public async Task Remember_me_issues_persistent_cookie_with_configured_lifetime()
    {
        var (userName, _) = await factory.CreateUserAsync();
        using var browser = factory.CreateBrowser();

        using var response = await browser.LoginAsync(userName, Password, rememberMe: true);

        await HttpAssert.JsonAsync(response, HttpStatusCode.OK);
        var cookie = browser.LastSetCookie(TestBrowser.AuthCookie);
        Assert.NotNull(cookie);
        Assert.NotNull(cookie.Expires);
        var lifetime = cookie.Expires.Value - DateTimeOffset.UtcNow;
        Assert.InRange(lifetime.TotalDays, 13.9, 14.1); // Authentication:RememberMeDays = 14
        Assert.True(cookie.HttpOnly && cookie.Secure);
    }

    [Fact]
    public async Task Wrong_password_and_unknown_user_get_identical_generic_response()
    {
        var (userName, _) = await factory.CreateUserAsync();
        using var browser = factory.CreateBrowser();

        using var wrongPassword = await browser.LoginAsync(userName, "Wrong-Password-999");
        var wrong = await HttpAssert.ProblemAsync(wrongPassword, HttpStatusCode.Unauthorized, "invalid_credentials");
        Assert.Null(browser.LastSetCookie(TestBrowser.AuthCookie));

        using var unknownUser = await browser.LoginAsync("no_such_user_" + Guid.NewGuid().ToString("N")[..8], Password);
        var unknown = await HttpAssert.ProblemAsync(unknownUser, HttpStatusCode.Unauthorized, "invalid_credentials");

        Assert.Equal(wrong.GetProperty("detail").GetString(), unknown.GetProperty("detail").GetString());
        Assert.Equal(wrong.GetProperty("title").GetString(), unknown.GetProperty("title").GetString());
        Assert.False((await browser.GetStatusAsync()).GetProperty("isAuthenticated").GetBoolean());
    }

    [Fact]
    public async Task Inactive_account_is_rejected_only_after_correct_password()
    {
        var (userName, _) = await factory.CreateUserAsync(isActive: false);
        using var browser = factory.CreateBrowser();

        using var correct = await browser.LoginAsync(userName, Password);
        await HttpAssert.ProblemAsync(correct, HttpStatusCode.Forbidden, "account_inactive");
        Assert.Null(browser.LastSetCookie(TestBrowser.AuthCookie));

        // Wrong password must not reveal that the account exists but is inactive.
        using var wrong = await browser.LoginAsync(userName, "Wrong-Password-999");
        await HttpAssert.ProblemAsync(wrong, HttpStatusCode.Unauthorized, "invalid_credentials");
    }

    [Fact]
    public async Task Account_locks_after_max_failed_attempts_and_rejects_correct_password()
    {
        var (userName, _) = await factory.CreateUserAsync();
        using var browser = factory.CreateBrowser();

        for (var attempt = 1; attempt <= 4; attempt++)
        {
            using var failed = await browser.LoginAsync(userName, "Wrong-Password-999");
            await HttpAssert.ProblemAsync(failed, HttpStatusCode.Unauthorized, "invalid_credentials");
        }

        using var fifth = await browser.LoginAsync(userName, "Wrong-Password-999");
        await HttpAssert.ProblemAsync(fifth, HttpStatusCode.Forbidden, "account_locked");

        using var correctWhileLocked = await browser.LoginAsync(userName, Password);
        await HttpAssert.ProblemAsync(correctWhileLocked, HttpStatusCode.Forbidden, "account_locked");
        Assert.Null(browser.LastSetCookie(TestBrowser.AuthCookie));
        Assert.False((await browser.GetStatusAsync()).GetProperty("isAuthenticated").GetBoolean());
    }

    [Fact]
    public async Task Successful_login_resets_failed_attempt_counter()
    {
        var (userName, _) = await factory.CreateUserAsync();
        using var browser = factory.CreateBrowser();

        for (var attempt = 1; attempt <= 3; attempt++)
        {
            using var failed = await browser.LoginAsync(userName, "Wrong-Password-999");
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        }

        using var success = await browser.LoginAsync(userName, Password);
        Assert.Equal(HttpStatusCode.OK, success.StatusCode);

        await factory.WithServicesAsync(async services =>
        {
            var users = services.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await users.FindByNameAsync(userName);
            Assert.Equal(0, user!.AccessFailedCount);
            Assert.NotNull(user.LastLoginAtUtc);
        });
    }

    [Fact]
    public async Task Passwords_are_stored_hashed()
    {
        var (userName, _) = await factory.CreateUserAsync();

        await factory.WithServicesAsync(async services =>
        {
            var users = services.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await users.FindByNameAsync(userName);
            Assert.NotNull(user!.PasswordHash);
            Assert.DoesNotContain(Password, user.PasswordHash, StringComparison.Ordinal);
            Assert.StartsWith("AQAAAA", user.PasswordHash, StringComparison.Ordinal); // Identity v3 (PBKDF2) format
        });
    }

    [Theory]
    [InlineData("", "", new[] { "identifier", "password" })]
    [InlineData("   ", "x", new[] { "identifier" })]
    [InlineData("someone", "", new[] { "password" })]
    public async Task Invalid_input_returns_validation_errors(string identifier, string password, string[] expectedFields)
    {
        using var browser = factory.CreateBrowser();

        using var response = await browser.LoginAsync(identifier, password);

        var json = await HttpAssert.JsonAsync(response, HttpStatusCode.BadRequest);
        var errors = json.GetProperty("errors");
        foreach (var field in expectedFields)
        {
            Assert.True(errors.TryGetProperty(field, out _), $"Missing validation error for '{field}'");
        }
    }

    [Fact]
    public async Task Oversized_inputs_are_rejected_before_password_hashing()
    {
        using var browser = factory.CreateBrowser();

        using var response = await browser.LoginAsync(new string('a', 300), new string('p', 129));

        var errors = (await HttpAssert.JsonAsync(response, HttpStatusCode.BadRequest)).GetProperty("errors");
        Assert.True(errors.TryGetProperty("identifier", out _));
        Assert.True(errors.TryGetProperty("password", out _));
    }

    [Fact]
    public async Task Malformed_json_is_rejected()
    {
        using var browser = factory.CreateBrowser();
        var token = await browser.GetCsrfTokenAsync();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = new StringContent("{ not json", System.Text.Encoding.UTF8, "application/json"),
        };
        request.Headers.Add(TestBrowser.CsrfHeader, token);

        using var response = await browser.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("https://evil.example/phish")]
    [InlineData("//evil.example")]
    [InlineData("/\\evil.example")]
    [InlineData("javascript:alert(1)")]
    [InlineData("dashboard")]
    public async Task External_return_urls_are_replaced_with_default(string returnUrl)
    {
        var (userName, _) = await factory.CreateUserAsync();
        using var browser = factory.CreateBrowser();

        using var response = await browser.LoginAsync(userName, Password, returnUrl: returnUrl);

        var json = await HttpAssert.JsonAsync(response, HttpStatusCode.OK);
        // The user has no school membership yet → the "no membership" page (see Schools tests for 1/n schools).
        Assert.Equal("/no-school", json.GetProperty("redirectUrl").GetString());
    }

    [Fact]
    public async Task Local_return_url_is_preserved()
    {
        var (userName, _) = await factory.CreateUserAsync();
        using var browser = factory.CreateBrowser();

        using var response = await browser.LoginAsync(userName, Password, returnUrl: "/dashboard?tab=1");

        var json = await HttpAssert.JsonAsync(response, HttpStatusCode.OK);
        Assert.Equal("/dashboard?tab=1", json.GetProperty("redirectUrl").GetString());
    }

    [Fact]
    public async Task Login_response_exposes_no_sensitive_fields()
    {
        var (userName, _) = await factory.CreateUserAsync();
        using var browser = factory.CreateBrowser();

        using var response = await browser.LoginAsync(userName, Password);
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        HttpAssert.NoSensitiveFields(body);
        var user = (await HttpAssert.JsonAsync(response, HttpStatusCode.OK)).GetProperty("user");
        Assert.Equal(["userName", "displayName", "email"], user.EnumerateObject().Select(p => p.Name));
    }
}
