using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using SchoolPlatform.Tests.Infrastructure;

namespace SchoolPlatform.Tests.Platform;

/// <summary>People get a designed page with the real status code; APIs and files do not.</summary>
public sealed class ErrorPageTests(PlatformApiFactory factory)
{
    [Theory]
    [InlineData(400, "Bu istek tamamlanamadı")]
    [InlineData(403, "Bu sayfayı açma yetkiniz yok")]
    [InlineData(404, "Bu sayfa bulunamadı")]
    [InlineData(405, "Bu istek tamamlanamadı")]
    [InlineData(429, "Çok fazla deneme yapıldı")]
    [InlineData(500, "Bir şeyler ters gitti")]
    [InlineData(503, "ulaşılamıyor")]
    public async Task Browser_gets_a_page_with_the_real_status(int status, string heading)
    {
        await using var app = WithFailures();

        using var response = await GetAsync(app, $"/deneme/{status}", "text/html");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains(heading, html, StringComparison.Ordinal);
        Assert.Contains($"aria-hidden=\"true\">{status}</p>", html, StringComparison.Ordinal);
        Assert.Contains("data-back", html, StringComparison.Ordinal);
        Assert.Contains("name=\"robots\" content=\"noindex\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<!--#", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Failure_shows_a_code_and_no_details()
    {
        await using var app = WithFailures();

        using var response = await GetAsync(app, "/deneme/hata", "text/html");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Matches(new Regex("id=\"error-code\">[0-9A-F]{4}-[0-9A-F]{4}<", RegexOptions.CultureInvariant), html);
        Assert.DoesNotContain("gizli ayrıntı", html, StringComparison.Ordinal);
        Assert.True(response.Headers.Contains("Content-Security-Policy"));
    }

    [Fact]
    public async Task Api_failure_stays_json_without_details()
    {
        await using var app = WithFailures();

        using var response = await GetAsync(app, "/api/deneme/hata", "application/json");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.DoesNotContain("gizli ayrıntı", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/api/yok", "text/html")]
    [InlineData("/css/yok.css", "text/html")]
    [InlineData("/yok", "application/json")]
    public async Task Apis_files_and_other_clients_do_not_get_a_page(string path, string accept)
    {
        using var response = await GetAsync(factory, path, accept);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.NotEqual("text/html", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Panel_is_refused_to_other_users_with_the_403_page()
    {
        var user = await factory.CreateUserWithIdAsync();
        using var browser = factory.CreateBrowser();
        await browser.SignInAsync(user.UserName);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/admin");
        request.Headers.Accept.ParseAdd("text/html");

        using var response = await browser.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains("Bu sayfayı açma yetkiniz yok", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("502.html")]
    [InlineData("503.html")]
    public async Task Proxy_pages_need_nothing_from_the_application(string file)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "SchoolPlatform.slnx")))
        {
            folder = folder.Parent;
        }

        var html = await File.ReadAllTextAsync(Path.Combine(folder!.FullName, "deploy", "nginx", file), TestContext.Current.CancellationToken);

        Assert.DoesNotMatch(new Regex("src=|<link|url\\(|https?://", RegexOptions.CultureInvariant), html);
    }

    /// <summary>The real application plus addresses that end with a given status or an exception.</summary>
    private WebApplicationFactory<Program> WithFailures() => factory.WithWebHostBuilder(builder =>
        builder.ConfigureTestServices(services => services.AddSingleton<IStartupFilter, FailingAddresses>()));

    private static async Task<HttpResponseMessage> GetAsync(WebApplicationFactory<Program> app, string path, string accept)
    {
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Accept.ParseAdd(accept);
        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private sealed class FailingAddresses : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            next(app);
            app.Run(context =>
            {
                var last = context.Request.Path.Value!.Split('/')[^1];
                if (last == "hata")
                {
                    throw new InvalidOperationException("gizli ayrıntı");
                }

                context.Response.StatusCode = int.TryParse(last, out var status) ? status : StatusCodes.Status404NotFound;
                return Task.CompletedTask;
            });
        };
    }
}
