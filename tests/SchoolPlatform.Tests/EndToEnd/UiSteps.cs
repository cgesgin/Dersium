using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using SchoolPlatform.Modules.Schools.Applications;
using SchoolPlatform.Tests.Infrastructure;

namespace SchoolPlatform.Tests.EndToEnd;

/// <summary>Steps a person performs in the browser, shared by the system tests.</summary>
internal static class UiSteps
{
    public static async Task SignInAsync(this IPage page, string identifier, string password = PlatformApiFactory.TestPassword)
    {
        await page.GotoAsync("/login");
        await page.SubmitLoginAsync(identifier, password);
    }

    /// <summary>Fills in the login form on the current page (keeps its returnUrl).</summary>
    public static async Task SubmitLoginAsync(this IPage page, string identifier, string password = PlatformApiFactory.TestPassword)
    {
        await page.Locator("#identifier").FillAsync(identifier);
        await page.Locator("#password").FillAsync(password);
        await page.Locator("#submit-button").ClickAsync();
    }

    public static async Task EnterCodeAsync(this IPage page, string code)
    {
        await page.Locator(".ds-code-input").First.ClickAsync();
        await page.Keyboard.TypeAsync(code); // the last digit submits the form
    }

    /// <summary>Password + authenticator code, then opens the administration panel.</summary>
    public static async Task<IPage> OpenAdminPanelAsync(this UiServer ui)
    {
        var admin = await ui.App.CreatePlatformAdminAsync();
        var page = await ui.NewPageAsync();
        await page.SignInAsync(admin.User.UserName);
        await page.ExpectPathAsync(ui, "/login/verify");
        await page.EnterCodeAsync(admin.CurrentCode());
        await page.ExpectPathAsync(ui, "/hesap");
        await page.Locator("#platform-block a[href='/admin']").ClickAsync();
        await page.ExpectPathAsync(ui, "/admin");
        return page;
    }

    public static async Task<IPage> OpenAccountAsync(this UiServer ui, TestUser user)
    {
        var page = await ui.NewPageAsync();
        await page.SignInAsync(user.UserName);
        await page.ExpectPathAsync(ui, "/hesap");
        return page;
    }

    public static Task ExpectPathAsync(this IPage page, UiServer ui, string path) =>
        Assertions.Expect(page).ToHaveURLAsync(ui.BaseUrl + path);

    public static async Task<string> SubmitApplicationAsync(this UiServer ui, ApplicationForm form) =>
        await ui.App.WithServicesAsync(async services =>
        {
            var outcome = await services.GetRequiredService<ApplicationService>().SubmitAsync(form);
            Assert.NotNull(outcome.Application);
            return outcome.Application.Number;
        });

    public static ILocator Row(this IPage page, string bodyId, string text) =>
        page.Locator($"#{bodyId} tr").Filter(new LocatorFilterOptions { HasText = text });

    public static ILocator Button(this ILocator scope, string name) =>
        scope.GetByRole(AriaRole.Button, new() { Name = name });

    /// <summary>Answers the confirmation dialog that an action opened.</summary>
    public static async Task AnswerDialogAsync(this IPage page, bool accept)
    {
        await page.Locator(accept ? "dialog[open] [data-dialog-confirm]" : "dialog[open] [data-dialog-cancel]").ClickAsync();
        await Assertions.Expect(page.Locator("dialog[open]")).ToHaveCountAsync(0);
    }

    /// <summary>Names the widest elements that stick out, so a failure points at the cause.</summary>
    public static async Task AssertFitsAsync(this IPage page)
    {
        var overflowing = await page.EvaluateAsync<string[]>("""
            () => {
              const width = document.documentElement.clientWidth;
              if (document.documentElement.scrollWidth <= width) return [];
              return [...document.querySelectorAll('body *')]
                .filter((e) => e.getBoundingClientRect().right > width + 1 && !e.closest('.ds-table-wrap > *'))
                .map((e) => `${e.tagName.toLowerCase()}#${e.id}.${e.className} → ${Math.round(e.getBoundingClientRect().right)}px`);
            }
            """);
        Assert.True(overflowing.Length == 0, $"{page.Url} @ 390px taşıyor: {string.Join("; ", overflowing)}");
        Assert.False(await page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth > document.documentElement.clientWidth"), $"{page.Url} @ 390px taşıyor.");
    }
}
