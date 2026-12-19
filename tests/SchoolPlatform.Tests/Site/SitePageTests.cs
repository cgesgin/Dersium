using System.Net;
using SchoolPlatform.Tests.Infrastructure;

namespace SchoolPlatform.Tests.Site;

public sealed class SitePageTests(PlatformApiFactory factory)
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

    [Fact]
    public async Task Legal_links_are_shown_only_when_their_address_is_configured()
    {
        using var plain = factory.CreateBrowser();
        var withoutLinks = await (await plain.GetAsync("/")).Content.ReadAsStringAsync();

        await using var custom = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("App:KvkkUrl", "https://dersium.test/kvkk.pdf");
            builder.UseSetting("App:CookiePolicyUrl", "https://dersium.test/cerez.pdf");
        });
        using var browser = new TestBrowser(custom);
        var withLinks = await (await browser.GetAsync("/")).Content.ReadAsStringAsync();
        using var cookieLink = await browser.GetAsync("/cerez");

        Assert.DoesNotContain("<h2>Yasal</h2>", withoutLinks, StringComparison.Ordinal);
        Assert.Contains("<h2>Yasal</h2>", withLinks, StringComparison.Ordinal);
        Assert.Contains("<a href=\"/kvkk\">KVKK Aydınlatma Metni</a>", withLinks, StringComparison.Ordinal);
        Assert.Contains("<a href=\"/cerez\">Çerez Politikası</a>", withLinks, StringComparison.Ordinal);
        Assert.DoesNotContain("Kullanım Koşulları", withLinks, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Redirect, cookieLink.StatusCode);
        Assert.Equal("https://dersium.test/cerez.pdf", cookieLink.Headers.Location?.ToString());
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
}
