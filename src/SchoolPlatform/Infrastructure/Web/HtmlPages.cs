using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace SchoolPlatform.Infrastructure.Web;

/// <summary>
/// Serves HTML pages from the Pages/ folder (outside wwwroot) so access rules are enforced by
/// the endpoint that serves them. Pages are never cached.
/// </summary>
public static partial class HtmlPages
{
    public static IResult Page(HttpContext context, string fileName)
    {
        ArgumentNullException.ThrowIfNull(context);
        var environment = context.RequestServices.GetRequiredService<IWebHostEnvironment>();
        context.Response.Headers.CacheControl = "no-store";
        var path = Path.Combine(environment.ContentRootPath, "Pages", fileName);
        return Results.File(path, "text/html; charset=utf-8");
    }

    /// <summary>
    /// Serves a page that shares markup with other pages: every <c>&lt;!--#include name --&gt;</c> is
    /// replaced by Pages/_partials/name.html, then every <c>&lt;!--#slot name --&gt;</c> by the given HTML.
    /// Slot values are inserted as-is: callers must HTML-encode anything that comes from configuration.
    /// </summary>
    public static async Task<IResult> RenderAsync(
        HttpContext context,
        string fileName,
        IReadOnlyDictionary<string, string>? slots = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        var environment = context.RequestServices.GetRequiredService<IWebHostEnvironment>();
        var pages = Path.Combine(environment.ContentRootPath, "Pages");
        var html = await File.ReadAllTextAsync(Path.Combine(pages, fileName), context.RequestAborted).ConfigureAwait(false);

        var builder = new StringBuilder(html.Length + 8192);
        var last = 0;
        foreach (Match include in IncludePattern().Matches(html))
        {
            builder.Append(html, last, include.Index - last);
            var partial = Path.Combine(pages, "_partials", include.Groups["name"].Value + ".html");
            builder.Append(await File.ReadAllTextAsync(partial, context.RequestAborted).ConfigureAwait(false));
            last = include.Index + include.Length;
        }

        builder.Append(html, last, html.Length - last);
        var page = SlotPattern().Replace(builder.ToString(), match =>
            slots is not null && slots.TryGetValue(match.Groups["name"].Value, out var value) ? value : string.Empty);

        context.Response.Headers.CacheControl = "no-store";
        return Results.Content(page, "text/html; charset=utf-8");
    }

    [GeneratedRegex(@"<!--#include (?<name>[a-z][a-z0-9-]*) -->", RegexOptions.CultureInvariant)]
    private static partial Regex IncludePattern();

    [GeneratedRegex(@"<!--#slot (?<name>[a-z][a-z0-9-]*) -->", RegexOptions.CultureInvariant)]
    private static partial Regex SlotPattern();

    /// <summary>
    /// Footer / consent links (KVKK, Koşullar, Destek) point to externally hosted documents
    /// configured in App:KvkkUrl, App:TermsUrl, App:CookiePolicyUrl and App:SupportUrl.
    /// </summary>
    public static IEndpointRouteBuilder MapLegalLinks(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/kvkk", (IOptions<AppOptions> app) => External(app.Value.KvkkUrl)).AllowAnonymous().ExcludeFromDescription();
        endpoints.MapGet("/kosullar", (IOptions<AppOptions> app) => External(app.Value.TermsUrl)).AllowAnonymous().ExcludeFromDescription();
        endpoints.MapGet("/cerez", (IOptions<AppOptions> app) => External(app.Value.CookiePolicyUrl)).AllowAnonymous().ExcludeFromDescription();
        endpoints.MapGet("/destek", (IOptions<AppOptions> app) => External(app.Value.SupportUrl)).AllowAnonymous().ExcludeFromDescription();
        return endpoints;
    }

    /// <summary>True when <paramref name="url"/> is an absolute http(s) address (a legal link can be shown).</summary>
    public static bool IsExternalLink(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);

    private static IResult External(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            ? Results.Redirect(uri.ToString())
            : Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "not_configured",
                detail: "Bu sayfa henüz yayımlanmadı.");
}
