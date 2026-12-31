using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using SchoolPlatform.Modules.Site.Persistence;
using SchoolPlatform.Tests.Infrastructure;

namespace SchoolPlatform.Tests.Ui;

/// <summary>Public website in a real browser: navigation, mobile menu, contact form, no horizontal overflow.</summary>
[Collection("ui")]
public sealed class SiteUiTests(UiServer ui)
{
    private static Task<bool> OverflowsAsync(IPage page) =>
        page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth > document.documentElement.clientWidth");

    [Fact]
    public async Task Visitor_moves_between_home_features_and_contact()
    {
        var page = await ui.NewPageAsync();
        await page.GotoAsync("/");

        await page.GetByRole(AriaRole.Navigation, new() { Name = "Ana menü", Exact = true }).GetByRole(AriaRole.Link, new() { Name = "Özellikler" }).ClickAsync();
        await Assertions.Expect(page).ToHaveURLAsync($"{ui.BaseUrl}/ozellikler");
        await Assertions.Expect(page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToHaveTextAsync("Okul yönetiminin her parçası, tek sistemde.");
        await Assertions.Expect(page.Locator(".ds-nav-links a[aria-current=page]")).ToHaveTextAsync("Özellikler");

        await page.GetByRole(AriaRole.Navigation, new() { Name = "Ana menü", Exact = true }).GetByRole(AriaRole.Link, new() { Name = "İletişim" }).ClickAsync();
        await Assertions.Expect(page).ToHaveURLAsync($"{ui.BaseUrl}/iletisim");
        await Assertions.Expect(page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToHaveTextAsync("Bir sonraki adımı birlikte planlayalım.");

        await page.Locator(".ds-nav .ds-wordmark").ClickAsync();
        await Assertions.Expect(page).ToHaveURLAsync($"{ui.BaseUrl}/");
        await page.Context.CloseAsync();
    }

    [Theory]
    [InlineData(1440)]
    [InlineData(1024)]
    [InlineData(768)]
    [InlineData(390)]
    public async Task Public_pages_have_no_horizontal_overflow(int width)
    {
        var page = await ui.NewPageAsync(width: width, height: 900);
        foreach (var path in new[] { "/", "/ozellikler", "/iletisim", "/kvkk", "/kosullar", "/cerez", "/destek" })
        {
            await page.GotoAsync(path);
            Assert.False(await OverflowsAsync(page), $"{path} @ {width}px taşıyor.");
        }

        await page.Context.CloseAsync();
    }

    /// <summary>Every text uses a size of the type scale (docs/12). The logo, the watermark and the code box are outside it.</summary>
    [Theory]
    [InlineData(1440, new[] { 13, 15, 16, 20, 24, 32, 40, 64 })]
    [InlineData(390, new[] { 13, 15, 16, 18, 22, 28, 30, 42 })]
    public async Task Text_uses_only_the_type_scale(int width, int[] scale)
    {
        var page = await ui.NewPageAsync(width: width, height: 844);
        foreach (var path in new[] { "/", "/ozellikler", "/iletisim", "/login", "/forgot-password", "/apply", "/invite", "/olmayan-sayfa", "/kvkk", "/kosullar", "/cerez", "/destek" })
        {
            await page.GotoAsync(path);
            var others = await page.EvaluateAsync<string[]>(
                """
                scale => [...document.querySelectorAll('body *')]
                  .filter(e => !e.closest('.ds-wordmark, .ds-cta-mark, .ds-code-input, .ds-gate-code, script') && [...e.childNodes].some(n => n.nodeType === 3 && n.textContent.trim()))
                  .filter(e => !scale.includes(parseFloat(getComputedStyle(e).fontSize)))
                  .map(e => `${e.tagName}.${e.className} ${getComputedStyle(e).fontSize}`)
                """, scale);
            Assert.True(others.Length == 0, $"{path}: {string.Join(", ", others)}");
        }

        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Standalone_controls_are_at_least_44px_high_on_a_phone()
    {
        var page = await ui.NewPageAsync(width: 390, height: 844);
        foreach (var path in new[] { "/", "/ozellikler", "/iletisim", "/login", "/forgot-password", "/apply", "/kvkk", "/kosullar", "/cerez", "/destek" })
        {
            await page.GotoAsync(path);
            // Links inside a sentence are exempt.
            var small = await page.EvaluateAsync<string[]>("""
                () => [...document.querySelectorAll('a, button, summary, select, input:not([type=checkbox])')]
                  .filter((e) => e.getClientRects().length && !e.closest('.ds-contact-note, .ds-check, .ds-doc article'))
                  .filter((e) => Math.round(e.getBoundingClientRect().height) < 44)
                  .map((e) => `${e.textContent.trim()}: ${Math.round(e.getBoundingClientRect().height)}px`)
                """);
            Assert.True(small.Length == 0, $"{path}: {string.Join("; ", small)}");
        }

        await page.Context.CloseAsync();
    }

    [Theory]
    [InlineData(1440, true)]
    [InlineData(1100, true)]
    [InlineData(1024, false)]
    public async Task Sign_in_panel_stays_beside_the_form_or_is_hidden(int width, bool visible)
    {
        var page = await ui.NewPageAsync(width: width, height: 900);
        await page.GotoAsync("/login");

        var panel = page.Locator(".ds-panel");
        await Assertions.Expect(panel).ToBeVisibleAsync(new() { Visible = visible });
        if (visible)
        {
            var form = await page.Locator(".ds-formside").BoundingBoxAsync();
            var box = await panel.BoundingBoxAsync();
            Assert.True(box!.X >= form!.X + form.Width, "Bilgi paneli formun yanında değil.");
        }

        Assert.False(await OverflowsAsync(page));
        await page.Context.CloseAsync();
    }

    [Theory]
    [InlineData(390)]
    [InlineData(1440)]
    public async Task Missing_page_leads_back_to_where_the_visitor_was(int width)
    {
        var page = await ui.NewPageAsync(width: width, height: 844);
        await page.GotoAsync("/ozellikler");
        await page.GotoAsync("/olmayan-sayfa");

        await Assertions.Expect(page.Locator("h1")).ToHaveTextAsync("Bu sayfa bulunamadı");
        Assert.True(await page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth"));
        await page.Locator("[data-back]").ClickAsync();
        await page.WaitForURLAsync("**/ozellikler");
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Desktop_shows_links_and_hides_the_menu_button()
    {
        var page = await ui.NewPageAsync(width: 1024);
        await page.GotoAsync("/");

        await Assertions.Expect(page.Locator(".ds-nav-links")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator(".ds-nav-cta")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("[data-menu-open]")).ToBeHiddenAsync();
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Mobile_menu_opens_traps_the_page_and_closes_with_escape_and_button()
    {
        var page = await ui.NewPageAsync(width: 390, height: 844);
        await page.GotoAsync("/");
        var menuButton = page.Locator("[data-menu-open]");
        var menu = page.Locator("#site-menu");

        await Assertions.Expect(page.Locator(".ds-nav-links")).ToBeHiddenAsync();
        await Assertions.Expect(menuButton).ToBeVisibleAsync();
        await Assertions.Expect(menuButton).ToHaveAttributeAsync("aria-expanded", "false");

        await menuButton.ClickAsync();
        await Assertions.Expect(menu).ToBeVisibleAsync();
        await Assertions.Expect(menuButton).ToHaveAttributeAsync("aria-expanded", "true");
        await Assertions.Expect(page.Locator("[data-menu-close]")).ToBeFocusedAsync();
        Assert.Equal("hidden", await page.EvaluateAsync<string>("() => getComputedStyle(document.documentElement).overflow"));
        Assert.True(await page.EvaluateAsync<bool>("() => document.querySelector('main').inert"));
        foreach (var name in new[] { "Ana sayfa", "Özellikler", "Nasıl çalışır", "Sık sorulanlar", "İletişim" })
        {
            await Assertions.Expect(menu.GetByRole(AriaRole.Link, new() { Name = name, Exact = true })).ToBeVisibleAsync();
        }

        await Assertions.Expect(menu.GetByRole(AriaRole.Link, new() { Name = "Okul başvurusu yap" })).ToHaveAttributeAsync("href", "/apply");
        await Assertions.Expect(menu.GetByRole(AriaRole.Link, new() { Name = "Giriş yap" })).ToHaveAttributeAsync("href", "/login");

        // Keyboard: Tab stays inside the dialog (the page behind it is inert), Escape closes it.
        for (var i = 0; i < 12; i++)
        {
            await page.Keyboard.PressAsync("Tab");
            Assert.True(await page.EvaluateAsync<bool>("() => document.getElementById('site-menu').contains(document.activeElement) || document.activeElement === document.body"));
        }

        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(menu).ToBeHiddenAsync();
        await Assertions.Expect(menuButton).ToBeFocusedAsync();
        Assert.False(await page.EvaluateAsync<bool>("() => document.querySelector('main').inert"));
        Assert.NotEqual("hidden", await page.EvaluateAsync<string>("() => getComputedStyle(document.documentElement).overflow"));

        await menuButton.ClickAsync();
        await page.Locator("[data-menu-close]").ClickAsync();
        await Assertions.Expect(menu).ToBeHiddenAsync();

        // A section link closes the menu and scrolls to the section.
        await menuButton.ClickAsync();
        await menu.GetByRole(AriaRole.Link, new() { Name = "Sık sorulanlar" }).ClickAsync();
        await Assertions.Expect(menu).ToBeHiddenAsync();
        await Assertions.Expect(page).ToHaveURLAsync($"{ui.BaseUrl}/#sss");
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Theme_button_in_the_mobile_menu_changes_the_theme()
    {
        var page = await ui.NewPageAsync(width: 390, height: 844, colorScheme: ColorScheme.Dark);
        await page.GotoAsync("/ozellikler");
        await page.Locator("[data-menu-open]").ClickAsync();

        await page.Locator("#site-menu [data-theme-toggle]").ClickAsync();

        Assert.Equal("light", await page.EvaluateAsync<string>("() => document.documentElement.dataset.theme"));
        await Assertions.Expect(page.Locator("#site-menu [data-theme-toggle]")).ToHaveTextAsync("Koyu tema");
        await page.GotoAsync("/iletisim");
        Assert.Equal("light", await page.EvaluateAsync<string>("() => document.documentElement.dataset.theme"));
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Contact_form_shows_errors_then_sends_and_stores_the_message()
    {
        var page = await ui.NewPageAsync(width: 390, height: 844);
        await page.GotoAsync("/iletisim");
        var form = page.Locator("#contact-form");

        await form.GetByRole(AriaRole.Button, new() { Name = "Gönder" }).ClickAsync();
        await Assertions.Expect(page.Locator("#ad-error")).ToHaveTextAsync("Adınızı ve soyadınızı girin.");
        await Assertions.Expect(page.Locator("#ad")).ToHaveAttributeAsync("aria-invalid", "true");
        await Assertions.Expect(page.Locator("#ad")).ToBeFocusedAsync();
        await Assertions.Expect(page.Locator("#kvkk-error")).ToBeVisibleAsync();

        var email = $"ui-{Guid.NewGuid():N}@okul.test";
        await page.GetByLabel("Ad soyad").FillAsync("Deniz Kaya");
        await page.GetByLabel("E-posta").FillAsync(email);
        await page.GetByLabel("Okul adı").FillAsync("Deniz Ortaokulu");
        await page.GetByLabel("Telefon").FillAsync("0533 444 55 66");
        await page.GetByLabel("Konu").SelectOptionAsync("application");
        await page.GetByLabel("Mesajınız").FillAsync("Başvuru sürecini telefonda konuşabilir miyiz?");
        await page.GetByRole(AriaRole.Checkbox).CheckAsync();
        await form.GetByRole(AriaRole.Button, new() { Name = "Gönder" }).ClickAsync();

        var done = page.Locator("[data-contact-done]");
        await Assertions.Expect(done).ToBeVisibleAsync();
        await Assertions.Expect(done).ToBeFocusedAsync();
        await Assertions.Expect(done.Locator("[data-done-email]")).ToHaveTextAsync(email);
        await Assertions.Expect(form).ToBeHiddenAsync();

        var stored = await ui.App.WithServicesAsync(sp => sp.GetRequiredService<SiteDbContext>().ContactMessages
            .AsNoTracking().SingleAsync(m => m.Email == email));
        Assert.Equal("Deniz Kaya", stored.FullName);
        Assert.Equal("application", stored.Topic);

        await done.GetByRole(AriaRole.Button, new() { Name = "Yeni mesaj yazın" }).ClickAsync();
        await Assertions.Expect(form).ToBeVisibleAsync();
        await Assertions.Expect(page.GetByLabel("Ad soyad")).ToHaveValueAsync(string.Empty);
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Contact_form_reports_a_network_failure_and_keeps_the_input()
    {
        var page = await ui.NewPageAsync();
        await page.GotoAsync("/iletisim");
        await page.RouteAsync("**/api/site/contact", route => route.AbortAsync());

        await page.GetByLabel("Ad soyad").FillAsync("Deniz Kaya");
        await page.GetByLabel("E-posta").FillAsync("ag-hatasi@okul.test");
        await page.GetByLabel("Konu").SelectOptionAsync("other");
        await page.GetByLabel("Mesajınız").FillAsync("Bağlantı kesildiğinde mesaj kaybolmamalı.");
        await page.GetByRole(AriaRole.Checkbox).CheckAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Gönder" }).ClickAsync();

        await Assertions.Expect(page.Locator("#contact-form [data-form-alert]")).ToContainTextAsync("Sunucuya ulaşılamadı");
        await Assertions.Expect(page.GetByLabel("Mesajınız")).ToHaveValueAsync("Bağlantı kesildiğinde mesaj kaybolmamalı.");
        await Assertions.Expect(page.GetByRole(AriaRole.Button, new() { Name = "Gönder" })).ToBeEnabledAsync();
        await page.Context.CloseAsync();
    }
}
