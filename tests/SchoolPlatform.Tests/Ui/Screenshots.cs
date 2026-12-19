using Microsoft.Playwright;
using SchoolPlatform.Tests.Infrastructure;

namespace SchoolPlatform.Tests.Ui;

/// <summary>
/// Not a check: captures full-page screenshots (1440 and 390 px, both themes) for side-by-side
/// comparison with the design artboards. Runs only when asked for:
///   set DERSIUM_SCREENSHOTS=C:\path\to\folder
///   dotnet test --project tests/SchoolPlatform.Tests -- --filter-class "SchoolPlatform.Tests.Ui.Screenshots" --explicit only
/// Optional DERSIUM_SCREENSHOT_PATHS="login,apply" (leading slash optional) limits the pages.
/// </summary>
[Collection("ui")]
public sealed class Screenshots(UiServer ui)
{
    private static readonly string[] DefaultPaths = ["/", "/ozellikler", "/iletisim", "/login", "/forgot-password", "/apply", "/invite", "/two-factor"];

    [Fact(Explicit = true)]
    public async Task Capture()
    {
        var folder = Environment.GetEnvironmentVariable("DERSIUM_SCREENSHOTS");
        Assert.False(string.IsNullOrWhiteSpace(folder), "Set DERSIUM_SCREENSHOTS to an output folder.");
        Directory.CreateDirectory(folder!);
        var paths = Environment.GetEnvironmentVariable("DERSIUM_SCREENSHOT_PATHS")?.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(p => "/" + p.Trim().TrimStart('/')).ToArray() ?? DefaultPaths;

        foreach (var (width, height) in new[] { (1440, 900), (390, 844) })
        {
            foreach (var scheme in new[] { ColorScheme.Dark, ColorScheme.Light })
            {
                var page = await ui.NewPageAsync(width, height, scheme);
                foreach (var path in paths)
                {
                    await page.GotoAsync(path);
                    await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
                    var name = path.Trim('/').Replace('/', '_');
                    var file = Path.Combine(folder!, $"{(name.Length == 0 ? "home" : name)}-{width}-{scheme.ToString().ToLowerInvariant()}.png");
                    await page.ScreenshotAsync(new PageScreenshotOptions { Path = file, FullPage = true });
                }

                await page.Context.CloseAsync();
            }
        }
    }
}
