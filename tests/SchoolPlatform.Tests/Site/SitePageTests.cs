using System.Net;
using System.Text.RegularExpressions;
using SchoolPlatform.Tests.Infrastructure;

namespace SchoolPlatform.Tests.Site;

public sealed partial class SitePageTests(PlatformApiFactory factory)
{
    [Theory]
    [InlineData("/", "Okulunuzun tüm işleri tek yerde.")]
    [InlineData("/ozellikler", "Okul yönetiminin her parçası, tek sistemde.")]
    [InlineData("/iletisim", "Bir sonraki adımı birlikte planlayalım.")]
    public async Task Public_pages_open_without_signing_in(string path, string heading)
    {
        using var browser = factory.CreateBrowser();

        using var response = await browser.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains(heading, html, StringComparison.Ordinal);
        // Shared parts were filled in on the server; no include or slot marker is left behind.
        Assert.DoesNotContain("<!--#", html, StringComparison.Ordinal);
        Assert.Contains("class=\"ds-site-header\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"site-menu\"", html, StringComparison.Ordinal);
        Assert.Contains("© 2026 Dersium. Tüm hakları saklıdır.", html, StringComparison.Ordinal);
        Assert.DoesNotContain("style=", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<script>", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Contact_page_shows_configured_details_and_hides_empty_ones()
    {
        using var browser = factory.CreateBrowser();

        var html = await (await browser.GetAsync("/iletisim")).Content.ReadAsStringAsync();

        Assert.Contains($"<a href=\"mailto:{PlatformApiFactory.ContactEmail}\">{PlatformApiFactory.ContactEmail}</a>", html, StringComparison.Ordinal);
        Assert.Contains("<a href=\"tel:02125550000\">0212 555 00 00</a>", html, StringComparison.Ordinal);
        Assert.Contains("Hafta içi 09.00–18.00", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<dt>Adres</dt>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("[E-POSTA ADRESİ]", html, StringComparison.Ordinal);
        Assert.DoesNotContain("[TELEFON]", html, StringComparison.Ordinal);
        Assert.DoesNotContain("[ŞİRKET ADRESİ]", html, StringComparison.Ordinal);
        Assert.DoesNotContain("[SAAT ARALIĞI]", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Configured_contact_details_are_html_encoded()
    {
        await using var custom = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Site:Contact:Address", "<script>alert(1)</script> Mah. No:1");
            builder.UseSetting("Site:Contact:Email", "");
        });
        using var browser = new TestBrowser(custom);

        var html = await (await browser.GetAsync("/iletisim")).Content.ReadAsStringAsync();

        Assert.Contains("<dt>Adres</dt>", html, StringComparison.Ordinal);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<script>alert(1)</script>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<dt>E-posta</dt>", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/kvkk", "KVKK Aydınlatma Metni")]
    [InlineData("/kosullar", "Kullanım Koşulları")]
    [InlineData("/cerez", "Çerez Politikası")]
    [InlineData("/destek", "Destek")]
    public async Task Legal_and_support_pages_are_open_to_everyone(string path, string title)
    {
        using var browser = factory.CreateBrowser();
        using var response = await browser.GetAsync(path);
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains($"<h1 class=\"ds-gate-title\">{title}</h1>", html, StringComparison.Ordinal);
        Assert.Contains("data-back", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<!--#", html, StringComparison.Ordinal);
    }

    /// <summary>No public page may lead to a missing page or a missing section.</summary>
    [Fact]
    public async Task Every_internal_link_on_public_pages_works()
    {
        using var browser = factory.CreateBrowser();
        var pages = new Dictionary<string, string>(StringComparer.Ordinal);
        var links = new List<(string From, string To)>();
        foreach (var path in new[] { "/", "/ozellikler", "/iletisim", "/kvkk", "/kosullar", "/cerez", "/destek", "/login", "/forgot-password", "/reset-password", "/apply", "/invite" })
        {
            pages[path] = await (await browser.GetAsync(path)).Content.ReadAsStringAsync();
            links.AddRange(LinkPattern().Matches(pages[path]).Select(m => (path, m.Groups[1].Value)));
        }

        foreach (var (from, to) in links.Distinct())
        {
            var parts = to.Split('#');
            var target = parts[0].Length == 0 ? from : parts[0];
            if (!pages.TryGetValue(target, out var html))
            {
                using var response = await browser.GetAsync(target);
                Assert.True((int)response.StatusCode < 400, $"{from} -> {to}: {(int)response.StatusCode}");
                pages[target] = html = await response.Content.ReadAsStringAsync();
            }

            Assert.True(parts.Length == 1 || html.Contains($"id=\"{parts[1]}\"", StringComparison.Ordinal), $"{from} -> {to}: bölüm yok");
        }
    }

    [Fact]
    public async Task Old_development_page_is_gone()
    {
        using var browser = factory.CreateBrowser();

        using var index = await browser.GetAsync("/index.html");
        using var script = await browser.GetAsync("/js/main.js");

        Assert.Equal(HttpStatusCode.NotFound, index.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, script.StatusCode);
    }

    [GeneratedRegex("href=\"([/#][^\"]*)\"", RegexOptions.CultureInvariant)]
    private static partial Regex LinkPattern();
}
