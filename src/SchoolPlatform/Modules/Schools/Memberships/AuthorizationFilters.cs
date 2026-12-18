using SchoolPlatform.Infrastructure.Web;
using SchoolPlatform.SharedKernel.Identity;

namespace SchoolPlatform.Modules.Schools.Memberships;

/// <summary>
/// Server-side authorization for school and platform endpoints. Hiding a button in the UI is
/// never the protection: every protected endpoint goes through one of these filters.
/// </summary>
internal static class AuthorizationFilters
{
    private const string AccessItem = "sp.schoolAccess";

    /// <summary>
    /// Requires a signed-in user with an active school and an active membership in it;
    /// when <paramref name="PermissionDefinition"/> is given, the membership's roles must grant it.
    /// </summary>
    public static TBuilder RequireSchoolPermission<TBuilder>(this TBuilder builder, string? PermissionDefinition = null)
        where TBuilder : IEndpointConventionBuilder =>
        builder.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            var session = http.GetCurrentSession();
            if (session is null)
            {
                return ApiResults.Problem(StatusCodes.Status401Unauthorized, "not_authenticated", "Oturumunuz sona erdi. Lütfen yeniden giriş yapın.");
            }

            if (session.ActiveOkulId is null)
            {
                return ApiResults.Problem(StatusCodes.Status403Forbidden, "no_active_school", "Devam etmek için önce bir okul seçin.");
            }

            var access = await http.RequestServices.GetRequiredService<SchoolAuthorization>()
                .GetAccessAsync(session.UserId).ConfigureAwait(false);
            if (access is null)
            {
                return ApiResults.Problem(StatusCodes.Status403Forbidden, "no_active_school", "Bu okuldaki üyeliğiniz etkin değil. Lütfen yeniden okul seçin.");
            }

            if (PermissionDefinition is not null && !access.Has(PermissionDefinition))
            {
                return ApiResults.Forbidden();
            }

            http.Items[AccessItem] = access;
            return await next(context).ConfigureAwait(false);
        });

    /// <summary>Requires the platform administrator role AND a session that passed two-factor verification.</summary>
    public static TBuilder RequirePlatformAdmin<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            var session = http.GetCurrentSession();
            if (session is null)
            {
                return ApiResults.Problem(StatusCodes.Status401Unauthorized, "not_authenticated", "Oturumunuz sona erdi. Lütfen yeniden giriş yapın.");
            }

            var isAdmin = session.TwoFactorVerified
                          && await http.RequestServices.GetRequiredService<IPlatformRoleService>()
                              .IsPlatformAdminAsync(session.UserId).ConfigureAwait(false);
            return isAdmin
                ? await next(context).ConfigureAwait(false)
                : ApiResults.Problem(StatusCodes.Status403Forbidden, "platform_admin_required", "Bu alan yalnızca platform yöneticilerine açıktır.");
        });

    public static SchoolAccess GetSchoolAccess(this HttpContext httpContext) =>
        httpContext.Items.TryGetValue(AccessItem, out var value) && value is SchoolAccess access
            ? access
            : throw new InvalidOperationException("RequireSchoolPermission() is missing on this endpoint.");

    public static async Task<bool> IsPlatformAdminSessionAsync(this HttpContext httpContext)
    {
        var session = httpContext.GetCurrentSession();
        return session is { TwoFactorVerified: true }
               && await httpContext.RequestServices.GetRequiredService<IPlatformRoleService>()
                   .IsPlatformAdminAsync(session.UserId).ConfigureAwait(false);
    }
}
