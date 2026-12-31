using SchoolPlatform.Infrastructure.Web;
using SchoolPlatform.Modules.Schools.Memberships;
using SchoolPlatform.SharedKernel.Identity;

namespace SchoolPlatform.Modules.Schools.Endpoints;

/// <summary>Onboarding and the platform panel.</summary>
internal static class SchoolPageEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        // Former addresses (bookmarks, links in earlier emails); the school panel was removed for now.
        foreach (var path in new[] { "/select-school", "/no-school", "/dashboard" })
        {
            endpoints.MapGet(path, () => Results.LocalRedirect(PostLoginNavigator.AccountPortal))
                .RequireAuthorization().ExcludeFromDescription();
        }

        endpoints.MapGet("/apply", (HttpContext context) => HtmlPages.Page(context, "apply.html"))
            .AllowAnonymous().ExcludeFromDescription();

        // The invitation token is in the URL fragment; the page reads it and asks the server.
        endpoints.MapGet("/invite", (HttpContext context) => HtmlPages.Page(context, "invite.html"))
            .AllowAnonymous().ExcludeFromDescription();

        // Platform administration: platform role + a session that passed two-factor verification.
        endpoints.MapGet("/admin", async (HttpContext context) =>
            await context.IsPlatformAdminSessionAsync().ConfigureAwait(false)
                ? HtmlPages.Page(context, "admin.html")
                : Results.LocalRedirect(PostLoginNavigator.AccountPortal))
            .RequireAuthorization().ExcludeFromDescription();
    }
}
