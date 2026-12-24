using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SchoolPlatform.Modules.Authentication.Persistence;

namespace SchoolPlatform.Tests.Account;

/// <summary>Upgrades a database that already holds accounts and sessions (its own throw-away database).</summary>
public sealed class AccountMigrationTests
{
    private const string Before = "20261218091708_SecurityTwoFactorPasswordResetAndActiveSchool";

    [Fact]
    public async Task Upgrade_splits_existing_names_and_keeps_every_account()
    {
        var server = Environment.GetEnvironmentVariable("SCHOOLPLATFORM_TEST_SQLSERVER")
                     ?? @"Server=.\SQLEXPRESS;Trusted_Connection=True;TrustServerCertificate=True";
        var connection = new SqlConnectionStringBuilder(server) { InitialCatalog = "SchoolPlatform_Test_" + Guid.NewGuid().ToString("N") }.ConnectionString;
        await using var db = new AuthDbContext(new DbContextOptionsBuilder<AuthDbContext>()
            .UseSqlServer(connection, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", AuthDbContext.Schema)).Options);
        try
        {
            await db.GetService<IMigrator>().MigrateAsync(Before);
            foreach (var (name, display) in new[] { ("a", "Ayşe Nur Yılmaz"), ("b", "  Deniz  "), ("c", null) })
            {
                await db.Database.ExecuteSqlAsync($"""
                    INSERT INTO auth.Users (Id, UserName, NormalizedUserName, DisplayName, IsActive, CreatedAtUtc, EmailConfirmed, PhoneNumberConfirmed, TwoFactorEnabled, LockoutEnabled, AccessFailedCount)
                    VALUES (NEWID(), {name}, {name.ToUpperInvariant()}, {display}, 1, SYSDATETIMEOFFSET(), 0, 0, 0, 1, 0)
                    """);
            }

            await db.Database.MigrateAsync();

            var users = await db.Users.AsNoTracking().OrderBy(u => u.UserName).ToListAsync();
            Assert.Equal([("Ayşe Nur", "Yılmaz"), ("Deniz", null), (null, null)], users.Select(u => (u.GivenName, u.FamilyName)));
            Assert.Equal("Ayşe Nur Yılmaz", users[0].DisplayName);
            Assert.All(users, u => Assert.True(u.SecurityAlerts));
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }
}
