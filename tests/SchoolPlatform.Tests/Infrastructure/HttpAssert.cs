using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace SchoolPlatform.Tests.Infrastructure;

internal static class HttpAssert
{
    public static async Task<JsonElement> JsonAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected, $"Expected {(int)expected}, got {(int)response.StatusCode}: {body}");
        return string.IsNullOrEmpty(body) ? default : JsonElement.Parse(body);
    }

    public static async Task<JsonElement> ProblemAsync(HttpResponseMessage response, HttpStatusCode expected, string code)
    {
        var json = await JsonAsync(response, expected);
        Assert.Equal(code, json.GetProperty("code").GetString());
        return json;
    }

    /// <summary>Fails if any Identity internals leak into a response body.</summary>
    public static void NoSensitiveFields(string body)
    {
        string[] forbidden =
        [
            "passwordHash", "securityStamp", "concurrencyStamp", "accessFailedCount",
            "lockoutEnd", "normalizedUserName", "normalizedEmail", "\"password\"", "Test-Password",
        ];
        foreach (var field in forbidden)
        {
            Assert.DoesNotContain(field, body, StringComparison.OrdinalIgnoreCase);
        }
    }

    public static async Task<JsonElement> ReadJsonAsync(this HttpContent content) =>
        await content.ReadFromJsonAsync<JsonElement>();
}
