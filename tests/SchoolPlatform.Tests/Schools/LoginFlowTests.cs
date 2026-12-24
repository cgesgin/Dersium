using Microsoft.AspNetCore.Hosting;
using System.Net;
using SchoolPlatform.Tests.Infrastructure;

namespace SchoolPlatform.Tests.Schools;

/// <summary>Post-login routing by memberships and the platform administrator two-factor flow.</summary>
public sealed class LoginFlowTests(PlatformApiFactory factory)
{
    [Fact]
    public async Task Single_membership_selects_the_school_and_opens_its_dashboard()
    {
        var owner = await factory.CreateUserWithIdAsync();
        var school = await factory.CreateSchoolAsync(owner);
        using var browser = factory.CreateBrowser();

        var login = await browser.SignInAsync(owner.Email); // email login

        Assert.Equal("/dashboard", login.Str("redirectUrl"));
        var current = await browser.GetJsonAsync("/api/schools/current");
        Assert.Equal(school.Name, current.Str("name"));
        Assert.True(current.GetProperty("isOwner").GetBoolean());
        using var page = await browser.GetAsync("/dashboard");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
    }

    [Fact]
    public async Task Multiple_memberships_show_the_school_selection()
    {
        var user = await factory.CreateUserWithIdAsync();
        var a = await factory.CreateSchoolAsync(await factory.CreateUserWithIdAsync());
        var b = await factory.CreateSchoolAsync(await factory.CreateUserWithIdAsync());
        await factory.AddMemberAsync(a.Id, user.Id, "teacher");
        await factory.AddMemberAsync(b.Id, user.Id, "staff");
        using var browser = factory.CreateBrowser();

        var login = await browser.SignInAsync(user.UserName); // user name login

        Assert.Equal("/hesap", login.Str("redirectUrl"));
        var memberships = await browser.GetJsonAsync("/api/schools/memberships");
        var names = memberships.GetProperty("schools").EnumerateArray().Select(s => s.Str("name")).ToList();
        Assert.Equal(2, names.Count);
        Assert.Contains(a.Name, names);
        Assert.Contains(b.Name, names);
        Assert.False(memberships.GetProperty("isPlatformAdmin").GetBoolean());
        // Nothing is active until the user chooses.
        using var current = await browser.GetAsync("/api/schools/current");
        Assert.Equal("no_active_school", await current.ProblemCodeAsync());
    }

    [Fact]
    public async Task No_membership_shows_the_no_membership_page()
    {
        var user = await factory.CreateUserWithIdAsync();
        using var browser = factory.CreateBrowser();

        var login = await browser.SignInAsync(user.UserName);

        Assert.Equal("/hesap", login.Str("redirectUrl"));
        using var page = await browser.GetAsync("/hesap");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
    }

    [Fact]
    public async Task Disabled_membership_is_not_offered_and_cannot_be_selected()
    {
        var user = await factory.CreateUserWithIdAsync();
        var school = await factory.CreateSchoolAsync(await factory.CreateUserWithIdAsync());
        await factory.AddMemberAsync(school.Id, user.Id, "teacher", SchoolPlatform.Modules.Schools.Domain.MembershipStatus.Disabled);
        using var browser = factory.CreateBrowser();

        var login = await browser.SignInAsync(user.UserName);
        Assert.Equal("/hesap", login.Str("redirectUrl"));

        using var select = await browser.PostAsync("/api/schools/select", new { okulId = school.Id });
        await select.ExpectAsync(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Platform_admin_must_pass_totp_before_getting_a_session()
    {
        var admin = await factory.CreatePlatformAdminAsync();
        using var browser = factory.CreateBrowser();

        var login = await browser.SignInAsync(admin.User.UserName);

        Assert.Equal("two_factor_required", login.Str("status"));
        Assert.Equal("/login/verify", login.Str("redirectUrl"));
        Assert.Null(browser.GetCookie(TestBrowser.AuthCookie));
        Assert.NotNull(browser.GetCookie("__Host-SchoolPlatform.2fa"));

        // The pending challenge is not a session.
        var status = await browser.GetStatusAsync();
        Assert.False(status.GetProperty("isAuthenticated").GetBoolean());
        using (var api = await browser.GetAsync("/api/admin/applications"))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, api.StatusCode);
        }

        using (var page = await browser.GetAsync("/admin"))
        {
            Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
            Assert.Contains("/login?returnUrl=%2Fadmin", page.Headers.Location!.ToString(), StringComparison.Ordinal);
        }

        using var verify = await browser.PostAsync("/api/auth/two-factor", new { code = admin.CurrentCode() });
        var verified = await verify.ExpectAsync(HttpStatusCode.OK);
        Assert.Equal("/hesap", verified.Str("redirectUrl"));
        Assert.NotNull(browser.GetCookie(TestBrowser.AuthCookie));
        Assert.Null(browser.GetCookie("__Host-SchoolPlatform.2fa"));

        var memberships = await browser.GetJsonAsync("/api/schools/memberships");
        Assert.True(memberships.GetProperty("isPlatformAdmin").GetBoolean());
        using var adminApi = await browser.GetAsync("/api/admin/applications");
        Assert.Equal(HttpStatusCode.OK, adminApi.StatusCode);
        using var adminPage = await browser.GetAsync("/admin");
        Assert.Equal(HttpStatusCode.OK, adminPage.StatusCode);
    }

    [Fact]
    public async Task Invalid_totp_is_rejected_and_reused_codes_do_not_work()
    {
        var admin = await factory.CreatePlatformAdminAsync();
        using var browser = factory.CreateBrowser();
        await browser.SignInAsync(admin.User.UserName);

        var wrong = admin.CurrentCode() == "000000" ? "111111" : "000000";
        using (var invalid = await browser.PostAsync("/api/auth/two-factor", new { code = wrong }))
        {
            await invalid.ExpectAsync(HttpStatusCode.BadRequest);
            Assert.Equal("invalid_code", await invalid.ProblemCodeAsync());
        }

        var code = admin.CurrentCode();
        using (var ok = await browser.PostAsync("/api/auth/two-factor", new { code }))
        {
            await ok.ExpectAsync(HttpStatusCode.OK);
        }

        // A second browser cannot replay the same code; the used challenge cannot be reused either.
        using var other = factory.CreateBrowser();
        await other.SignInAsync(admin.User.UserName);
        using var replay = await other.PostAsync("/api/auth/two-factor", new { code });
        Assert.Equal("invalid_code", await replay.ProblemCodeAsync());
        using var stale = await browser.PostAsync("/api/auth/two-factor", new { code = admin.CurrentCode(1) });
        Assert.Equal("challenge_expired", await stale.ProblemCodeAsync());
    }

    [Fact]
    public async Task Recovery_code_completes_two_factor_once()
    {
        var admin = await factory.CreatePlatformAdminAsync();
        var recovery = admin.RecoveryCodes[0];

        using var first = factory.CreateBrowser();
        await first.SignInAsync(admin.User.UserName);
        using (var ok = await first.PostAsync("/api/auth/two-factor", new { code = recovery }))
        {
            await ok.ExpectAsync(HttpStatusCode.OK);
        }

        using var second = factory.CreateBrowser();
        await second.SignInAsync(admin.User.UserName);
        using var again = await second.PostAsync("/api/auth/two-factor", new { code = recovery });
        Assert.Equal("invalid_code", await again.ProblemCodeAsync());
    }

    [Fact]
    public async Task Platform_admin_signs_in_with_password_only_when_the_rule_is_switched_off()
    {
        var admin = await factory.CreatePlatformAdminAsync(withTwoFactor: false);
        var member = await factory.CreateUserWithIdAsync();
        await using var app = factory.WithWebHostBuilder(b => b.UseSetting("Authentication:RequirePlatformAdminTwoFactor", "false"));

        using var browser = new TestBrowser(app);
        await browser.SignInAsync(admin.User.UserName);
        using var allowed = await browser.GetAsync("/api/admin/applications");
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);

        using var other = new TestBrowser(app);
        await other.SignInAsync(member.UserName);
        using var refused = await other.GetAsync("/api/admin/applications");
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
    }

    [Fact]
    public async Task Platform_admin_without_authenticator_cannot_sign_in()
    {
        var admin = await factory.CreatePlatformAdminAsync(withTwoFactor: false);
        using var browser = factory.CreateBrowser();

        using var login = await browser.LoginAsync(admin.User.UserName, PlatformApiFactory.TestPassword);

        await login.ExpectAsync(HttpStatusCode.Forbidden);
        Assert.Equal("two_factor_setup_required", await login.ProblemCodeAsync());
        Assert.Null(browser.GetCookie(TestBrowser.AuthCookie));
    }

    [Fact]
    public async Task Two_factor_page_requires_a_pending_challenge()
    {
        using var browser = factory.CreateBrowser();
        using var page = await browser.GetAsync("/login/verify");
        Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
        Assert.Equal("/login", page.Headers.Location!.ToString());
    }

    [Fact]
    public async Task School_roles_never_grant_platform_administration()
    {
        var owner = await factory.CreateUserWithIdAsync();
        await factory.CreateSchoolAsync(owner);
        using var browser = factory.CreateBrowser();
        await browser.SignInAsync(owner.UserName);

        using var api = await browser.GetAsync("/api/admin/applications");
        Assert.Equal("platform_admin_required", await api.ProblemCodeAsync());
        var memberships = await browser.GetJsonAsync("/api/schools/memberships");
        Assert.False(memberships.GetProperty("isPlatformAdmin").GetBoolean());
    }
}
