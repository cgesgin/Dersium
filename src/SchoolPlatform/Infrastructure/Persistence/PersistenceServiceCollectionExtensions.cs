using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SchoolPlatform.Infrastructure.Health;

namespace SchoolPlatform.Infrastructure.Persistence;

public static class PersistenceServiceCollectionExtensions
{
    /// <summary>
    /// Registers SQL Server persistence and the database readiness health check.
    /// The connection string is resolved lazily so the application can start
    /// (and report itself as "not ready") before a database is configured.
    /// </summary>
    public static IServiceCollection AddPlatformPersistence(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddOptions<DatabaseOptions>()
            .Bind(configuration.GetSection(DatabaseOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSqlServerDbContext<PlatformDbContext>(configuration, PlatformDbContext.Schema);

        services.AddHealthChecks()
            .AddCheck<PlatformDatabaseHealthCheck>("platform-database", tags: [HealthCheckTags.Ready]);

        return services;
    }

    /// <summary>
    /// Registers a module DbContext on the shared platform database
    /// (ConnectionStrings:PlatformDatabase). Each module owns its own SQL schema
    /// and keeps its migration history in that schema.
    /// </summary>
    public static IServiceCollection AddSqlServerDbContext<TContext>(
        this IServiceCollection services,
        IConfiguration configuration,
        string schema)
        where TContext : DbContext
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);

        services.AddDbContext<TContext>((serviceProvider, options) =>
        {
            var database = serviceProvider.GetRequiredService<IOptions<DatabaseOptions>>().Value;
            var connectionString = configuration.GetConnectionString(DatabaseOptions.ConnectionStringName);

            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException(
                    $"Connection string 'ConnectionStrings:{DatabaseOptions.ConnectionStringName}' is not configured. " +
                    "See docs/04-mssql-yapilandirma.md.");
            }

            options.UseSqlServer(connectionString, sql =>
            {
                sql.CommandTimeout(database.CommandTimeoutSeconds);
                sql.MigrationsHistoryTable("__EFMigrationsHistory", schema);

                if (database.EnableRetryOnFailure)
                {
                    sql.EnableRetryOnFailure(database.MaxRetryCount);
                }
            });

            options.EnableSensitiveDataLogging(database.EnableSensitiveDataLogging);
            options.EnableDetailedErrors(database.EnableDetailedErrors);
        });

        return services;
    }
}
