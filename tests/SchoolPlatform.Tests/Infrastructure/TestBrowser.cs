using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Net.Http.Headers;

namespace SchoolPlatform.Tests.Infrastructure;

/// <summary>
/// Minimal browser simulation over the in-memory test server: keeps a cookie jar,
/// exposes the raw Set-Cookie headers of the last response and never follows redirects.
/// </summary>
public sealed class TestBrowser : IDisposable
{
    public const string AuthCookie = "__Host-SchoolPlatform.Auth";
    public const string CsrfCookie = "__Host-SchoolPlatform.Csrf";
    public const string CsrfHeader = "X-CSRF-TOKEN";

    private readonly HttpClient client;
    private readonly Dictionary<string, string> cookies = new(StringComparer.Ordinal);

    public TestBrowser(WebApplicationFactory<Program> factory)
    {
        client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = false,
            BaseAddress = new Uri("https://localhost"),
        });
    }

    /// <summary>Over an own client (e.g. a separately started server). It must not handle cookies or redirects itself.</summary>
    public TestBrowser(HttpClient client) => this.client = client;

    public IReadOnlyList<SetCookieHeaderValue> LastSetCookies { get; private set; } = [];

    public string? GetCookie(string name) => cookies.GetValueOrDefault(name);

    public void SetCookie(string name, string value) => cookies[name] = value;

    public SetCookieHeaderValue? LastSetCookie(string name) =>
        LastSetCookies.LastOrDefault(c => c.Name.Equals(name, StringComparison.Ordinal));

    public async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request)
    {
        if (cookies.Count > 0)
        {
            request.Headers.Add("Cookie", string.Join("; ", cookies.Select(c => $"{c.Key}={c.Value}")));
        }

        var response = await client.SendAsync(request);

        LastSetCookies = response.Headers.TryGetValues("Set-Cookie", out var values)
            ? SetCookieHeaderValue.ParseList(values.ToList()).ToList()
            : [];

        foreach (var cookie in LastSetCookies)
        {
            var name = cookie.Name.Value!;
            var expired = cookie.Expires is { } expires && expires <= DateTimeOffset.UtcNow;
            if (expired || string.IsNullOrEmpty(cookie.Value.Value))
            {
                cookies.Remove(name);
            }
            else
            {
                cookies[name] = cookie.Value.Value!;
            }
        }

        return response;
    }

    public Task<HttpResponseMessage> GetAsync(string url) => SendAsync(new HttpRequestMessage(HttpMethod.Get, url));

    public async Task<string> GetCsrfTokenAsync()
    {
        using var response = await GetAsync("/api/security/csrf-token");
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        return json.GetProperty("token").GetString()!;
    }

    /// <param name="csrfToken">Explicit token; null = fetch a fresh one; "" = send no token.</param>
    public async Task<HttpResponseMessage> PostJsonAsync(string url, object? body, string? csrfToken = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = body is null ? null : JsonContent.Create(body),
        };

        csrfToken ??= await GetCsrfTokenAsync();
        if (csrfToken.Length > 0)
        {
            request.Headers.Add(CsrfHeader, csrfToken);
        }

        return await SendAsync(request);
    }

    public async Task<HttpResponseMessage> SendJsonAsync(HttpMethod method, string url, object? body, string? csrfToken = null)
    {
        var request = new HttpRequestMessage(method, url)
        {
            Content = body is null ? null : JsonContent.Create(body),
        };

        csrfToken ??= await GetCsrfTokenAsync();
        if (csrfToken.Length > 0)
        {
            request.Headers.Add(CsrfHeader, csrfToken);
        }

        return await SendAsync(request);
    }

    public async Task<JsonElement> GetJsonAsync(string url)
    {
        using var response = await GetAsync(url);
        Assert.True(response.IsSuccessStatusCode, $"GET {url} → {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    /// <summary>Signs in and returns the parsed login response (asserts success).</summary>
    public async Task<JsonElement> SignInAsync(string identifier, string password = PlatformApiFactory.TestPassword, bool rememberMe = false)
    {
        using var response = await LoginAsync(identifier, password, rememberMe);
        Assert.True(response.IsSuccessStatusCode, $"login → {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    public Task<HttpResponseMessage> LoginAsync(
        string identifier, string password, bool rememberMe = false, string? returnUrl = null, string? csrfToken = null) =>
        PostJsonAsync("/api/auth/login", new { identifier, password, rememberMe, returnUrl }, csrfToken);

    public Task<HttpResponseMessage> LogoutAsync(string? csrfToken = null) =>
        PostJsonAsync("/api/auth/logout", body: null, csrfToken);

    public async Task<JsonElement> GetStatusAsync()
    {
        using var response = await GetAsync("/api/auth/status");
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    public void Dispose() => client.Dispose();
}
