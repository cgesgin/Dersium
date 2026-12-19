using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http.HttpResults;

namespace SchoolPlatform.Infrastructure.Security;

/// <summary>
/// CSRF protection for cookie-authenticated JSON endpoints.
/// Flow: the page calls GET /api/security/csrf-token (sets an HttpOnly cookie token and
/// returns the matching request token), then sends it in the X-CSRF-TOKEN header on every
/// state-changing request. Endpoints opt in with <see cref="RequireAntiforgeryToken{TBuilder}"/>.
/// </summary>
public static class CsrfProtection
{
    public const string HeaderName = "X-CSRF-TOKEN";
    public const string TokenEndpoint = "/api/security/csrf-token";
    public const string ErrorCode = "csrf_invalid";

    public sealed record CsrfTokenResponse(string Token, string HeaderName);

    /// <summary>Endpoint metadata added by <see cref="RequireAntiforgeryToken{TBuilder}"/> (lets tests find unprotected endpoints).</summary>
    public sealed class ProtectedMetadata
    {
        internal static readonly ProtectedMetadata Instance = new();

        private ProtectedMetadata()
        {
        }
    }

    /// <summary>
    /// Validates the antiforgery cookie/header pair for unsafe HTTP methods
    /// (GET/HEAD/OPTIONS/TRACE are always allowed) and rejects with 400 otherwise.
    /// </summary>
    public static TBuilder RequireAntiforgeryToken<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(ProtectedMetadata.Instance).AddEndpointFilter(static async (context, next) =>
        {
            var antiforgery = context.HttpContext.RequestServices.GetRequiredService<IAntiforgery>();
            if (!await antiforgery.IsRequestValidAsync(context.HttpContext).ConfigureAwait(false))
            {
                return TypedResults.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Invalid or missing CSRF token.",
                    detail: "Güvenlik doğrulaması başarısız oldu. Lütfen sayfayı yenileyip tekrar deneyin.",
                    extensions: new Dictionary<string, object?> { ["code"] = ErrorCode });
            }

            return await next(context).ConfigureAwait(false);
        });

    public static IEndpointRouteBuilder MapCsrfTokenEndpoint(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(TokenEndpoint, Ok<CsrfTokenResponse> (HttpContext context, IAntiforgery antiforgery) =>
        {
            var tokens = antiforgery.GetAndStoreTokens(context);
            context.Response.Headers.CacheControl = "no-store";
            return TypedResults.Ok(new CsrfTokenResponse(tokens.RequestToken!, HeaderName));
        });

        return endpoints;
    }
}
