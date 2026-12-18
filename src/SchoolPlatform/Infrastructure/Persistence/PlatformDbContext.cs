using Microsoft.EntityFrameworkCore;

namespace SchoolPlatform.Infrastructure.Persistence;

/// <summary>
/// Database context for central, platform-level data (e.g. the future school/tenant catalog).
/// Intentionally contains no entities yet. Business modules will own their own
/// DbContext and SQL schema instead of adding tables here.
/// </summary>
public sealed class PlatformDbContext(DbContextOptions<PlatformDbContext> options) : DbContext(options)
{
    public const string Schema = "platform";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
    }
}
