using SchoolPlatform.Infrastructure.Persistence;
using SchoolPlatform.Modules.Site.Contact;
using SchoolPlatform.Modules.Site.Endpoints;
using SchoolPlatform.Modules.Site.Persistence;
using SchoolPlatform.SharedKernel.Modules;

namespace SchoolPlatform.Modules.Site;

/// <summary>
/// Public website: home, features and contact pages, and contact messages (schema "site").
/// Holds no school or account data; everything here is reachable without signing in.
/// </summary>
public sealed class SiteModule : IModule
{
    public string Name => "Site";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<SiteOptions>().Bind(configuration.GetSection(SiteOptions.SectionName));
        services.AddSqlServerDbContext<SiteDbContext>(configuration, SiteDbContext.Schema);
        services.AddScoped<ContactService>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints) => SiteEndpoints.Map(endpoints);
}
