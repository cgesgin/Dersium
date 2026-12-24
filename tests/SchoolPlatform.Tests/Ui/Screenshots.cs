using Microsoft.Playwright;
using SchoolPlatform.Tests.EndToEnd;
using SchoolPlatform.Tests.Infrastructure;

namespace SchoolPlatform.Tests.Ui;

/// <summary>
/// Not a check: captures full-page screenshots (1440 and 390 px, both themes) for side-by-side
/// comparison with the design artboards. Runs only when asked for:
///   set DERSIUM_SCREENSHOTS=C:\path\to\folder
///   dotnet test --project tests/SchoolPlatform.Tests -- --filter-class "SchoolPlatform.Tests.Ui.Screenshots" --explicit only
/// Optional DERSIUM_SCREENSHOT_PATHS="login,apply" (leading slash optional) limits the pages ("home" = /, "menu" = / with the mobile menu open).
/// </summary>
[Collection("ui")]
public sealed class Screenshots(UiServer ui)
{
    private static readonly string[] DefaultPaths = ["/", "/ozellikler", "/iletisim", "/login", "/forgot-password", "/apply", "/invite"];

    [Fact(Explicit = true)]
    public async Task Capture()
    {
        var folder = Environment.GetEnvironmentVariable("DERSIUM_SCREENSHOTS");
        Assert.False(string.IsNullOrWhiteSpace(folder), "Set DERSIUM_SCREENSHOTS to an output folder.");
        Directory.CreateDirectory(folder!);
        var paths = Environment.GetEnvironmentVariable("DERSIUM_SCREENSHOT_PATHS")?.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Trim() == "home" ? "/" : "/" + p.Trim().TrimStart('/')).ToArray() ?? DefaultPaths;

        foreach (var (width, height) in new[] { (1440, 900), (390, 844) })
        {
            foreach (var scheme in new[] { ColorScheme.Dark, ColorScheme.Light })
            {
                var page = await ui.NewPageAsync(width, height, scheme);
                foreach (var path in paths)
                {
                    // "menu" = the home page with the mobile menu open (only below 900px).
                    var isMenu = path == "/menu";
                    if (isMenu && width > 900)
                    {
                        continue;
                    }

                    await page.GotoAsync(isMenu ? "/" : path);
                    await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
                    if (isMenu)
                    {
                        await page.Locator("[data-menu-open]").ClickAsync();
                    }

                    var name = path.Trim('/').Replace('/', '_');
                    var file = Path.Combine(folder!, $"{(name.Length == 0 ? "home" : name)}-{width}-{scheme.ToString().ToLowerInvariant()}.png");
                    await page.ScreenshotAsync(new PageScreenshotOptions { Path = file, FullPage = !isMenu });
                }

                await page.Context.CloseAsync();
            }
        }
    }

    /// <summary>The account portal (needs a signed-in user): empty account, full account and the two-factor setup.</summary>
    [Fact(Explicit = true)]
    public async Task Capture_account_portal()
    {
        var folder = Environment.GetEnvironmentVariable("DERSIUM_SCREENSHOTS");
        Assert.False(string.IsNullOrWhiteSpace(folder), "Set DERSIUM_SCREENSHOTS to an output folder.");
        Directory.CreateDirectory(folder!);

        var empty = await ui.App.CreateUserWithIdAsync(displayName: "Ece Kaya");
        var user = await ui.App.CreateUserWithIdAsync(displayName: "Ayşe Yılmaz");
        await ui.App.ConfirmEmailAsync(user);
        await ui.App.CreateSchoolAsync(user, "Atatürk Anadolu Lisesi");
        foreach (var name in new[] { "Cumhuriyet Ortaokulu", "Yunus Emre İlkokulu" })
        {
            var school = await ui.App.CreateSchoolAsync(await ui.App.CreateUserWithIdAsync(displayName: "Can Aydın"), name);
            if (name.StartsWith('C'))
            {
                await ui.App.AddMemberAsync(school.Id, user.Id, "teacher");
            }
            else
            {
                await ui.App.InviteAsync(school, user.Email, "teacher");
            }
        }

        await ui.SubmitApplicationAsync(SchoolTestData.Form(user.Email));

        foreach (var (width, scheme) in new[] { (1440, ColorScheme.Dark), (1440, ColorScheme.Light), (390, ColorScheme.Dark) })
        {
            await CaptureAsync(empty, "empty", ["/hesap"]);
            await CaptureAsync(user, "account", ["/hesap", "/hesap/okullar", "/hesap/basvurular", "/hesap/profil", "/hesap/iletisim", "/hesap/guvenlik", "/hesap/guvenlik#iki-asamali", "/hesap/guvenlik#oturumlar"]);

            async Task CaptureAsync(TestUser who, string prefix, string[] paths)
            {
                var page = await ui.NewPageAsync(width, 900, scheme);
                await page.SignInAsync(who.UserName);
                await page.ExpectPathAsync(ui, "/hesap");
                foreach (var path in paths)
                {
                    await page.GotoAsync("about:blank"); // a changed #fragment alone would not load the page again
                    await page.GotoAsync(path);
                    await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
                    if (path == "/hesap/guvenlik#iki-asamali")
                    {
                        await page.Locator("#two-factor-password").FillAsync(PlatformApiFactory.TestPassword);
                        await page.Locator("#two-factor-start [type=submit]").ClickAsync();
                        await page.Locator("#two-factor-qr svg").WaitForAsync();
                    }

                    var file = $"{prefix}{path.Replace('/', '_').Replace('#', '_')}-{width}-{scheme.ToString().ToLowerInvariant()}.png";
                    await page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(folder!, file), FullPage = true });
                }

                await page.Context.CloseAsync();
            }
        }
    }
}
