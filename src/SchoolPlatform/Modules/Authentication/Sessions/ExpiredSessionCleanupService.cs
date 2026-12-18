using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SchoolPlatform.Modules.Authentication.Persistence;

namespace SchoolPlatform.Modules.Authentication.Sessions;

/// <summary>
/// Periodic housekeeping of the "auth" schema: expired sessions, expired/consumed two-factor
/// challenges, old password-link tokens and security events past their retention period.
/// </summary>
internal sealed partial class ExpiredSessionCleanupService(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    IOptions<AuthenticationSettings> settings,
    ILogger<ExpiredSessionCleanupService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, timeProvider);
        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
                var now = timeProvider.GetUtcNow();

                var deleted = await db.UserSessions
                    .Where(s => s.ExpiresAtUtc <= now)
                    .ExecuteDeleteAsync(stoppingToken).ConfigureAwait(false);

                deleted += await db.LoginChallenges
                    .Where(c => c.ExpiresAtUtc <= now)
                    .ExecuteDeleteAsync(stoppingToken).ConfigureAwait(false);

                // Keep used/expired link tokens for a week (support / audit), then remove them.
                var tokenCutoff = now.AddDays(-7);
                deleted += await db.PasswordResetTokens
                    .Where(t => t.ExpiresAtUtc <= tokenCutoff)
                    .ExecuteDeleteAsync(stoppingToken).ConfigureAwait(false);

                var eventCutoff = now.AddDays(-settings.Value.SecurityEventRetentionDays);
                deleted += await db.SecurityEvents
                    .Where(e => e.OccurredAtUtc <= eventCutoff)
                    .ExecuteDeleteAsync(stoppingToken).ConfigureAwait(false);

                if (deleted > 0)
                {
                    LogDeleted(logger, deleted);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // Cleanup must never crash the host (e.g. database not reachable yet).
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogFailed(logger, ex);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }

    [LoggerMessage(EventId = 2100, Level = LogLevel.Information, Message = "Deleted {Count} expired authentication records")]
    private static partial void LogDeleted(ILogger logger, int count);

    [LoggerMessage(EventId = 2101, Level = LogLevel.Warning, Message = "Authentication cleanup failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
