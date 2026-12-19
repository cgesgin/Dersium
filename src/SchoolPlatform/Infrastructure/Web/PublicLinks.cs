using Microsoft.Extensions.Options;

namespace SchoolPlatform.Infrastructure.Web;

public sealed class AppOptions
{
    public const string SectionName = "App";

    /// <summary>
    /// Public base address used in emailed links (e.g. https://dersium.example.com).
    /// Links are never built from the request's Host header (host header injection).
    /// </summary>
    public string PublicBaseUrl { get; set; } = string.Empty;

    /// <summary>Optional external pages linked from the footer / consent checkboxes.</summary>
    public string KvkkUrl { get; set; } = string.Empty;

    public string TermsUrl { get; set; } = string.Empty;

    public string CookiePolicyUrl { get; set; } = string.Empty;

    public string SupportUrl { get; set; } = string.Empty;
}

/// <summary>Builds absolute links for emails. Secrets travel in the URL fragment (#), which browsers never send to servers.</summary>
public sealed class PublicLinkBuilder(IOptions<AppOptions> options)
{
    public string Build(string path, string? fragmentToken = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var baseUrl = options.Value.PublicBaseUrl;
        if (string.IsNullOrWhiteSpace(baseUrl) || !Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri))
        {
            throw new InvalidOperationException("App:PublicBaseUrl is not configured; emailed links cannot be built.");
        }

        var url = new Uri(baseUri, path).ToString();
        return fragmentToken is null ? url : $"{url}#t={Uri.EscapeDataString(fragmentToken)}";
    }
}
