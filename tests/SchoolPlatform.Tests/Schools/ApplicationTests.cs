using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SchoolPlatform.Modules.Authentication.Domain;
using SchoolPlatform.Modules.Schools.Domain;
using SchoolPlatform.Modules.Schools.Persistence;
using SchoolPlatform.SharedKernel.Tenancy;
using SchoolPlatform.Tests.Infrastructure;

namespace SchoolPlatform.Tests.Schools;

/// <summary>Four-step school application, submission and the platform review workflow.</summary>
public sealed class ApplicationTests(PlatformApiFactory factory)
{
    [Fact]
    public async Task Each_step_is_validated_on_the_server()
    {
        using var browser = factory.CreateBrowser();
        var empty = new { };

        var step1 = await Errors(browser, 1, empty);
        Assert.Equal(["kurumKodu", "level", "schoolName"], step1);

        var badCode = await Errors(browser, 1, new { schoolName = "Deneme Okulu", level = "lise", kurumKodu = "12ab" });
        Assert.Equal(["kurumKodu"], badCode);

        var step2 = await Errors(browser, 2, new { schoolName = "Deneme Okulu", level = "lise", kurumKodu = SchoolTestData.NewKurumKodu(), il = "Ankara", ilce = "Kadıköy", address = "kısa" });
        Assert.Equal(["address", "ilce"], step2); // Kadıköy is not a district of Ankara

        var valid = SchoolTestData.Form();
        var step3 = await Errors(browser, 3, valid with { ContactEmail = "gecersiz", ContactPhone = "123", ContactFullName = "Tekisim" });
        Assert.Equal(["contactEmail", "contactFullName", "contactPhone"], step3);

        foreach (var step in new[] { 1, 2, 3 })
        {
            using var ok = await browser.PostAsync("/api/applications/validate", new { step, form = valid });
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        }
    }

    [Fact]
    public async Task Submission_creates_a_persistent_application_and_is_idempotent()
    {
        using var browser = factory.CreateBrowser();
        var form = SchoolTestData.Form();

        using var first = await browser.PostAsync("/api/applications", form);
        var created = await first.ExpectAsync(HttpStatusCode.OK);
        using var again = await browser.PostAsync("/api/applications", form); // double click / retry
        var repeated = await again.ExpectAsync(HttpStatusCode.OK);

        Assert.Matches(@"^BSV-\d{4}-\d{6}$", created.Str("number"));
        Assert.Equal("received", created.Str("status"));
        Assert.Equal(created.Str("number"), repeated.Str("number"));

        var stored = await factory.WithServicesAsync(services => services.GetRequiredService<SchoolsDbContext>()
            .Applications.Include(a => a.History).AsNoTracking().SingleAsync(a => a.Number == created.Str("number")));
        Assert.Equal(form.SchoolName, stored.SchoolName);
        Assert.Equal(SchoolLevel.Lise, stored.Level);
        Assert.Equal("Çankaya", stored.Ilce);
        Assert.Equal("0532 123 45 67", stored.ContactPhone);
        Assert.Equal(ApplicationStatus.Received, Assert.Single(stored.History).ToStatus);
        Assert.Single(factory.Mail.To(form.ContactEmail!)); // confirmation with the application number
    }

    [Fact]
    public async Task Duplicate_institution_code_and_missing_consent_are_rejected()
    {
        using var browser = factory.CreateBrowser();
        var form = SchoolTestData.Form();
        using (var first = await browser.PostAsync("/api/applications", form))
        {
            await first.ExpectAsync(HttpStatusCode.OK);
        }

        var duplicate = form with { SubmissionKey = Guid.NewGuid(), SchoolName = "Başka Okul" };
        using (var second = await browser.PostAsync("/api/applications", duplicate))
        {
            var problem = await second.ExpectAsync(HttpStatusCode.BadRequest);
            Assert.True(problem.GetProperty("errors").TryGetProperty("kurumKodu", out _));
        }

        using (var validate = await browser.PostAsync("/api/applications/validate", new { step = 1, form = duplicate }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, validate.StatusCode);
        }

        using var noConsent = await browser.PostAsync("/api/applications", SchoolTestData.Form() with { KvkkAccepted = false });
        Assert.True((await noConsent.ExpectAsync(HttpStatusCode.BadRequest)).GetProperty("errors").TryGetProperty("kvkkAccepted", out _));
    }

    [Fact]
    public async Task Approval_opens_the_school_creates_the_owner_account_and_membership()
    {
        var admin = await factory.CreatePlatformAdminAsync();
        using var adminBrowser = await SignInAdminAsync(admin);
        var form = SchoolTestData.Form();
        var id = await SubmitAsync(form);

        using (var review = await adminBrowser.PostAsync($"/api/admin/applications/{id}/review"))
        {
            Assert.Equal("under_review", (await review.ExpectAsync(HttpStatusCode.OK)).GetProperty("application").Str("status"));
        }

        using (var approve = await adminBrowser.PostAsync($"/api/admin/applications/{id}/approve", new { note = "Uygun" }))
        {
            var result = await approve.ExpectAsync(HttpStatusCode.OK);
            var application = result.GetProperty("application");
            Assert.Equal("active", application.Str("status"));
            Assert.True(result.GetProperty("notificationSent").GetBoolean());
            var history = application.GetProperty("history").EnumerateArray().Select(h => h.Str("toStatus")).ToList();
            Assert.Equal(["received", "under_review", "approved", "active"], history);
            Assert.All(application.GetProperty("history").EnumerateArray().Skip(1), h => Assert.Equal("Platform Yöneticisi", h.Str("changedBy")));
        }

        // A second approval is not possible.
        using (var twice = await adminBrowser.PostAsync($"/api/admin/applications/{id}/approve", new { note = (string?)null }))
        {
            Assert.Equal("invalid_state", await twice.ProblemCodeAsync());
        }

        // Owner account (no password yet) + owner membership + default roles + settings.
        var (userId, hasPassword) = await factory.WithServicesAsync(async services =>
        {
            var user = await services.GetRequiredService<UserManager<ApplicationUser>>().FindByEmailAsync(form.ContactEmail!);
            return (user!.Id, user.PasswordHash is not null);
        });
        Assert.False(hasPassword);
        await factory.WithServicesAsync(async services =>
        {
            var db = services.GetRequiredService<SchoolsDbContext>();
            var school = await db.Schools.SingleAsync(s => s.KurumKodu == form.KurumKodu);
            Assert.Equal(SchoolStatus.Active, school.Status);
            using var scope = services.GetRequiredService<ITenantContext>().BeginSystemScope(school.Id);
            var membership = await db.Memberships.Include(m => m.Roles).ThenInclude(r => r.Role).SingleAsync();
            Assert.Equal(userId, membership.UserId);
            Assert.True(Assert.Single(membership.Roles).Role!.IsOwnerRole);
            Assert.Equal(5, await db.Roles.CountAsync());
            Assert.NotNull(await db.Settings.SingleOrDefaultAsync());
        });

        // The owner activates the account with the emailed link, signs in and lands in the school.
        var token = factory.Mail.LastToken(form.ContactEmail!, "/reset-password");
        Assert.NotNull(token);
        using var owner = factory.CreateBrowser();
        using (var activate = await owner.PostAsync("/api/auth/password/reset", new { token, password = "Okul-sifre-1", passwordConfirm = "Okul-sifre-1" }))
        {
            Assert.Equal(HttpStatusCode.OK, activate.StatusCode);
        }

        Assert.Equal("/dashboard", (await owner.SignInAsync(form.ContactEmail!, "Okul-sifre-1")).Str("redirectUrl"));
    }

    [Fact]
    public async Task Approval_reuses_an_existing_account_instead_of_creating_a_duplicate()
    {
        var existing = await factory.CreateUserWithIdAsync();
        var first = await factory.CreateSchoolAsync(existing);
        var second = await factory.CreateSchoolAsync(existing);

        var accounts = await factory.WithServicesAsync(services =>
            services.GetRequiredService<UserManager<ApplicationUser>>().Users.CountAsync(u => u.Email == existing.Email));
        Assert.Equal(1, accounts);

        using var browser = factory.CreateBrowser();
        Assert.Equal("/select-school", (await browser.SignInAsync(existing.UserName)).Str("redirectUrl"));
        var schools = (await browser.GetJsonAsync("/api/schools/memberships")).GetProperty("schools").EnumerateArray().Select(s => s.Str("name")).ToList();
        Assert.Contains(first.Name, schools);
        Assert.Contains(second.Name, schools);
        Assert.Contains(factory.Mail.To(existing.Email), m => m.TextBody.Contains("mevcut Dersium hesabınıza", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Rejection_is_persisted_and_frees_the_institution_code()
    {
        var admin = await factory.CreatePlatformAdminAsync();
        using var adminBrowser = await SignInAdminAsync(admin);
        var form = SchoolTestData.Form();
        var id = await SubmitAsync(form);

        using (var reject = await adminBrowser.PostAsync($"/api/admin/applications/{id}/reject", new { note = "Belgeler eksik" }))
        {
            var application = (await reject.ExpectAsync(HttpStatusCode.OK)).GetProperty("application");
            Assert.Equal("rejected", application.Str("status"));
            Assert.Equal("Belgeler eksik", application.Str("decisionNote"));
        }

        Assert.Contains(factory.Mail.To(form.ContactEmail!), m => m.TextBody.Contains("Belgeler eksik", StringComparison.Ordinal));
        using (var approve = await adminBrowser.PostAsync($"/api/admin/applications/{id}/approve", new { note = (string?)null }))
        {
            Assert.Equal("invalid_state", await approve.ProblemCodeAsync());
        }

        var schoolCreated = await factory.WithServicesAsync(services =>
            services.GetRequiredService<SchoolsDbContext>().Schools.AnyAsync(s => s.KurumKodu == form.KurumKodu));
        Assert.False(schoolCreated);

        // The same school may apply again after a rejection.
        await SubmitAsync(form with { SubmissionKey = Guid.NewGuid() });
    }

    [Fact]
    public async Task Admin_api_requires_platform_admin_with_two_factor()
    {
        var user = await factory.CreateUserWithIdAsync();
        using var browser = factory.CreateBrowser();
        await browser.SignInAsync(user.UserName);
        var id = await SubmitAsync(SchoolTestData.Form());

        using var list = await browser.GetAsync("/api/admin/applications");
        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
        using var approve = await browser.PostAsync($"/api/admin/applications/{id}/approve", new { note = (string?)null });
        Assert.Equal(HttpStatusCode.Forbidden, approve.StatusCode);
        using var anonymous = factory.CreateBrowser();
        using var anon = await anonymous.GetAsync("/api/admin/applications");
        Assert.Equal(HttpStatusCode.Unauthorized, anon.StatusCode);
    }

    [Fact]
    public async Task Locations_list_contains_all_provinces()
    {
        using var browser = factory.CreateBrowser();
        var provinces = await browser.GetJsonAsync("/api/applications/locations");
        Assert.Equal(81, provinces.GetArrayLength());
        Assert.Equal(973, provinces.EnumerateArray().Sum(p => p.GetProperty("ilceler").GetArrayLength()));
    }

    private async Task<Guid> SubmitAsync(object form)
    {
        using var browser = factory.CreateBrowser();
        using var response = await browser.PostAsync("/api/applications", form);
        var number = (await response.ExpectAsync(HttpStatusCode.OK)).Str("number");
        return await factory.WithServicesAsync(services =>
            services.GetRequiredService<SchoolsDbContext>().Applications.Where(a => a.Number == number).Select(a => a.Id).SingleAsync());
    }

    private async Task<TestBrowser> SignInAdminAsync(TestAdmin admin)
    {
        var browser = factory.CreateBrowser();
        await browser.SignInAsync(admin.User.UserName);
        using var verify = await browser.PostAsync("/api/auth/two-factor", new { code = admin.CurrentCode() });
        await verify.ExpectAsync(HttpStatusCode.OK);
        return browser;
    }

    private static async Task<List<string>> Errors(TestBrowser browser, int step, object form)
    {
        using var response = await browser.PostAsync("/api/applications/validate", new { step, form });
        var problem = await response.ExpectAsync(HttpStatusCode.BadRequest);
        return problem.GetProperty("errors").EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal).ToList();
    }
}
