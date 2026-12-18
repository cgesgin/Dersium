using Microsoft.Extensions.Options;

namespace SchoolPlatform.Infrastructure.Web;

/// <summary>
/// Serves HTML pages from the Pages/ folder (outside wwwroot) so access rules are enforced by
/// the endpoint that serves them. Pages are never cached.
/// </summary>
public static class HtmlPages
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
    /// Footer / consent links (KVKK, Koşullar, Destek) point to externally hosted documents
    /// configured in App:KvkkUrl, App:TermsUrl and App:SupportUrl.
    /// </summary>
    public static IEndpointRouteBuilder MapLegalLinks(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/kvkk", (IOptions<AppOptions> app) => External(app.Value.KvkkUrl)).AllowAnonymous().ExcludeFromDescription();
        endpoints.MapGet("/kosullar", (IOptions<AppOptions> app) => External(app.Value.TermsUrl)).AllowAnonymous().ExcludeFromDescription();
        endpoints.MapGet("/destek", (IOptions<AppOptions> app) => External(app.Value.SupportUrl)).AllowAnonymous().ExcludeFromDescription();
        return endpoints;
    }

    private static IResult External(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            ? Results.Redirect(uri.ToString())
            : Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "not_configured",
                detail: "Bu sayfa henüz yayımlanmadı.");
}
