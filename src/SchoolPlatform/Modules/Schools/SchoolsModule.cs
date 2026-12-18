using SchoolPlatform.Infrastructure.Persistence;
using SchoolPlatform.Modules.Schools.Applications;
using SchoolPlatform.Modules.Schools.Endpoints;
using SchoolPlatform.Modules.Schools.Invitations;
using SchoolPlatform.Modules.Schools.Memberships;
using SchoolPlatform.Modules.Schools.Persistence;
using SchoolPlatform.Modules.Schools.Roles;
using SchoolPlatform.Modules.Schools.Tenancy;
using SchoolPlatform.SharedKernel.Identity;
using SchoolPlatform.SharedKernel.Modules;
using SchoolPlatform.SharedKernel.Tenancy;

namespace SchoolPlatform.Modules.Schools;

/// <summary>
/// Schools: tenants (schools), memberships (OkulÜyeliği), school roles and permissions,
/// invitations, school applications and their approval. Owns the "schools" schema and the
/// tenant context (see <see cref="TenantResolutionMiddleware"/> and <see cref="SchoolsDbContext"/>).
/// </summary>
public sealed class SchoolsModule : IModule
{
    public string Name => "Schools";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<TenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantContext>());
        services.AddSqlServerDbContext<SchoolsDbContext>(configuration, SchoolsDbContext.Schema);
        services.AddTransactionParticipant<SchoolsDbContext>();

        services.AddSingleton<LocationCatalog>();
        services.AddScoped<MembershipDirectory>();
        services.AddScoped<SchoolSelectionService>();
        services.AddScoped<IPostLoginNavigator, PostLoginNavigator>();
        services.AddScoped<SchoolAuthorization>();
        services.AddScoped<ApplicationService>();
        services.AddScoped<ApplicationReviewService>();
        services.AddScoped<InvitationService>();
        services.AddScoped<RoleService>();
        services.AddScoped<MemberService>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        SchoolEndpoints.Map(endpoints);
        SchoolPageEndpoints.Map(endpoints);
    }
}

public static class SchoolsApplicationBuilderExtensions
{
    /// <summary>Must run after UseAuthentication (needs the validated session).</summary>
    public static IApplicationBuilder UseTenantResolution(this IApplicationBuilder app) =>
        app.UseMiddleware<TenantResolutionMiddleware>();
}
