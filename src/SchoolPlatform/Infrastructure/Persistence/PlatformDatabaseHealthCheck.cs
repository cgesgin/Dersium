using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace SchoolPlatform.Infrastructure.Persistence;

/// <summary>
/// Readiness check for the platform database. Reports Unhealthy (instead of failing
/// the request) when the connection string is missing or the server is unreachable.
/// </summary>
internal sealed class PlatformDatabaseHealthCheck(IConfiguration configuration, IServiceProvider serviceProvider)
    : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(configuration.GetConnectionString(DatabaseOptions.ConnectionStringName)))
        {
            return HealthCheckResult.Unhealthy(
                $"ConnectionStrings:{DatabaseOptions.ConnectionStringName} is not configured.");
        }

        try
        {
            var dbContext = serviceProvider.GetRequiredService<PlatformDbContext>();
            return await dbContext.Database.CanConnectAsync(cancellationToken).ConfigureAwait(false)
                ? HealthCheckResult.Healthy()
                : HealthCheckResult.Unhealthy("Cannot connect to the platform database.");
        }
#pragma warning disable CA1031 // A health check must report failures, not throw them.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            return HealthCheckResult.Unhealthy("Platform database check failed.", ex);
        }
    }
}
