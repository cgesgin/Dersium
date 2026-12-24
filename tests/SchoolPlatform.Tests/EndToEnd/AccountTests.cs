using Microsoft.Playwright;
using SchoolPlatform.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace SchoolPlatform.Tests.EndToEnd;

/// <summary>Sign-in, two-factor, password reset and sign-out in a real browser, plus the signed-in pages' layout.</summary>
[Collection("ui")]
public sealed class AccountTests(UiServer ui)
{
    [Fact]
    public async Task Wrong_password_is_reported_and_sign_out_ends_the_session()
    {
        var user = await ui.App.CreateUserWithIdAsync();
        await ui.App.CreateSchoolAsync(user);
        var page = await ui.NewPageAsync();

        await page.SignInAsync(user.UserName, "Yanlis-sifre-1");
        await Expect(page.Locator("#login-form [data-form-alert]")).ToBeVisibleAsync();
        await Expect(page.Locator("#password")).ToHaveValueAsync(string.Empty);

        await page.SubmitLoginAsync(user.UserName);
        await page.ExpectPathAsync(ui, "/dashboard");
        await Expect(page.Locator("#invitations-section")).ToBeVisibleAsync(); // the panel has finished loading
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await page.Locator("[data-logout]").ClickAsync();
        await page.ExpectPathAsync(ui, "/login");
        await page.GotoAsync("/dashboard");
        await page.ExpectPathAsync(ui, "/login?returnUrl=%2Fdashboard");
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Wrong_two_factor_code_gives_no_session_and_a_recovery_code_works()
    {
        var admin = await ui.App.CreatePlatformAdminAsync();
        var page = await ui.NewPageAsync();
        await page.SignInAsync(admin.User.UserName);
        await page.ExpectPathAsync(ui, "/login/verify");

        var valid = new[] { admin.CurrentCode(-1), admin.CurrentCode(), admin.CurrentCode(1), admin.CurrentCode(2) };
        await page.EnterCodeAsync(new[] { "000000", "111111", "222222", "333333", "444444" }.First(c => !valid.Contains(c)));
        await Expect(page.Locator("#code-fieldset [data-error-for=code], #code-form [data-form-alert]:not([hidden])").First).ToBeVisibleAsync();
        var status = await page.EvaluateAsync<bool>("async () => (await (await fetch('/api/auth/status')).json()).isAuthenticated");
        Assert.False(status);

        await page.Locator("#toggle-recovery").ClickAsync();
        await page.Locator("#recovery-code").FillAsync(admin.RecoveryCodes[0]);
        await page.Locator("#submit-button").ClickAsync();
        await page.ExpectPathAsync(ui, "/hesap");
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Password_reset_signs_out_other_browsers_and_the_link_works_once()
    {
        var user = await ui.App.CreateUserWithIdAsync();
        await ui.App.CreateSchoolAsync(user);
        var oldSession = await ui.OpenDashboardAsync(user);

        var page = await ui.NewPageAsync();
        await page.GotoAsync("/forgot-password");
        await page.Locator("#identifier").FillAsync(user.Email);
        await page.Locator("#submit-button").ClickAsync();
        await Expect(page.Locator("#sent-title")).ToBeVisibleAsync();
        var token = await WaitForTokenAsync(user.Email, "/reset-password");
        var link = $"/reset-password#t={Uri.EscapeDataString(token)}";

        await page.GotoAsync(link);
        await page.Locator("#password").FillAsync("Yeni-sifre-123");
        await page.Locator("#password-confirm").FillAsync("Yeni-sifre-124");
        await page.Locator("#submit-button").ClickAsync();
        await Expect(page.Locator("#password-confirm-error")).ToHaveTextAsync("Şifreler eşleşmiyor.");
        await page.Locator("#password-confirm").FillAsync("Yeni-sifre-123");
        await page.Locator("#submit-button").ClickAsync();
        await Expect(page.Locator("#notice")).ToContainTextAsync("Şifreniz güncellendi");

        await oldSession.ReloadAsync();
        await Expect(oldSession.Locator("#login-form")).ToBeVisibleAsync();
        await page.SubmitLoginAsync(user.UserName, "Yeni-sifre-123");
        await page.ExpectPathAsync(ui, "/dashboard");

        var reuse = await ui.NewPageAsync();
        await reuse.GotoAsync(link);
        await Expect(reuse.Locator("#invalid-title")).ToBeVisibleAsync();
        await reuse.Context.CloseAsync();
        await oldSession.Context.CloseAsync();
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Signed_in_pages_have_no_horizontal_overflow_on_a_phone()
    {
        var user = await ui.App.CreateUserWithIdAsync();
        var owned = await ui.App.CreateSchoolAsync(user);
        var second = await ui.App.CreateSchoolAsync(await ui.App.CreateUserWithIdAsync());
        await ui.App.AddMemberAsync(second.Id, user.Id, "teacher");
        var page = await ui.NewPageAsync(width: 390, height: 844);
        await page.SignInAsync(user.UserName);
        await page.ExpectPathAsync(ui, "/hesap");
        await Expect(page.Locator("#school-list button")).ToHaveCountAsync(2);
        await page.AssertFitsAsync();

        // The owner's panel is the widest one: every section and every management column is shown.
        await page.GetByRole(AriaRole.Button, new() { Name = $"Panele git: {owned.Name}" }).ClickAsync();
        await page.ExpectPathAsync(ui, "/dashboard");
        await Expect(page.Locator("#members-body tr").First).ToBeVisibleAsync();
        await Expect(page.Locator("#invitations-section")).ToBeVisibleAsync();
        await page.AssertFitsAsync();
        await page.Context.CloseAsync();
    }

    /// <summary>The reset email may be sent after the (always identical) response.</summary>
    private async Task<string> WaitForTokenAsync(string email, string path)
    {
        for (var i = 0; i < 100; i++)
        {
            if (ui.App.Mail.LastToken(email, path) is { } token)
            {
                return token;
            }

            await Task.Delay(100);
        }

        Assert.Fail($"No {path} email for the account.");
        return string.Empty;
    }
}
