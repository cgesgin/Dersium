namespace SchoolPlatform.Infrastructure.Health;

/// <summary>Tags used to split health checks into liveness and readiness probes.</summary>
public static class HealthCheckTags
{
    /// <summary>Checks that must pass before the app can serve traffic (e.g. database).</summary>
    public const string Ready = "ready";
}
