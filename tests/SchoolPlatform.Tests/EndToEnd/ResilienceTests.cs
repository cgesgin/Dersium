using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SchoolPlatform.Modules.Authentication.Domain;
using SchoolPlatform.Modules.Authentication.Persistence;
using SchoolPlatform.Modules.Schools.Domain;
using SchoolPlatform.Modules.Schools.Persistence;
using SchoolPlatform.Tests.Infrastructure;

namespace SchoolPlatform.Tests.EndToEnd;

/// <summary>Over HTTP, without a browser: simultaneous requests, expiry, interrupted setup and rate limits.</summary>
public sealed class ResilienceTests(PlatformApiFactory factory)
{
    [Fact]
    public async Task Simultaneous_submissions_of_one_application_store_it_once()
    {
        var form = SchoolTestData.Form();

        var responses = await InParallelAsync(4, browser => browser.PostAsync("/api/applications", form));

        var numbers = new HashSet<string?>();
        foreach (var response in responses)
        {
            numbers.Add((await response.ExpectAsync(HttpStatusCode.OK)).Str("number"));
        }

        Assert.Single(numbers);
        Assert.Equal(1, await factory.WithServicesAsync(s => s.GetRequiredService<SchoolsDbContext>().Applications.CountAsync(a => a.KurumKodu == form.KurumKodu)));
        Assert.Single(factory.Mail.To(form.ContactEmail!));
    }

    [Fact]
    public async Task Simultaneous_sign_ins_of_one_user_all_succeed()
    {
        var user = await factory.CreateUserWithIdAsync();
        using (var browser = factory.CreateBrowser())
        {
            // A wrong attempt first: a successful sign-in then has to reset the counter too.
            (await browser.PostAsync("/api/auth/login", new { identifier = user.UserName, password = "Yanlis-sifre-1" })).Dispose();
        }

        var responses = await InParallelAsync(4, browser => browser.PostAsync("/api/auth/login", new { identifier = user.UserName, password = PlatformApiFactory.TestPassword }));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal(0, await FailedCountAsync(user));
    }

    [Fact]
    public async Task Simultaneous_wrong_passwords_are_all_counted()
    {
        var user = await factory.CreateUserWithIdAsync();

        var responses = await InParallelAsync(4, browser => browser.PostAsync("/api/auth/login", new { identifier = user.UserName, password = "Yanlis-sifre-1" }));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode));
        Assert.Equal(4, await FailedCountAsync(user));
    }

    private Task<int> FailedCountAsync(TestUser user) =>
        factory.WithServicesAsync(s => s.GetRequiredService<UserManager<ApplicationUser>>().Users.Where(u => u.Id == user.Id).Select(u => u.AccessFailedCount).SingleAsync());

    [Fact]
    public async Task Simultaneous_acceptance_of_one_invitation_succeeds_once()
    {
        var owner = await factory.CreateUserWithIdAsync();
        var school = await factory.CreateSchoolAsync(owner);
        using var ownerBrowser = factory.CreateBrowser();
        await ownerBrowser.SignInAsync(owner.UserName);
        var email = $"davetli_{Guid.NewGuid():N}@example.test";
        using (var invite = await ownerBrowser.PostAsync("/api/school/invitations", new { email, roleId = await factory.RoleIdAsync(school.Id, "teacher") }))
        {
            await invite.ExpectAsync(HttpStatusCode.OK);
        }

        var token = factory.Mail.LastToken(email, "/invite");
        var responses = await InParallelAsync(4, browser => browser.PostAsync("/api/invitations/accept-new", new
        {
            token, fullName = "Mert Kaya", userName = $"mert_{Guid.NewGuid():N}"[..20],
            password = "Davet-sifre-1", passwordConfirm = "Davet-sifre-1", termsAccepted = true,
        }));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.All(responses, r => Assert.True((int)r.StatusCode < 500, $"Unexpected {(int)r.StatusCode}"));
        Assert.Equal(1, await factory.WithServicesAsync(s => s.GetRequiredService<UserManager<ApplicationUser>>().Users.CountAsync(u => u.Email == email)));
    }

    [Fact]
    public async Task Overdue_two_factor_challenge_is_refused()
    {
        var admin = await factory.CreatePlatformAdminAsync();
        using var browser = factory.CreateBrowser();
        await browser.SignInAsync(admin.User.UserName);
        await factory.WithServicesAsync(s => s.GetRequiredService<AuthDbContext>().LoginChallenges
            .Where(c => c.UserId == admin.User.Id)
            .ExecuteUpdateAsync(u => u.SetProperty(c => c.ExpiresAtUtc, DateTimeOffset.UtcNow.AddSeconds(-1))));

        using var verify = await browser.PostAsync("/api/auth/two-factor", new { code = admin.CurrentCode() });

        Assert.Equal("challenge_expired", await verify.ProblemCodeAsync());
        Assert.Null(browser.GetCookie(TestBrowser.AuthCookie));
    }

    [Fact]
    public async Task Interrupted_school_setup_can_be_completed_once()
    {
        // Approved but not provisioned: the state left behind when setup fails after the approval.
        var form = SchoolTestData.Form();
        using var visitor = factory.CreateBrowser();
        using (var submit = await visitor.PostAsync("/api/applications", form))
        {
            await submit.ExpectAsync(HttpStatusCode.OK);
        }

        var id = await factory.WithServicesAsync(async s =>
        {
            var application = await s.GetRequiredService<SchoolsDbContext>().Applications.SingleAsync(a => a.KurumKodu == form.KurumKodu);
            application.Status = ApplicationStatus.Approved;
            await s.GetRequiredService<SchoolsDbContext>().SaveChangesAsync();
            return application.Id;
        });
        var admin = await factory.CreatePlatformAdminAsync();
        using var browser = factory.CreateBrowser();
        await browser.SignInAsync(admin.User.UserName);
        using (var verify = await browser.PostAsync("/api/auth/two-factor", new { code = admin.CurrentCode() }))
        {
            await verify.ExpectAsync(HttpStatusCode.OK);
        }

        using var provision = await browser.PostAsync($"/api/admin/applications/{id}/provision");
        using var again = await browser.PostAsync($"/api/admin/applications/{id}/provision");

        Assert.Equal("active", (await provision.ExpectAsync(HttpStatusCode.OK)).GetProperty("application").Str("status"));
        Assert.Equal("invalid_state", await again.ProblemCodeAsync());
        Assert.Equal(1, await factory.WithServicesAsync(s => s.GetRequiredService<SchoolsDbContext>().Schools.CountAsync(x => x.KurumKodu == form.KurumKodu)));
        Assert.NotNull(factory.Mail.LastToken(form.ContactEmail!, "/reset-password"));
    }

    [Fact]
    public async Task Login_is_rate_limited_per_client()
    {
        await using var limited = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Authentication:LoginRateLimitPermits", "2");
            builder.UseSetting("Authentication:LoginRateLimitWindowSeconds", "3600");
        });
        using var browser = new TestBrowser(limited);
        var token = await browser.GetCsrfTokenAsync();

        using var first = await browser.LoginAsync("yok", "Yanlis-sifre-1", csrfToken: token);
        using var second = await browser.LoginAsync("yok", "Yanlis-sifre-1", csrfToken: token);
        using var third = await browser.LoginAsync("yok", "Yanlis-sifre-1", csrfToken: token);

        Assert.Equal(HttpStatusCode.Unauthorized, first.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, second.StatusCode);
        await HttpAssert.ProblemAsync(third, (HttpStatusCode)429, "too_many_requests");
    }

    /// <summary>Sends the same kind of request from <paramref name="count"/> separate browsers at once.</summary>
    private async Task<HttpResponseMessage[]> InParallelAsync(int count, Func<TestBrowser, Task<HttpResponseMessage>> send)
    {
        var browsers = Enumerable.Range(0, count).Select(_ => factory.CreateBrowser()).ToList();
        try
        {
            return await Task.WhenAll(browsers.Select(send));
        }
        finally
        {
            browsers.ForEach(b => b.Dispose());
        }
    }
}
