using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SchoolPlatform.Modules.Authentication.Domain;
using SchoolPlatform.Modules.Authentication.Persistence;
using SchoolPlatform.SharedKernel.Identity;
using SchoolPlatform.SharedKernel.Security;

namespace SchoolPlatform.Modules.Authentication.Sessions;

/// <summary>One row of the session list. <see cref="Id"/> is a hash: the real session id never leaves the cookie.</summary>
public sealed record SessionListItem(string Id, string? Device, DateTimeOffset CreatedAtUtc, DateTimeOffset LastSeenAtUtc, bool IsCurrent);

/// <summary>
/// Server-side sessions (auth.UserSessions). A new random session id is created on every
/// login and stored in the cookie's AuthenticationProperties (encrypted by the cookie
/// handler and preserved across security-stamp refreshes). The cookie is only accepted
/// while its session row exists and has not expired. The row also holds the trusted
/// active school of the session.
/// </summary>
internal sealed class SessionManager(
    AuthDbContext db,
    TimeProvider timeProvider,
    IOptions<AuthenticationSettings> settings,
    IHttpContextAccessor httpContextAccessor)
    : ISessionSchoolStore
{
    /// <summary>Key of the session id inside <see cref="AuthenticationProperties.Items"/>.</summary>
    public const string SessionIdItem = "sp.sid";

    /// <summary>Writes "last seen" at most this often to avoid a database write per request.</summary>
    private static readonly TimeSpan TouchInterval = TimeSpan.FromMinutes(1);

    public async Task<string> CreateAsync(Guid userId, bool isPersistent, bool twoFactorVerified = false)
    {
        var now = timeProvider.GetUtcNow();
        var session = new UserSession
        {
            Id = SecureTokens.Create(),
            UserId = userId,
            IsPersistent = isPersistent,
            CreatedAtUtc = now,
            LastSeenAtUtc = now,
            ExpiresAtUtc = now + Lifetime(isPersistent),
            TwoFactorVerified = twoFactorVerified,
            DeviceLabel = DeviceLabels.From(httpContextAccessor.HttpContext?.Request.Headers.UserAgent.ToString()),
        };

        db.UserSessions.Add(session);
        await db.SaveChangesAsync().ConfigureAwait(false);
        return session.Id;
    }

    /// <summary>Returns the session if it exists, belongs to the user and is not expired (sliding its expiry); otherwise null.</summary>
    public async Task<CurrentSession?> ValidateAsync(string? sessionId, Guid userId)
    {
        if (string.IsNullOrEmpty(sessionId) || sessionId.Length > UserSession.IdMaxLength)
        {
            return null;
        }

        var session = await db.UserSessions.FirstOrDefaultAsync(s => s.Id == sessionId).ConfigureAwait(false);
        var now = timeProvider.GetUtcNow();
        if (session is null || session.UserId != userId)
        {
            return null;
        }

        if (session.ExpiresAtUtc <= now)
        {
            db.UserSessions.Remove(session);
            await db.SaveChangesAsync().ConfigureAwait(false);
            return null;
        }

        if (now - session.LastSeenAtUtc >= TouchInterval)
        {
            session.LastSeenAtUtc = now;
            session.ExpiresAtUtc = now + Lifetime(session.IsPersistent);
            await db.SaveChangesAsync().ConfigureAwait(false);
        }

        return new CurrentSession(session.Id, session.UserId, session.ActiveOkulId, session.TwoFactorVerified);
    }

    public async Task SetActiveSchoolAsync(string sessionId, Guid? okulId)
    {
        ArgumentException.ThrowIfNullOrEmpty(sessionId);
        await db.UserSessions
            .Where(s => s.Id == sessionId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.ActiveOkulId, okulId))
            .ConfigureAwait(false);
    }

    public Task RevokeAsync(string sessionId) =>
        db.UserSessions.Where(s => s.Id == sessionId).ExecuteDeleteAsync();

    public Task RevokeAllAsync(Guid userId) =>
        db.UserSessions.Where(s => s.UserId == userId).ExecuteDeleteAsync();

    public Task RevokeOthersAsync(Guid userId, string currentSessionId) =>
        db.UserSessions.Where(s => s.UserId == userId && s.Id != currentSessionId).ExecuteDeleteAsync();

    /// <summary>The user's live sessions, current one first.</summary>
    public async Task<IReadOnlyList<SessionListItem>> ListAsync(Guid userId, string currentSessionId)
    {
        var now = timeProvider.GetUtcNow();
        var sessions = await db.UserSessions.AsNoTracking().Where(s => s.UserId == userId && s.ExpiresAtUtc > now)
            .OrderByDescending(s => s.LastSeenAtUtc).ToListAsync().ConfigureAwait(false);
        return sessions
            .OrderByDescending(s => s.Id == currentSessionId)
            .Select(s => new SessionListItem(SecureTokens.Hash(s.Id), s.DeviceLabel, s.CreatedAtUtc, s.LastSeenAtUtc, s.Id == currentSessionId))
            .ToList();
    }

    /// <summary>Ends one of the user's own sessions by its public reference (see <see cref="SessionListItem"/>).</summary>
    public async Task<bool> RevokeByReferenceAsync(Guid userId, string reference)
    {
        var ids = await db.UserSessions.Where(s => s.UserId == userId).Select(s => s.Id).ToListAsync().ConfigureAwait(false);
        var id = ids.FirstOrDefault(i => string.Equals(SecureTokens.Hash(i), reference, StringComparison.OrdinalIgnoreCase));
        if (id is null)
        {
            return false;
        }

        await RevokeAsync(id).ConfigureAwait(false);
        return true;
    }

    /// <summary>Deletes the session of the cookie sent with the current request, if any.</summary>
    public async Task RevokeCurrentAsync(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        var result = await httpContext.AuthenticateAsync(IdentityConstants.ApplicationScheme).ConfigureAwait(false);
        if (GetSessionId(result.Properties) is { } sessionId)
        {
            await RevokeAsync(sessionId).ConfigureAwait(false);
        }
    }

    public static string? GetSessionId(AuthenticationProperties? properties) =>
        properties?.Items.TryGetValue(SessionIdItem, out var value) == true ? value : null;

    private TimeSpan Lifetime(bool isPersistent) =>
        isPersistent
            ? TimeSpan.FromDays(settings.Value.RememberMeDays)
            : TimeSpan.FromHours(settings.Value.SessionHours);
}
