using Microsoft.Playwright;

namespace SchoolPlatform.Tests.Infrastructure;

/// <summary>
/// Browser tests: the real application on a localhost port (own throw-away database) and a browser
/// installed on the machine, driven by Playwright (no browser download): Microsoft Edge, or Google
/// Chrome when Edge is missing. Env var DERSIUM_TEST_BROWSER ("msedge" / "chrome") forces one.
/// Shared by the "ui" collection, whose tests run one after another.
/// </summary>
public sealed class UiServer : IAsyncLifetime
{
    private IPlaywright? playwright;
    private IBrowser? browser;

    public PlatformApiFactory App { get; } = new(realServer: true);

    public string BaseUrl => App.ServerAddress.ToString().TrimEnd('/');

    public IBrowser Browser => browser ?? throw new InvalidOperationException("Browser not started.");

    public async ValueTask InitializeAsync()
    {
        await App.InitializeAsync();
        playwright = await Playwright.CreateAsync();
        browser = await LaunchAsync(playwright);
        // Same limit as for page actions: the first sign-in on a cold, busy server can take over 5 seconds.
        Assertions.SetDefaultExpectTimeout(10_000);
    }

    private static async Task<IBrowser> LaunchAsync(IPlaywright playwright)
    {
        var forced = Environment.GetEnvironmentVariable("DERSIUM_TEST_BROWSER");
        if (!string.IsNullOrWhiteSpace(forced))
        {
            return await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Channel = forced, Headless = true });
        }

        try
        {
            return await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Channel = "msedge", Headless = true });
        }
        catch (PlaywrightException)
        {
            return await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Channel = "chrome", Headless = true });
        }
    }

    /// <summary>A fresh browser profile (no cookies, no storage) with the given viewport and system theme.</summary>
    public async Task<IPage> NewPageAsync(int width = 1440, int height = 900, ColorScheme colorScheme = ColorScheme.Dark)
    {
        var context = await Browser.NewContextAsync(new BrowserNewContextOptions
        {
            BaseURL = BaseUrl,
            ViewportSize = new ViewportSize { Width = width, Height = height },
            ColorScheme = colorScheme,
            Locale = "tr-TR",
        });
        var page = await context.NewPageAsync();
        page.SetDefaultTimeout(10_000);
        return page;
    }

    public async ValueTask DisposeAsync()
    {
        if (browser is not null)
        {
            await browser.DisposeAsync();
        }

        playwright?.Dispose();
        await App.DisposeAsync();
    }
}

[CollectionDefinition("ui")]
public sealed class UiTestGroup : ICollectionFixture<UiServer>;
