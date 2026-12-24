using Microsoft.Playwright;
using SchoolPlatform.Modules.Authentication.TwoFactor;
using SchoolPlatform.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace SchoolPlatform.Tests.EndToEnd;

/// <summary>The account portal in a real browser.</summary>
[Collection("ui")]
public sealed class AccountPortalUiTests(UiServer ui)
{
    private static readonly string[] Pages = ["/hesap", "/hesap/okullar", "/hesap/basvurular", "/hesap/profil", "/hesap/guvenlik", "/hesap/iletisim"];

    [Fact]
    public async Task User_without_a_school_sees_what_to_do_next()
    {
        var (_, page) = await SignedInAsync("Ece Kaya");

        await Expect(page.Locator("#user-name")).ToHaveTextAsync("Ece Kaya");
        await Expect(page.Locator("#empty-state a[href='/apply']")).ToBeVisibleAsync();
        await Expect(page.Locator("[data-theme-toggle]")).ToBeVisibleAsync();
        await Expect(page.Locator(".ds-account-nav [aria-current=page]")).ToHaveTextAsync("Genel bakış");
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Every_page_fits_a_phone_and_reports_no_browser_error()
    {
        var user = await ui.App.CreateUserWithIdAsync(displayName: "Mehmet Alperen Karaosmanoğlu");
        var school = await ui.App.CreateSchoolAsync(user);
        var second = await ui.App.CreateSchoolAsync(await ui.App.CreateUserWithIdAsync());
        await ui.App.AddMemberAsync(second.Id, user.Id, "teacher");
        await ui.SubmitApplicationAsync(SchoolTestData.Form(user.Email));
        var page = await ui.NewPageAsync(width: 390, height: 844);
        var errors = new List<string>();
        page.Console += (_, message) => { if (message.Type == "error") { errors.Add(message.Text); } };
        page.PageError += (_, error) => errors.Add(error);
        await page.SignInAsync(user.UserName);
        await page.ExpectPathAsync(ui, "/hesap");

        foreach (var path in Pages)
        {
            await page.GotoAsync(path);
            await Expect(page.Locator("#user-name")).ToHaveTextAsync("Mehmet Alperen Karaosmanoğlu");
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            await page.AssertFitsAsync();
            Assert.Equal(1, await page.Locator("h1").CountAsync());
            foreach (var tab in await page.Locator("[role=tab]:visible").AllAsync())
            {
                await tab.ClickAsync();
                await page.AssertFitsAsync();
            }
        }

        Assert.Empty(errors);
        Assert.NotEmpty(school.Name);
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Invitations_are_declined_and_accepted_from_the_portal()
    {
        var (user, page) = await SignedInAsync("Selin Er", emailConfirmed: true);
        var unwanted = await InviteAsync(user);
        var wanted = await InviteAsync(user);
        page.AnswerDialogs(accept: true);

        await page.GotoAsync("/hesap/okullar");
        await page.Tab("Davetler (2)").ClickAsync();
        await Expect(page.Locator("#invitation-list li")).ToHaveCountAsync(2);
        await page.Locator("#invitation-list li").Filter(new() { HasText = unwanted.Name }).Button("Reddet").ClickAsync();
        await Expect(page.Locator("#invitation-list li")).ToHaveCountAsync(1);
        await page.GotoAsync("/hesap");
        await page.Locator("#invitation-list li").Filter(new() { HasText = wanted.Name }).Button("Kabul et").ClickAsync();

        await page.ExpectPathAsync(ui, "/dashboard");
        await Expect(page.Locator("#school-title")).ToHaveTextAsync(wanted.Name);
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Own_application_shows_its_status()
    {
        var (user, page) = await SignedInAsync("Umut Şen", emailConfirmed: true);
        var number = await ui.SubmitApplicationAsync(SchoolTestData.Form(user.Email));

        await page.GotoAsync("/hesap/basvurular");

        await Expect(page.Locator("#application-list")).ToContainTextAsync(number);
        await Expect(page.Locator("#application-list")).ToContainTextAsync("Alındı");
        await Expect(page.Locator("#application-list [data-state=done]")).ToHaveCountAsync(1);
        await Expect(page.Tab("Devam eden (1)")).ToHaveAttributeAsync("aria-selected", "true");
        await page.Tab("Geçmiş").ClickAsync();
        await Expect(page.Locator("#past-empty")).ToBeVisibleAsync();
        await page.GotoAsync("/hesap");
        await Expect(page.Locator("#application-progress")).ToContainTextAsync("Adım 1 / 4");
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Profile_and_contact_details_are_saved()
    {
        var (user, page) = await SignedInAsync("Ayşe Yılmaz");

        await page.GotoAsync("/hesap/profil");
        await Expect(page.Locator("#given-name")).ToHaveValueAsync("Ayşe");
        await page.Locator("#family-name").FillAsync("");
        await page.Locator("#profile-form [type=submit]").ClickAsync();
        await Expect(page.Locator("#family-name-error")).ToHaveTextAsync("Soyadınızı girin.");
        await page.Locator("#family-name").FillAsync("Demir");
        await page.Locator("#profile-form [type=submit]").ClickAsync();
        await Expect(page.Locator("#saved")).ToBeVisibleAsync();
        await Expect(page.Locator("#user-name")).ToHaveTextAsync("Ayşe Demir");

        await page.GotoAsync("/hesap/iletisim");
        await Expect(page.Locator("#email")).ToHaveTextAsync(user.Email);
        await Expect(page.Locator("#email-state")).ToHaveTextAsync("Doğrulanmadı");
        await page.Tab("Telefon").ClickAsync();
        await page.Locator("#phone").FillAsync("5321234567");
        await page.Locator("#phone-form [type=submit]").ClickAsync();
        await Expect(page.Locator("#phone-saved")).ToBeVisibleAsync();
        await page.Tab("Bildirimler").ClickAsync();
        await Expect(page.Locator("#security-alerts")).ToBeCheckedAsync();
        await page.Locator("#security-alerts").UncheckAsync();
        await page.Locator("#alerts-form [type=submit]").ClickAsync();
        await Expect(page.Locator("#alerts-saved")).ToBeVisibleAsync();
        await page.ReloadAsync();
        await Expect(page.Locator("#phone")).ToHaveValueAsync("0532 123 45 67");
        await Expect(page.Locator("#security-alerts")).Not.ToBeCheckedAsync();
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Password_change_and_session_list()
    {
        var (user, page) = await SignedInAsync("Oturum Deneme");
        var second = await ui.NewPageAsync();
        await second.SignInAsync(user.UserName);
        await second.ExpectPathAsync(ui, "/hesap");
        page.AnswerDialogs(accept: true);

        await page.GotoAsync("/hesap/guvenlik#oturumlar");
        await Expect(page.Locator("#session-list li")).ToHaveCountAsync(2);
        await Expect(page.Locator("#session-list li").First).ToContainTextAsync("Bu cihaz");
        await page.Locator("#session-list li").Nth(1).Button("Oturumu kapat").ClickAsync();
        await Expect(page.Locator("#session-list li")).ToHaveCountAsync(1);
        await second.ReloadAsync();
        await Expect(second.Locator("#login-form")).ToBeVisibleAsync();

        await page.Tab("Şifre").ClickAsync();
        await page.Locator("#current-password").FillAsync("Yanlis-sifre-1");
        await page.Locator("#new-password").FillAsync("Yepyeni-sifre-1");
        await page.Locator("#new-password-confirm").FillAsync("Yepyeni-sifre-1");
        await page.Locator("#password-form [type=submit]").ClickAsync();
        await Expect(page.Locator("#current-password-error")).ToHaveTextAsync("Mevcut şifreniz hatalı.");
        await page.Locator("#current-password").FillAsync(PlatformApiFactory.TestPassword);
        await page.Locator("#password-form [type=submit]").ClickAsync();
        await Expect(page.Locator("#password-saved")).ToBeVisibleAsync();

        await page.ReloadAsync(); // this browser stays signed in
        await Expect(page.Locator("#session-list li")).ToHaveCountAsync(1);
        await second.SubmitLoginAsync(user.UserName, "Yepyeni-sifre-1");
        await second.ExpectPathAsync(ui, "/hesap");
        await second.Context.CloseAsync();
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Two_factor_is_set_up_used_and_turned_off()
    {
        var (user, page) = await SignedInAsync("Kod Deneme");
        page.AnswerDialogs(accept: true);
        await page.GotoAsync("/hesap/guvenlik");
        await page.Tab("İki aşamalı doğrulama").ClickAsync();
        await page.Locator("#two-factor-password").FillAsync(PlatformApiFactory.TestPassword);
        await page.Locator("#two-factor-start [type=submit]").ClickAsync();
        await Expect(page.Locator("#two-factor-qr svg")).ToBeVisibleAsync();
        var key = (await page.Locator("#two-factor-key").InnerTextAsync()).Replace(" ", string.Empty, StringComparison.Ordinal);
        var secret = Totp.FromBase32(key);
        var step = Totp.TimeStep(DateTimeOffset.UtcNow);

        await page.Locator("#two-factor-code").FillAsync(Totp.Compute(secret, step));
        await page.Locator("#two-factor-confirm [type=submit]").ClickAsync();
        await Expect(page.Locator("#recovery-codes li")).ToHaveCountAsync(10);
        var recovery = await page.Locator("#recovery-codes li").First.InnerTextAsync();
        await page.Locator("#recovery-done").ClickAsync();
        await Expect(page.Locator("#two-factor-state")).ToContainTextAsync("Açık");
        await Expect(page.Locator("#recovery-codes li")).ToHaveCountAsync(0);

        var next = await ui.NewPageAsync();
        await next.SignInAsync(user.UserName);
        await next.ExpectPathAsync(ui, "/login/verify");
        await next.EnterCodeAsync(Totp.Compute(secret, step + 1));
        await next.ExpectPathAsync(ui, "/hesap");

        await page.Locator("#two-factor-manage-code").FillAsync(recovery);
        await page.Locator("#two-factor-disable").ClickAsync();
        await Expect(page.Locator("#two-factor-state")).ToContainTextAsync("Kapalı");
        await next.Context.CloseAsync();
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Overview_shows_everything_at_once_on_a_wide_screen()
    {
        var (user, page) = await SignedInAsync("İpek Işık", emailConfirmed: true);
        var invited = await InviteAsync(user);
        await page.ReloadAsync();

        await Expect(page.Locator("#page-title")).ToHaveTextAsync("Hoş geldiniz, İpek");
        await Expect(page.Locator(".ds-app-header .ds-avatar")).ToHaveTextAsync("İI");
        await Expect(page.Locator("[role=tablist]")).ToBeHiddenAsync();
        await Expect(page.Locator("#invitation-list")).ToContainTextAsync(invited.Name);
        await Expect(page.Locator("#application-empty")).ToBeVisibleAsync();
        await Expect(page.Locator("#settings-links a[href='/hesap/guvenlik']")).ToBeVisibleAsync();
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Overview_is_split_into_tabs_on_a_phone()
    {
        var user = await ui.App.CreateUserWithIdAsync(displayName: "Mobil Kişi");
        await ui.App.ConfirmEmailAsync(user);
        var invited = await InviteAsync(user);
        var page = await ui.NewPageAsync(width: 390, height: 844);
        await page.SignInAsync(user.UserName);
        await page.ExpectPathAsync(ui, "/hesap");

        await Expect(page.Tab("Başlarken")).ToHaveAttributeAsync("aria-selected", "true");
        await Expect(page.Locator("#empty-state")).ToBeVisibleAsync();
        await Expect(page.Locator("#invitation-list")).ToBeHiddenAsync();
        await page.Tab("Davetler (1)").ClickAsync();
        await Expect(page.Locator("#invitation-list")).ToContainTextAsync(invited.Name);
        await Expect(page.Locator("#empty-state")).ToBeHiddenAsync();
        await page.Locator("[data-logout]:visible").ClickAsync();
        await Expect(page.Locator("#login-form")).ToBeVisibleAsync();
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Tabs_work_with_the_keyboard_and_survive_a_reload()
    {
        var (_, page) = await SignedInAsync("Klavye Kişi");
        await page.GotoAsync("/hesap/guvenlik");

        await page.Tab("Şifre").FocusAsync();
        await page.Keyboard.PressAsync("ArrowRight");
        await Expect(page.Tab("İki aşamalı doğrulama")).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("End");
        await Expect(page.Tab("Oturumlar")).ToHaveAttributeAsync("aria-selected", "true");
        await Expect(page.Locator("#session-list")).ToBeVisibleAsync();
        await Expect(page.Locator("#password-form")).ToBeHiddenAsync();

        await page.ReloadAsync();
        await Expect(page.Locator("#session-list")).ToBeVisibleAsync();
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Long_session_list_is_paged()
    {
        var (user, page) = await SignedInAsync("Çok Oturum");
        for (var i = 0; i < 5; i++)
        {
            var other = await ui.NewPageAsync();
            await other.SignInAsync(user.UserName);
            await other.ExpectPathAsync(ui, "/hesap");
            await other.Context.CloseAsync();
        }

        await page.GotoAsync("/hesap/guvenlik#oturumlar");
        await Expect(page.Locator("#session-list li")).ToHaveCountAsync(5);
        await Expect(page.Locator("#session-pager")).ToContainTextAsync("6 oturumdan 1–5 arası");
        await page.Locator("#session-pager").Button("Sonraki").ClickAsync();
        await Expect(page.Locator("#session-list li")).ToHaveCountAsync(1);
        await Expect(page.Locator("#session-pager")).ToContainTextAsync("6 oturumdan 6–6 arası");
        await page.Context.CloseAsync();
    }

    private async Task<(TestUser User, IPage Page)> SignedInAsync(string displayName, bool emailConfirmed = false)
    {
        var user = await ui.App.CreateUserWithIdAsync(displayName: displayName);
        if (emailConfirmed)
        {
            await ui.App.ConfirmEmailAsync(user);
        }

        var page = await ui.NewPageAsync();
        await page.SignInAsync(user.UserName);
        await page.ExpectPathAsync(ui, "/hesap");
        return (user, page);
    }

    private async Task<TestSchool> InviteAsync(TestUser user)
    {
        var owner = await ui.App.CreateUserWithIdAsync();
        var school = await ui.App.CreateSchoolAsync(owner);
        await ui.App.InviteAsync(school, user.Email, "teacher");
        return school;
    }
}
