using Microsoft.Extensions.Configuration.Json;
using SchoolPlatform.Infrastructure.Email;
using SchoolPlatform.Infrastructure.Health;
using SchoolPlatform.Infrastructure.Logging;
using SchoolPlatform.Infrastructure.Persistence;
using SchoolPlatform.Infrastructure.Security;
using SchoolPlatform.Infrastructure.Web;
using SchoolPlatform.Modules.Authentication;
using SchoolPlatform.Modules.Authentication.Accounts;
using SchoolPlatform.Modules.Schools;
using SchoolPlatform.Modules.Site;
using SchoolPlatform.SharedKernel.Modules;

// "users ..." runs the account maintenance CLI instead of the web server;
// its arguments are not passed to the configuration system.
var isUserAdminCommand = UserAdminCli.IsCommand(args);
var builder = WebApplication.CreateBuilder(isUserAdminCommand ? [] : args);

// ---- Configuration ---------------------------------------------------------
// Precedence (low → high): appsettings.json → appsettings.{Environment}.json
// → appsettings.Local.json (Development only, git-ignored) → user-secrets
// → environment variables → command line.
if (builder.Environment.IsDevelopment())
{
    AddLocalSettingsFile(builder.Configuration);
}

// ---- Services --------------------------------------------------------------
builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks();
builder.Services.AddPlatformPersistence(builder.Configuration);
builder.Services.AddPlatformSecurity(builder.Configuration);
builder.Services.AddPlatformEmail(builder.Configuration);
builder.Services.AddOptions<AppOptions>().Bind(builder.Configuration.GetSection(AppOptions.SectionName));
builder.Services.AddSingleton<PublicLinkBuilder>();

// Business modules are registered here as they are introduced.
builder.Services.AddModules(builder.Configuration,
    new AuthenticationModule(),
    new SchoolsModule(),
    new SiteModule());

var app = builder.Build();

if (isUserAdminCommand)
{
    return await UserAdminCli.RunAsync(app.Services, args);
}

// ---- HTTP pipeline ---------------------------------------------------------
if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}
else
{
    app.UseExceptionHandler();
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseSecurityHeaders();
app.UseStatusCodePages();

// Public frontend assets (HTML, JS, generated Tailwind CSS) are served from wwwroot.
// Pages with access rules (e.g. /dashboard) are served by module endpoints instead.
app.UseStaticFiles();

app.UseAuthentication();
// Active school (tenant) from the validated session, re-checked against the membership on every request.
app.UseTenantResolution();
app.UseAuthorization();
app.UseRateLimiter();

app.MapPlatformHealthChecks();
app.MapCsrfTokenEndpoint();
app.MapLegalLinks();
app.MapModuleEndpoints();

if (string.IsNullOrWhiteSpace(app.Configuration.GetConnectionString(DatabaseOptions.ConnectionStringName)))
{
    StartupLog.ConnectionStringMissing(app.Logger, DatabaseOptions.ConnectionStringName);
}

StartupLog.Starting(app.Logger, app.Environment.EnvironmentName);

await app.RunAsync();
return 0;

static void AddLocalSettingsFile(ConfigurationManager configuration)
{
    // Insert right after the last appsettings*.json source so that
    // user-secrets and environment variables still take precedence.
    var sources = configuration.Sources;
    var insertAt = 0;
    for (var i = 0; i < sources.Count; i++)
    {
        if (sources[i] is JsonConfigurationSource json &&
            json.Path?.StartsWith("appsettings", StringComparison.OrdinalIgnoreCase) == true)
        {
            insertAt = i + 1;
        }
    }

    sources.Insert(insertAt, new JsonConfigurationSource
    {
        Path = "appsettings.Local.json",
        Optional = true,
        ReloadOnChange = true,
    });
}
