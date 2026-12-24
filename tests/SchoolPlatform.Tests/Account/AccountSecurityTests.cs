using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SchoolPlatform.Modules.Authentication.Accounts;
using SchoolPlatform.Modules.Authentication.Persistence;
using SchoolPlatform.Modules.Authentication.TwoFactor;
using SchoolPlatform.Tests.Infrastructure;

namespace SchoolPlatform.Tests.Account;

/// <summary>Hesabım › Güvenlik: password change, sessions and optional two-factor authentication.</summary>
public sealed class AccountSecurityTests(PlatformApiFactory factory)
{
    private const string NewPassword = "Yepyeni-sifre-1";

    [Theory]
    [InlineData("/api/account/profile")]
    [InlineData("/api/account/sessions")]
    [InlineData("/api/account/two-factor")]
    [InlineData("/api/account/invitations")]
    [InlineData("/api/account/applications")]
    public async Task Account_api_requires_a_session(string url)
    {
        using var browser = factory.CreateBrowser();
        using var response = await browser.GetAsync(url);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Password_change_keeps_this_session_and_ends_the_others()
    {
        var (user, browser) = await SignedInAsync();
        using var other = factory.CreateBrowser();
        await other.SignInAsync(user.UserName);

        using (var change = await ChangePasswordAsync(browser, PlatformApiFactory.TestPassword, NewPassword))
        {
            Assert.Equal(HttpStatusCode.NoContent, change.StatusCode);
        }

        Assert.True((await browser.GetStatusAsync()).GetProperty("isAuthenticated").GetBoolean());
        Assert.False((await other.GetStatusAsync()).GetProperty("isAuthenticated").GetBoolean());
        using var old = await factory.CreateBrowser().LoginAsync(user.UserName, PlatformApiFactory.TestPassword);
        Assert.Equal(HttpStatusCode.Unauthorized, old.StatusCode);
        await factory.CreateBrowser().SignInAsync(user.UserName, NewPassword);
        Assert.Contains(factory.Mail.To(user.Email), m => m.Subject.Contains("şifreniz değişti", StringComparison.Ordinal));
        browser.Dispose();
    }

    [Fact]
    public async Task Password_change_makes_outstanding_reset_links_useless()
    {
        var (user, browser) = await SignedInAsync();
        using (var forgot = await browser.PostAsync("/api/auth/password/forgot", new { identifier = user.Email }))
        {
            Assert.Equal(HttpStatusCode.OK, forgot.StatusCode);
        }

        var token = factory.Mail.LastToken(user.Email, "/reset-password");
        using (var change = await ChangePasswordAsync(browser, PlatformApiFactory.TestPassword, NewPassword))
        {
            Assert.Equal(HttpStatusCode.NoContent, change.StatusCode);
        }

        using var check = await browser.PostAsync("/api/auth/password/check", new { token });
        Assert.Equal("token_used", await check.ProblemCodeAsync());
        browser.Dispose();
    }

    [Fact]
    public async Task Password_change_validates_the_current_and_the_new_password()
    {
        var (_, browser) = await SignedInAsync();

        using var wrong = await ChangePasswordAsync(browser, "Yanlis-sifre-1", NewPassword);
        Assert.True((await wrong.ExpectAsync(HttpStatusCode.BadRequest)).GetProperty("errors").TryGetProperty("currentPassword", out _));
        using var weak = await ChangePasswordAsync(browser, PlatformApiFactory.TestPassword, "kisa");
        Assert.True((await weak.ExpectAsync(HttpStatusCode.BadRequest)).GetProperty("errors").TryGetProperty("password", out _));
        using var mismatch = await browser.PostAsync("/api/account/password",
            new { currentPassword = PlatformApiFactory.TestPassword, password = NewPassword, passwordConfirm = NewPassword + "x" });
        Assert.True((await mismatch.ExpectAsync(HttpStatusCode.BadRequest)).GetProperty("errors").TryGetProperty("passwordConfirm", out _));
        browser.Dispose();
    }

    [Fact]
    public async Task Guessing_the_current_password_locks_the_account()
    {
        var (_, browser) = await SignedInAsync();
        for (var i = 0; i < 5; i++)
        {
            using var wrong = await ChangePasswordAsync(browser, "Yanlis-sifre-1", NewPassword);
        }

        using var locked = await ChangePasswordAsync(browser, PlatformApiFactory.TestPassword, NewPassword);
        Assert.Equal("account_locked", await locked.ProblemCodeAsync());
        browser.Dispose();
    }

    [Fact]
    public async Task Sessions_are_listed_without_secrets_and_can_be_ended_one_by_one()
    {
        var (user, browser) = await SignedInAsync();
        using var other = factory.CreateBrowser();
        await other.SignInAsync(user.UserName);

        using var response = await browser.GetAsync("/api/account/sessions");
        var body = await response.Content.ReadAsStringAsync();
        var list = JsonElement.Parse(body).EnumerateArray().ToList();
        var ids = await factory.WithServicesAsync(s => s.GetRequiredService<AuthDbContext>().UserSessions.Where(x => x.UserId == user.Id).Select(x => x.Id).ToListAsync());

        Assert.Equal(2, list.Count);
        Assert.Single(list, s => s.GetProperty("isCurrent").GetBoolean());
        Assert.All(ids, id => Assert.DoesNotContain(id, body, StringComparison.Ordinal));

        var target = list.Single(s => !s.GetProperty("isCurrent").GetBoolean()).Str("id");
        using (var end = await browser.DeleteAsync($"/api/account/sessions/{target}"))
        {
            Assert.Equal(HttpStatusCode.NoContent, end.StatusCode);
        }

        Assert.False((await other.GetStatusAsync()).GetProperty("isAuthenticated").GetBoolean());
        Assert.True((await browser.GetStatusAsync()).GetProperty("isAuthenticated").GetBoolean());
        browser.Dispose();
    }

    [Fact]
    public async Task Another_users_session_cannot_be_ended()
    {
        var (_, victim) = await SignedInAsync();
        var (_, attacker) = await SignedInAsync();
        var id = (await victim.GetJsonAsync("/api/account/sessions")).EnumerateArray().Single().Str("id");

        using var end = await attacker.DeleteAsync($"/api/account/sessions/{id}");

        Assert.Equal(HttpStatusCode.NotFound, end.StatusCode);
        Assert.True((await victim.GetStatusAsync()).GetProperty("isAuthenticated").GetBoolean());
        victim.Dispose();
        attacker.Dispose();
    }

    [Fact]
    public async Task All_other_sessions_can_be_ended_at_once()
    {
        var (user, browser) = await SignedInAsync();
        using var second = factory.CreateBrowser();
        await second.SignInAsync(user.UserName);

        using (var end = await browser.PostAsync("/api/account/sessions/end-others"))
        {
            Assert.Equal(HttpStatusCode.NoContent, end.StatusCode);
        }

        Assert.False((await second.GetStatusAsync()).GetProperty("isAuthenticated").GetBoolean());
        Assert.Single((await browser.GetJsonAsync("/api/account/sessions")).EnumerateArray());
        browser.Dispose();
    }

    [Fact]
    public async Task User_turns_on_two_factor_and_then_needs_it_to_sign_in()
    {
        var (user, browser) = await SignedInAsync();
        using (var denied = await browser.PostAsync("/api/account/two-factor/setup", new { password = "Yanlis-sifre-1" }))
        {
            Assert.True((await denied.ExpectAsync(HttpStatusCode.BadRequest)).GetProperty("errors").TryGetProperty("password", out _));
        }

        var (secret, codes) = await EnableAsync(browser);
        Assert.Equal(10, codes.Count);
        var state = await browser.GetJsonAsync("/api/account/two-factor");
        Assert.True(state.GetProperty("enabled").GetBoolean());
        Assert.False(state.GetProperty("required").GetBoolean());
        Assert.Equal(10, state.GetProperty("recoveryCodesLeft").GetInt32());
        Assert.NotEqual(default, state.GetProperty("enabledAtUtc").GetDateTimeOffset());

        using var next = factory.CreateBrowser();
        Assert.Equal("two_factor_required", (await next.SignInAsync(user.UserName)).Str("status"));
        Assert.Null(next.GetCookie(TestBrowser.AuthCookie));
        using var verify = await next.PostAsync("/api/auth/two-factor", new { code = Code(secret, 0) });
        Assert.Equal("/hesap", (await verify.ExpectAsync(HttpStatusCode.OK)).Str("redirectUrl"));

        // Two-factor alone never makes anyone an administrator.
        using var admin = await next.GetAsync("/api/admin/applications");
        Assert.Equal(HttpStatusCode.Forbidden, admin.StatusCode);
        browser.Dispose();
    }

    [Fact]
    public async Task Starting_setup_again_never_weakens_an_enabled_two_factor()
    {
        var (_, browser) = await SignedInAsync();
        await EnableAsync(browser);

        using var again = await browser.PostAsync("/api/account/two-factor/setup", new { password = PlatformApiFactory.TestPassword });

        Assert.Equal("two_factor_already_enabled", await again.ProblemCodeAsync());
        Assert.True((await browser.GetJsonAsync("/api/account/two-factor")).GetProperty("enabled").GetBoolean());
        browser.Dispose();
    }

    [Fact]
    public async Task Turning_two_factor_off_needs_a_valid_code()
    {
        var (user, browser) = await SignedInAsync();
        var (secret, _) = await EnableAsync(browser);

        using (var wrong = await browser.PostAsync("/api/account/two-factor/disable", new { code = "abcde-fghij" }))
        {
            Assert.Equal("invalid_code", await wrong.ProblemCodeAsync());
        }

        using (var off = await browser.PostAsync("/api/account/two-factor/disable", new { code = Code(secret, 0) }))
        {
            Assert.Equal(HttpStatusCode.NoContent, off.StatusCode);
        }

        using var next = factory.CreateBrowser();
        Assert.Equal("signed_in", (await next.SignInAsync(user.UserName)).Str("status"));
        browser.Dispose();
    }

    [Fact]
    public async Task New_recovery_codes_replace_the_old_ones()
    {
        var (user, browser) = await SignedInAsync();
        var (secret, old) = await EnableAsync(browser);

        using var renew = await browser.PostAsync("/api/account/two-factor/recovery-codes", new { code = Code(secret, 0) });
        var fresh = (await renew.ExpectAsync(HttpStatusCode.OK)).GetProperty("recoveryCodes").EnumerateArray().Select(c => c.GetString()!).ToList();

        using var next = factory.CreateBrowser();
        await next.SignInAsync(user.UserName);
        using (var stale = await next.PostAsync("/api/auth/two-factor", new { code = old[0] }))
        {
            Assert.Equal("invalid_code", await stale.ProblemCodeAsync());
        }

        using var ok = await next.PostAsync("/api/auth/two-factor", new { code = fresh[0] });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        browser.Dispose();
    }

    [Fact]
    public async Task Platform_administrator_cannot_turn_two_factor_off()
    {
        var admin = await factory.CreatePlatformAdminAsync();
        using var browser = factory.CreateBrowser();
        await browser.SignInAsync(admin.User.UserName);
        using (var verify = await browser.PostAsync("/api/auth/two-factor", new { code = admin.CurrentCode() }))
        {
            await verify.ExpectAsync(HttpStatusCode.OK);
        }

        using var off = await browser.PostAsync("/api/account/two-factor/disable", new { code = admin.RecoveryCodes[0] });

        Assert.Equal("two_factor_mandatory", await off.ProblemCodeAsync());
        Assert.True((await browser.GetJsonAsync("/api/account/two-factor")).GetProperty("required").GetBoolean());
    }

    [Fact]
    public async Task Password_change_does_not_reset_the_count_of_wrong_codes()
    {
        var (_, browser) = await SignedInAsync();
        await EnableAsync(browser);
        await SendWrongCodesAsync(browser, "disable", 4);
        using (var change = await ChangePasswordAsync(browser, PlatformApiFactory.TestPassword, NewPassword))
        {
            Assert.Equal(HttpStatusCode.NoContent, change.StatusCode);
        }

        Assert.Equal("account_locked", await SendWrongCodesAsync(browser, "disable", 1));
        browser.Dispose();
    }

    [Fact]
    public async Task Wrong_setup_codes_lock_the_account()
    {
        var (_, browser) = await SignedInAsync();
        using (var setup = await browser.PostAsync("/api/account/two-factor/setup", new { password = PlatformApiFactory.TestPassword }))
        {
            await setup.ExpectAsync(HttpStatusCode.OK);
        }

        Assert.Equal("account_locked", await SendWrongCodesAsync(browser, "confirm", 5));
        browser.Dispose();
    }

    [Fact]
    public async Task Turning_two_factor_on_ends_the_other_sessions()
    {
        var (user, browser) = await SignedInAsync();
        using var other = factory.CreateBrowser();
        await other.SignInAsync(user.UserName);

        await EnableAsync(browser);

        Assert.False((await other.GetStatusAsync()).GetProperty("isAuthenticated").GetBoolean());
        Assert.True((await browser.GetStatusAsync()).GetProperty("isAuthenticated").GetBoolean());
        browser.Dispose();
    }

    /// <summary>The mandatory authenticator of an administrator is set up by the operator, not from a session that predates the role.</summary>
    [Fact]
    public async Task New_platform_administrator_cannot_enrol_from_an_older_session()
    {
        var (user, browser) = await SignedInAsync();
        byte[] secret;
        using (var early = await browser.PostAsync("/api/account/two-factor/setup", new { password = PlatformApiFactory.TestPassword }))
        {
            secret = Totp.FromBase32((await early.ExpectAsync(HttpStatusCode.OK)).Str("secret")!);
        }

        await factory.WithServicesAsync(s => s.GetRequiredService<UserAccountAdmin>().GrantPlatformAdminAsync(user.UserName));

        using var setup = await browser.PostAsync("/api/account/two-factor/setup", new { password = PlatformApiFactory.TestPassword });
        using var confirm = await browser.PostAsync("/api/account/two-factor/confirm", new { code = Code(secret, 0) });
        Assert.Equal("two_factor_setup_required", await setup.ProblemCodeAsync());
        Assert.Equal("two_factor_setup_required", await confirm.ProblemCodeAsync());
        browser.Dispose();
    }

    /// <summary>Sends codes that can never be valid (letters) and returns the last problem code.</summary>
    private static async Task<string?> SendWrongCodesAsync(TestBrowser browser, string action, int count)
    {
        string? last = null;
        for (var i = 0; i < count; i++)
        {
            using var response = await browser.PostAsync($"/api/account/two-factor/{action}", new { code = "abcdef" });
            last = await response.ProblemCodeAsync();
        }

        return last;
    }

    private async Task<(TestUser User, TestBrowser Browser)> SignedInAsync()
    {
        var user = await factory.CreateUserWithIdAsync();
        var browser = factory.CreateBrowser();
        await browser.SignInAsync(user.UserName);
        return (user, browser);
    }

    private static Task<HttpResponseMessage> ChangePasswordAsync(TestBrowser browser, string current, string password) =>
        browser.PostAsync("/api/account/password", new { currentPassword = current, password, passwordConfirm = password });

    private static async Task<(byte[] Secret, List<string> RecoveryCodes)> EnableAsync(TestBrowser browser)
    {
        using var setup = await browser.PostAsync("/api/account/two-factor/setup", new { password = PlatformApiFactory.TestPassword });
        var started = await setup.ExpectAsync(HttpStatusCode.OK);
        var secret = Totp.FromBase32(started.Str("secret")!);
        Assert.NotEmpty(started.GetProperty("qr").EnumerateArray());

        // Not active until a code proves the authenticator works.
        Assert.False((await browser.GetJsonAsync("/api/account/two-factor")).GetProperty("enabled").GetBoolean());
        using var confirm = await browser.PostAsync("/api/account/two-factor/confirm", new { code = Code(secret, -1) });
        var codes = (await confirm.ExpectAsync(HttpStatusCode.OK)).GetProperty("recoveryCodes").EnumerateArray().Select(c => c.GetString()!).ToList();
        return (secret, codes);
    }

    private static string Code(byte[] secret, int offset) => Totp.Compute(secret, Totp.TimeStep(DateTimeOffset.UtcNow) + offset);
}
