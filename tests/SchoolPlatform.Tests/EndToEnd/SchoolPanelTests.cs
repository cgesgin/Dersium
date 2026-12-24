using Microsoft.Playwright;
using SchoolPlatform.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace SchoolPlatform.Tests.EndToEnd;

/// <summary>The school panel in a real browser: roles, members, switching schools, joining with an existing account.</summary>
[Collection("ui")]
public sealed class SchoolPanelTests(UiServer ui)
{
    [Fact]
    public async Task Owner_creates_a_role_and_its_permission_reaches_the_member()
    {
        var (school, owner) = await SchoolAsync();
        var member = await ui.App.CreateUserWithIdAsync(displayName: "Elif Demir");
        await ui.App.AddMemberAsync(school.Id, member.Id, "teacher");
        var memberPage = await ui.OpenDashboardAsync(member);
        await Expect(memberPage.Row("members-body", "Elif Demir")).ToHaveCountAsync(1);
        await Expect(memberPage.Locator("#invitations-section")).ToBeHiddenAsync();

        var page = await ui.OpenDashboardAsync(owner);
        page.AnswerDialogs(accept: true);
        await page.Locator("#role-name").FillAsync("Kayıt sorumlusu");
        await page.Locator("#role-permissions label").Filter(new() { HasText = "Davet gönderme" }).GetByRole(AriaRole.Checkbox).CheckAsync();
        await page.Locator("#role-submit").ClickAsync();
        await Expect(page.Row("roles-body", "Kayıt sorumlusu")).ToContainTextAsync("Davet gönderme");

        // Assign it next to the teacher role.
        var row = page.Row("members-body", "Elif Demir");
        await row.GetByText("Rolleri düzenle").ClickAsync();
        await row.GetByLabel("Kayıt sorumlusu").CheckAsync();
        await row.Button("Kaydet").ClickAsync();
        await Expect(row.Locator("td").Nth(3)).ToContainTextAsync("Kayıt sorumlusu");
        await memberPage.ReloadAsync();
        await Expect(memberPage.Locator("#invitations-section")).ToBeVisibleAsync();

        // Rename it; a role in use cannot be deleted.
        await page.Row("roles-body", "Kayıt sorumlusu").Button("düzenle").ClickAsync();
        await page.Locator("#role-name").FillAsync("Kayıt birimi");
        await page.Locator("#role-submit").ClickAsync();
        await Expect(page.Row("roles-body", "Kayıt birimi")).ToContainTextAsync("Davet gönderme");
        await page.Row("roles-body", "Kayıt birimi").Button("sil").ClickAsync();
        await Expect(page.Locator("#roles-alert")).ToBeVisibleAsync();
        await Expect(page.Row("roles-body", "Kayıt birimi")).ToHaveCountAsync(1);
        await memberPage.Context.CloseAsync();
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Suspended_member_loses_the_school_until_reactivated()
    {
        var (school, owner) = await SchoolAsync();
        var member = await ui.App.CreateUserWithIdAsync(displayName: "Can Aydın");
        await ui.App.AddMemberAsync(school.Id, member.Id, "teacher");
        var memberPage = await ui.OpenDashboardAsync(member);
        var page = await ui.OpenDashboardAsync(owner);
        page.AnswerDialogs(accept: true);
        var row = page.Row("members-body", "Can Aydın");

        await row.Button("Askıya al").ClickAsync();
        await Expect(row).ToContainTextAsync("Askıya alındı");
        await memberPage.ReloadAsync();
        await memberPage.ExpectPathAsync(ui, "/no-school");

        await row.Button("Yeniden etkinleştir").ClickAsync();
        await Expect(row).ToContainTextAsync("Etkin");
        await memberPage.GotoAsync("/select-school");
        await memberPage.GetByRole(AriaRole.Button, new() { Name = $"{school.Name} okulunu seç" }).ClickAsync();
        await memberPage.ExpectPathAsync(ui, "/dashboard");
        await memberPage.Context.CloseAsync();
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task User_with_two_schools_switches_and_sees_only_the_active_school()
    {
        var user = await ui.App.CreateUserWithIdAsync(displayName: "Deniz Ak");
        var first = await ui.App.CreateSchoolAsync(await ui.App.CreateUserWithIdAsync(displayName: "Birinci Müdür"));
        var second = await ui.App.CreateSchoolAsync(await ui.App.CreateUserWithIdAsync(displayName: "İkinci Müdür"));
        await ui.App.AddMemberAsync(first.Id, user.Id, "teacher");
        await ui.App.AddMemberAsync(second.Id, user.Id, "staff");

        var page = await ui.NewPageAsync();
        await page.SignInAsync(user.Email);
        await page.ExpectPathAsync(ui, "/select-school");
        await page.GetByRole(AriaRole.Button, new() { Name = $"{first.Name} okulunu seç" }).ClickAsync();
        await Expect(page.Locator("#school-title")).ToHaveTextAsync(first.Name);
        await Expect(page.Row("members-body", "Birinci Müdür")).ToHaveCountAsync(1);
        await Expect(page.Row("members-body", "İkinci Müdür")).ToHaveCountAsync(0);

        await page.Locator("#switch-link a").ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = $"{second.Name} okulunu seç" }).ClickAsync();
        await Expect(page.Locator("#school-title")).ToHaveTextAsync(second.Name);
        await Expect(page.Locator("#role-line")).ToContainTextAsync("Personel");
        await Expect(page.Row("members-body", "İkinci Müdür")).ToHaveCountAsync(1);
        await Expect(page.Row("members-body", "Birinci Müdür")).ToHaveCountAsync(0);
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Existing_account_signs_in_from_the_invitation_and_joins()
    {
        var (school, owner) = await SchoolAsync();
        var existing = await ui.App.CreateUserWithIdAsync(displayName: "Seda Er");
        var ownerPage = await ui.OpenDashboardAsync(owner);
        await ownerPage.Locator("#invite-email").FillAsync(existing.Email);
        await ownerPage.Locator("#invite-role").SelectOptionAsync(new SelectOptionValue { Label = "Personel" });
        await ownerPage.Locator("#invite-form button[type=submit]").ClickAsync();
        await Expect(ownerPage.Locator("#invite-success")).ToBeVisibleAsync();
        await ownerPage.Context.CloseAsync();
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
        await page.ExpectPathAsync(ui, "/dashboard");
        await Expect(page.Locator("#school-title")).ToHaveTextAsync(school.Name);
        await Expect(page.Locator("#role-line")).ToContainTextAsync("Personel");
        await page.Context.CloseAsync();
    }

    private async Task<(TestSchool School, TestUser Owner)> SchoolAsync()
    {
        var owner = await ui.App.CreateUserWithIdAsync(displayName: "Okul Sahibi");
        return (await ui.App.CreateSchoolAsync(owner), owner);
    }
}
