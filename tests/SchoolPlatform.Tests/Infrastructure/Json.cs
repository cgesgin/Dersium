using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace SchoolPlatform.Tests.Infrastructure;

public static class Json
{
    public static async Task<JsonElement> ReadAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        return text.Length == 0 ? default : JsonElement.Parse(text);
    }

    /// <summary>Asserts the status code (showing the body on failure) and returns the JSON body.</summary>
    public static async Task<JsonElement> ExpectAsync(this HttpResponseMessage response, HttpStatusCode status)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == status, $"Expected {(int)status}, got {(int)response.StatusCode}: {body}");
        return body.Length == 0 ? default : JsonElement.Parse(body);
    }

    public static async Task<string?> ProblemCodeAsync(this HttpResponseMessage response)
    {
        var json = await ReadAsync(response);
        return json.ValueKind == JsonValueKind.Object && json.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    public static string? Str(this JsonElement json, string property) => json.GetProperty(property).GetString();

    public static Task<HttpResponseMessage> PostAsync(this TestBrowser browser, string url, object? body = null) =>
        browser.PostJsonAsync(url, body);

    public static Task<HttpResponseMessage> PutAsync(this TestBrowser browser, string url, object? body) =>
        browser.SendJsonAsync(HttpMethod.Put, url, body);

    public static Task<HttpResponseMessage> DeleteAsync(this TestBrowser browser, string url) =>
        browser.SendJsonAsync(HttpMethod.Delete, url, null);

    internal static JsonContent Content(object value) => JsonContent.Create(value);
}
