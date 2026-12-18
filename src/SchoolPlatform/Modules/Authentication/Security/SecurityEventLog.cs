using SchoolPlatform.Modules.Authentication.Domain;
using SchoolPlatform.Modules.Authentication.Persistence;
using SchoolPlatform.SharedKernel.Identity;

namespace SchoolPlatform.Modules.Authentication.Security;

/// <summary>
/// Writes the security audit trail (auth.SecurityEvents) with request context (client IP,
/// truncated user agent). Records are removed after Authentication:SecurityEventRetentionDays.
/// </summary>
internal sealed class SecurityEventLog(
    AuthDbContext db,
    IHttpContextAccessor httpContextAccessor,
    TimeProvider timeProvider) : ISecurityEventLog
{
    public async Task RecordAsync(string eventType, Guid? userId, Guid? okulId = null, string? details = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(eventType);
        var httpContext = httpContextAccessor.HttpContext;
        var userAgent = httpContext?.Request.Headers.UserAgent.ToString();

        db.SecurityEvents.Add(new SecurityEvent
        {
            OccurredAtUtc = timeProvider.GetUtcNow(),
            EventType = Truncate(eventType, SecurityEvent.TypeMaxLength)!,
            UserId = userId,
            OkulId = okulId,
            IpAddress = Truncate(httpContext?.Connection.RemoteIpAddress?.ToString(), SecurityEvent.IpMaxLength),
            UserAgent = Truncate(userAgent, SecurityEvent.UserAgentMaxLength),
            Details = Truncate(details, SecurityEvent.DetailsMaxLength),
        });

        await db.SaveChangesAsync().ConfigureAwait(false);
    }

    private static string? Truncate(string? value, int maxLength) =>
        string.IsNullOrEmpty(value) ? null : value.Length <= maxLength ? value : value[..maxLength];
}
