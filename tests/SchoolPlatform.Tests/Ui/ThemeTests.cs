using Microsoft.Playwright;
using SchoolPlatform.Tests.Infrastructure;

namespace SchoolPlatform.Tests.Ui;

/// <summary>Theme system: default, system preference, manual choice, persistence, no wrong-theme flash.</summary>
[Collection("ui")]
public sealed class ThemeTests(UiServer ui)
{
    private const string DarkBackground = "rgb(8, 9, 10)";
    private const string LightBackground = "rgb(250, 250, 250)";

    private static Task<string?> ThemeAsync(IPage page) =>
        page.EvaluateAsync<string?>("() => document.documentElement.getAttribute('data-theme')");

    private static Task<string> BackgroundAsync(IPage page) =>
        page.EvaluateAsync<string>("() => getComputedStyle(document.body).backgroundColor");

    [Fact]
    public async Task Dark_is_the_default_when_nothing_is_chosen()
    {
        // Current Chromium always reports light or dark (from the machine), so "no preference" is simulated.
        var page = await ui.NewPageAsync();
        await page.AddInitScriptAsync("window.matchMedia = () => ({ matches: false, addEventListener() {} });");
        await page.GotoAsync("/login");

        Assert.Equal("dark", await ThemeAsync(page));
        Assert.Equal(DarkBackground, await BackgroundAsync(page));
        await Assertions.Expect(page.Locator("[data-theme-toggle]")).ToHaveAttributeAsync("aria-label", "Açık temaya geç");
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task System_light_preference_is_followed_until_the_user_chooses()
    {
        var page = await ui.NewPageAsync(colorScheme: ColorScheme.Light);
        await page.GotoAsync("/login");

        Assert.Equal("light", await ThemeAsync(page));
        Assert.Equal(LightBackground, await BackgroundAsync(page));
        await Assertions.Expect(page.Locator("[data-theme-toggle]")).ToHaveAttributeAsync("aria-label", "Koyu temaya geç");
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Manual_choice_persists_across_pages_and_overrides_the_system()
    {
        var page = await ui.NewPageAsync(colorScheme: ColorScheme.Dark);
        await page.GotoAsync("/login");
        await page.Locator("[data-theme-toggle]").ClickAsync();

        Assert.Equal("light", await ThemeAsync(page));
        Assert.Equal(LightBackground, await BackgroundAsync(page));
        Assert.Equal("light", await page.EvaluateAsync<string?>("() => localStorage.getItem('dersium-theme')"));

        // Another page, then a reload: the choice wins over the (dark) system preference.
        await page.GotoAsync("/forgot-password");
        Assert.Equal("light", await ThemeAsync(page));
        await page.ReloadAsync();
        Assert.Equal("light", await ThemeAsync(page));
        await Assertions.Expect(page.Locator("[data-theme-toggle]")).ToHaveAttributeAsync("aria-label", "Koyu temaya geç");

        await page.Locator("[data-theme-toggle]").ClickAsync();
        Assert.Equal("dark", await ThemeAsync(page));
        Assert.Equal(DarkBackground, await BackgroundAsync(page));
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Theme_is_applied_before_the_page_scripts_run()
    {
        // The deferred module script is blocked: the saved theme must still be applied by the
        // blocking <head> script, i.e. before the first paint (no flash of the wrong theme).
        var page = await ui.NewPageAsync(colorScheme: ColorScheme.Dark);
        await page.GotoAsync("/login");
        await page.EvaluateAsync("() => localStorage.setItem('dersium-theme', 'light')");
        await page.RouteAsync("**/js/lib/theme.js", route => route.AbortAsync());
        await page.RouteAsync("**/js/pages/**", route => route.AbortAsync());

        await page.ReloadAsync();

        Assert.Equal("light", await ThemeAsync(page));
        Assert.Equal(LightBackground, await BackgroundAsync(page));

        var order = await page.EvaluateAsync<string[]>(
            "() => [...document.head.querySelectorAll('script[src], link[rel=stylesheet]')].map(e => e.getAttribute('src') || e.getAttribute('href'))");
        Assert.Equal("/js/theme-init.js", order[0]);
        Assert.Equal("/css/app.css", order[1]);
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Pages_load_without_script_errors_or_csp_violations()
    {
        var page = await ui.NewPageAsync();
        var errors = new List<string>();
        page.Console += (_, message) =>
        {
            if (message.Type == "error")
            {
                errors.Add(message.Text);
            }
        };
        page.PageError += (_, error) => errors.Add(error);

        foreach (var path in new[] { "/", "/ozellikler", "/iletisim", "/login", "/forgot-password", "/apply", "/invite", "/kvkk", "/kosullar", "/cerez", "/destek" })
        {
            await page.GotoAsync(path);
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        }

        Assert.Empty(errors);
        await page.Context.CloseAsync();
    }
}
