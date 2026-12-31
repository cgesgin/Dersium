using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using SchoolPlatform.Modules.Schools.Domain;
using SchoolPlatform.Modules.Schools.Persistence;
using SchoolPlatform.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace SchoolPlatform.Tests.EndToEnd;

/// <summary>
/// The whole chain in a real browser: application → review by the platform administrator (2FA) →
/// owner activation → invitation → new member.
/// </summary>
[Collection("ui")]
public sealed class SchoolOnboardingTests(UiServer ui)
{
    private const string OwnerPassword = "Okul-sifre-1";
    private const string TeacherPassword = "Ogretmen-sifre-1";

    [Fact]
    public async Task School_goes_from_application_to_an_invited_teacher()
    {
        var form = SchoolTestData.Form();

        // 1. A visitor applies.
        var visitor = await ui.NewPageAsync();
        await visitor.GotoAsync("/apply");
        await FillSchoolStepAsync(visitor, form.SchoolName!, form.KurumKodu!);
        await visitor.Locator("#il").SelectOptionAsync("Ankara");
        await visitor.Locator("#ilce").SelectOptionAsync("Çankaya");
        await visitor.Locator("#address").FillAsync(form.Address!);
        await visitor.Locator("[data-step-form='2'] button[type=submit]").ClickAsync();
        await visitor.Locator("#contactFullName").FillAsync("Ayşe Yılmaz");
        await visitor.Locator("#contactTitle").FillAsync("Okul müdürü");
        await visitor.Locator("#contactEmail").FillAsync(form.ContactEmail!);
        await visitor.Locator("#contactPhone").FillAsync("05321234567");
        await visitor.Locator("[data-step-form='3'] button[type=submit]").ClickAsync();

        await Expect(visitor.Locator("[data-review=schoolName]")).ToHaveTextAsync(form.SchoolName!);
        await Expect(visitor.Locator("[data-review=place]")).ToHaveTextAsync("Ankara / Çankaya");
        await Expect(visitor.Locator("[data-review=contactPhone]")).ToHaveTextAsync("0532 123 45 67");
        await visitor.Locator("#kvkkAccepted").CheckAsync();
        await visitor.Locator("[data-step-form='4'] button[type=submit]").ClickAsync();
        await Expect(visitor.Locator("#h-step5")).ToBeVisibleAsync();
        var number = await visitor.Locator("#application-number").InnerTextAsync();
        Assert.Matches(@"^BSV-\d{4}-\d{6}$", number);
        await visitor.Context.CloseAsync();

        // 2. The platform administrator approves it.
        var admin = await ui.OpenAdminPanelAsync();
        await admin.Row("applications-body", number).Button("incele").ClickAsync();
        await Expect(admin.Locator("#detail-fields")).ToContainTextAsync("Ayşe Yılmaz");
        await admin.Locator("[data-action=approve]").ClickAsync();
        await admin.AnswerDialogAsync(accept: true);
        await Expect(admin.Locator("#decision-success")).ToHaveTextAsync("Başvuru onaylandı ve okul açıldı.");
        await Expect(admin.Locator("#detail-history li")).ToHaveCountAsync(3); // received, approved, active
        await Expect(admin.Row("applications-body", number)).ToHaveCountAsync(0); // no longer "Yeni"
        await admin.Locator("[data-filter=active]").ClickAsync();
        await Expect(admin.Row("applications-body", number)).ToHaveCountAsync(1);
        await admin.Context.CloseAsync();

        // 3. The owner sets a password with the emailed link and opens the school.
        var activation = ui.App.Mail.LastToken(form.ContactEmail!, "/reset-password");
        Assert.NotNull(activation);
        var owner = await ui.NewPageAsync();
        await owner.GotoAsync($"/reset-password#t={Uri.EscapeDataString(activation)}");
        await owner.Locator("#password").FillAsync(OwnerPassword);
        await owner.Locator("#password-confirm").FillAsync(OwnerPassword);
        await owner.Locator("#submit-button").ClickAsync();
        await owner.ExpectPathAsync(ui, "/login?reset=1");
        await owner.SubmitLoginAsync(form.ContactEmail!, OwnerPassword);
        await owner.ExpectPathAsync(ui, "/hesap");
        await Expect(owner.Locator("#school-list li")).ToContainTextAsync(form.SchoolName!);
        await Expect(owner.Locator("#school-list li")).ToContainTextAsync("Ana yönetici");
        await owner.Context.CloseAsync();

        // 4. A teacher is invited (there is no school panel yet, so not through the browser).
        var teacherEmail = $"ogretmen_{Guid.NewGuid():N}@example.test";
        var school = await ui.App.WithServicesAsync(services => services.GetRequiredService<SchoolsDbContext>()
            .Schools.AsNoTracking().SingleAsync(s => s.KurumKodu == form.KurumKodu));
        var inviter = await ui.App.CreateUserWithIdAsync(displayName: "Ayşe Yılmaz");
        await ui.App.InviteAsync(new TestSchool(school.Id, school.Name, school.KurumKodu, inviter.Id), teacherEmail, "teacher");

        // 5. The teacher creates an account from the invitation and lands in the school.
        var invitation = ui.App.Mail.LastToken(teacherEmail, "/invite");
        Assert.NotNull(invitation);
        var teacher = await ui.NewPageAsync();
        await teacher.GotoAsync($"/invite#t={Uri.EscapeDataString(invitation)}");
        await Expect(teacher.Locator("#school-name")).ToHaveTextAsync(form.SchoolName!);
        await Expect(teacher.Locator("#email")).ToHaveValueAsync(teacherEmail);
        await teacher.ExpectPathAsync(ui, "/invite"); // the token left the address bar
        await teacher.Locator("#fullName").FillAsync("Mert Kaya");
        await teacher.Locator("#userName").FillAsync($"mert_{Guid.NewGuid():N}"[..16]);
        await teacher.Locator("#details-form button[type=submit]").ClickAsync();
        await teacher.Locator("#password").FillAsync(TeacherPassword);
        await teacher.Locator("#passwordConfirm").FillAsync(TeacherPassword);
        await teacher.Locator("#termsAccepted").CheckAsync();
        await teacher.Locator("#password-form button[type=submit]").ClickAsync();
        await teacher.ExpectPathAsync(ui, "/hesap");
        await Expect(teacher.Locator("#school-list li")).ToContainTextAsync(form.SchoolName!);
        await Expect(teacher.Locator("#school-list li")).ToContainTextAsync("Öğretmen");
        await teacher.Context.CloseAsync();
    }

    [Fact]
    public async Task Existing_account_signs_in_from_the_invitation_and_joins()
    {
        var school = await ui.App.CreateSchoolAsync(await ui.App.CreateUserWithIdAsync(displayName: "Okul Sahibi"));
        var existing = await ui.App.CreateUserWithIdAsync(displayName: "Seda Er");
        await ui.App.InviteAsync(school, existing.Email, "staff");
        var token = ui.App.Mail.LastToken(existing.Email, "/invite");
        Assert.NotNull(token);

        var page = await ui.NewPageAsync();
        await page.GotoAsync($"/invite#t={Uri.EscapeDataString(token)}");
        await Expect(page.Locator("#accept-button")).ToHaveTextAsync("Giriş yap ve katıl");
        await page.Locator("#accept-button").ClickAsync();
        await Expect(page.Locator("#login-form")).ToBeVisibleAsync();
        await page.SubmitLoginAsync(existing.UserName);

        await Expect(page.Locator("#accept-button")).ToHaveTextAsync("Okula katıl"); // back on the invitation
        await page.Locator("#accept-button").ClickAsync();
        await page.ExpectPathAsync(ui, "/hesap");
        await Expect(page.Locator("#school-list li")).ToContainTextAsync(school.Name);
        await Expect(page.Locator("#school-list li")).ToContainTextAsync("Personel");
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Administrator_rejects_an_application_only_after_confirming()
    {
        var form = SchoolTestData.Form();
        var number = await ui.SubmitApplicationAsync(form);
        var page = await ui.OpenAdminPanelAsync();
        await page.Row("applications-body", number).Button("incele").ClickAsync();
        await page.Locator("#decision-note").FillAsync("Kurum belgesi eksik.");

        // Dismissing the confirmation changes nothing.
        await page.Locator("[data-action=reject]").ClickAsync();
        await page.AnswerDialogAsync(accept: false);
        Assert.Equal(ApplicationStatus.Received, await StatusAsync(number));

        await page.Locator("[data-action=reject]").ClickAsync();
        await page.AnswerDialogAsync(accept: true);
        await Expect(page.Locator("#decision-success")).ToHaveTextAsync("Başvuru reddedildi.");
        await Expect(page.Locator("#detail-fields")).ToContainTextAsync("Kurum belgesi eksik.");
        await page.Locator("[data-filter=rejected]").ClickAsync();
        await Expect(page.Row("applications-body", number)).ToContainTextAsync("Reddedildi");

        Assert.Equal(ApplicationStatus.Rejected, await StatusAsync(number));
        Assert.Contains(ui.App.Mail.To(form.ContactEmail!), m => m.TextBody.Contains("Kurum belgesi eksik.", StringComparison.Ordinal));
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Application_draft_survives_a_reload_and_can_be_edited_from_the_review()
    {
        var page = await ui.NewPageAsync();
        await page.GotoAsync("/apply");
        await page.Locator("[data-step-form='1'] button[type=submit]").ClickAsync();
        await Expect(page.Locator("#schoolName")).ToHaveAttributeAsync("aria-invalid", "true");

        await FillSchoolStepAsync(page, "Taslak Okulu", SchoolTestData.NewKurumKodu());
        await Expect(page.Locator("#h-step2")).ToBeVisibleAsync();
        await page.ReloadAsync();
        await Expect(page.Locator("#h-step2")).ToBeVisibleAsync();

        await page.Locator("#il").SelectOptionAsync("İstanbul");
        await page.Locator("#ilce").SelectOptionAsync("Kadıköy");
        await page.Locator("#address").FillAsync("Moda Caddesi No: 10, Kadıköy");
        await page.Locator("[data-step-form='2'] button[type=submit]").ClickAsync();
        await page.Locator("#contactFullName").FillAsync("Ayşe Yılmaz");
        await page.Locator("#contactTitle").FillAsync("Müdür");
        await page.Locator("#contactEmail").FillAsync($"taslak_{Guid.NewGuid():N}@example.test");
        await page.Locator("#contactPhone").FillAsync("0532 123 45 67");
        await page.Locator("[data-step-form='3'] button[type=submit]").ClickAsync();
        await Expect(page.Locator("[data-review=schoolName]")).ToHaveTextAsync("Taslak Okulu");

        await page.Locator("[data-edit='1']").ClickAsync();
        await Expect(page.Locator("#schoolName")).ToHaveValueAsync("Taslak Okulu");
        await page.Locator("#schoolName").FillAsync("Düzeltilmiş Okul");
        await page.Locator("[data-step-form='1'] button[type=submit]").ClickAsync();
        await Expect(page.Locator("[data-review=schoolName]")).ToHaveTextAsync("Düzeltilmiş Okul");
        await Expect(page.Locator("[data-review=place]")).ToHaveTextAsync("İstanbul / Kadıköy");

        // Consent is required before anything is sent.
        await page.Locator("[data-step-form='4'] button[type=submit]").ClickAsync();
        await Expect(page.Locator("#kvkkAccepted-error")).ToBeVisibleAsync();
        await Expect(page.Locator("#h-step5")).ToBeHiddenAsync();
        await page.Context.CloseAsync();
    }

    private static async Task FillSchoolStepAsync(IPage page, string name, string kurumKodu)
    {
        await page.Locator("#schoolName").FillAsync(name);
        await page.Locator("#level").SelectOptionAsync("lise");
        await page.Locator("#kurumKodu").FillAsync(kurumKodu);
        await page.Locator("[data-step-form='1'] button[type=submit]").ClickAsync();
    }

    private Task<ApplicationStatus> StatusAsync(string number) =>
        ui.App.WithServicesAsync(services => services.GetRequiredService<SchoolsDbContext>()
            .Applications.AsNoTracking().Where(a => a.Number == number).Select(a => a.Status).SingleAsync());
}
