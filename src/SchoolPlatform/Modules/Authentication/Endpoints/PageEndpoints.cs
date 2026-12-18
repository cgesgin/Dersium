using Microsoft.Extensions.Options;
using SchoolPlatform.Infrastructure.Security;
using SchoolPlatform.Infrastructure.Web;

namespace SchoolPlatform.Modules.Authentication.Endpoints;

/// <summary>Sign-in related pages (login, two-factor verification, forgot / reset password).</summary>
internal static class PageEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/login", (HttpContext context, string? returnUrl) =>
            context.User.Identity?.IsAuthenticated == true
                ? Results.LocalRedirect(LocalRedirect.OrDefault(returnUrl, AuthEndpoints.DefaultRedirect))
                : HtmlPages.Page(context, "login.html"))
            .AllowAnonymous()
            .ExcludeFromDescription();

        // Only reachable with a pending challenge (correct password already given).
        endpoints.MapGet(AuthEndpoints.TwoFactorPage, (HttpContext context, IOptions<SecurityOptions> security) =>
            TwoFactorCookie.Read(context, security.Value) is null
                ? Results.LocalRedirect("/login")
                : HtmlPages.Page(context, "two-factor.html"))
            .AllowAnonymous()
            .ExcludeFromDescription();

        endpoints.MapGet("/forgot-password", (HttpContext context) => HtmlPages.Page(context, "forgot-password.html"))
            .AllowAnonymous()
            .ExcludeFromDescription();

        // The token travels in the URL fragment and is read by the page script.
        endpoints.MapGet("/reset-password", (HttpContext context) => HtmlPages.Page(context, "reset-password.html"))
            .AllowAnonymous()
            .ExcludeFromDescription();
    }
}
