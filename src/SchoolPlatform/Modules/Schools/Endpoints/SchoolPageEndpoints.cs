using SchoolPlatform.Infrastructure.Web;
using SchoolPlatform.Modules.Schools.Memberships;
using SchoolPlatform.SharedKernel.Identity;

namespace SchoolPlatform.Modules.Schools.Endpoints;

/// <summary>Onboarding and the school / platform panels.</summary>
internal static class SchoolPageEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        // Former addresses of the account portal (bookmarks, links in earlier emails).
        foreach (var path in new[] { "/select-school", "/no-school" })
        {
            endpoints.MapGet(path, () => Results.LocalRedirect(PostLoginNavigator.AccountPortal))
                .RequireAuthorization().ExcludeFromDescription();
        }

        endpoints.MapGet("/apply", (HttpContext context) => HtmlPages.Page(context, "apply.html"))
            .AllowAnonymous().ExcludeFromDescription();

        // The invitation token is in the URL fragment; the page reads it and asks the server.
        endpoints.MapGet("/invite", (HttpContext context) => HtmlPages.Page(context, "invite.html"))
            .AllowAnonymous().ExcludeFromDescription();

        // School panel: needs a signed-in user AND an active school whose membership was re-validated
        // for this request by the tenant middleware.
        endpoints.MapGet(PostLoginNavigator.SchoolDashboard, (HttpContext context) =>
            context.GetCurrentSession()?.ActiveOkulId is null
                ? Results.LocalRedirect(PostLoginNavigator.AccountPortal)
                : HtmlPages.Page(context, "dashboard.html"))
            .RequireAuthorization().ExcludeFromDescription();

        // Platform administration: platform role + a session that passed two-factor verification.
        endpoints.MapGet("/admin", async (HttpContext context) =>
            await context.IsPlatformAdminSessionAsync().ConfigureAwait(false)
                ? HtmlPages.Page(context, "admin.html")
                : Results.LocalRedirect(PostLoginNavigator.AccountPortal))
            .RequireAuthorization().ExcludeFromDescription();
    }
}
