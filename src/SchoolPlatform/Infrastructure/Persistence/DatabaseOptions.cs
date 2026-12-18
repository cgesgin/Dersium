using System.ComponentModel.DataAnnotations;

namespace SchoolPlatform.Infrastructure.Persistence;

/// <summary>
/// Non-secret database tuning settings, bound from the "Database" section.
/// The connection string itself is read from ConnectionStrings:PlatformDatabase
/// and must be supplied via user-secrets, appsettings.Local.json or environment variables
/// whenever it contains credentials.
/// </summary>
public sealed class DatabaseOptions
{
    public const string SectionName = "Database";
    public const string ConnectionStringName = "PlatformDatabase";

    [Range(1, 600)]
    public int CommandTimeoutSeconds { get; init; } = 30;

    public bool EnableRetryOnFailure { get; init; } = true;

    [Range(0, 20)]
    public int MaxRetryCount { get; init; } = 5;

    /// <summary>Logs parameter values. Never enable outside local development.</summary>
    public bool EnableSensitiveDataLogging { get; init; }

    public bool EnableDetailedErrors { get; init; }
}
