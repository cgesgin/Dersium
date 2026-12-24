using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SchoolPlatform.Infrastructure.Email;
using SchoolPlatform.Infrastructure.Web;
using SchoolPlatform.Modules.Authentication.Accounts;
using SchoolPlatform.Modules.Authentication.Domain;
using SchoolPlatform.Modules.Authentication.Persistence;
using SchoolPlatform.Modules.Authentication.Sessions;
using SchoolPlatform.SharedKernel.Identity;
using SchoolPlatform.SharedKernel.Security;

namespace SchoolPlatform.Modules.Authentication.Passwords;

internal enum PasswordTokenState
{
    Valid,
    Invalid,
    Expired,
    Used,
}

internal sealed record PasswordResetOutcome(PasswordTokenState State, IReadOnlyDictionary<string, string[]>? Errors = null)
{
    public bool Succeeded => State == PasswordTokenState.Valid && (Errors is null || Errors.Count == 0);
}

/// <summary>
/// "Forgot password" and first-password (activation) links. Tokens are random, stored only as
/// SHA-256 hashes, time-limited and single-use. Requests always produce the same public answer;
/// delivery failures are recorded in the audit trail instead of being reported as success.
/// </summary>
internal sealed partial class PasswordResetService(
    UserManager<ApplicationUser> userManager,
    AuthDbContext db,
    SessionManager sessions,
    IEmailSender emailSender,
    PublicLinkBuilder links,
    ISecurityEventLog events,
    IOptions<AuthenticationSettings> settings,
    TimeProvider timeProvider,
    ILogger<PasswordResetService> logger)
{
    public const string ResetPath = "/reset-password";

    /// <summary>Handles a public reset request. The caller always returns the same response.</summary>
    public async Task RequestAsync(string identifier)
    {
        var user = await userManager.FindByIdentifierAsync(identifier).ConfigureAwait(false);
        if (user is null || !user.IsActive || string.IsNullOrEmpty(user.Email))
        {
            await events.RecordAsync(SecurityEventTypes.PasswordResetRequested, user?.Id, details: "not_eligible").ConfigureAwait(false);
            return;
        }

        var now = timeProvider.GetUtcNow();
        var cooldownStart = now.AddSeconds(-settings.Value.PasswordResetCooldownSeconds);
        if (await db.PasswordResetTokens.AnyAsync(t => t.UserId == user.Id && t.CreatedAtUtc > cooldownStart).ConfigureAwait(false))
        {
            await events.RecordAsync(SecurityEventTypes.PasswordResetRequested, user.Id, details: "cooldown").ConfigureAwait(false);
            return;
        }

        var token = await CreateTokenAsync(user.Id, PasswordTokenPurpose.Reset).ConfigureAwait(false);
        await events.RecordAsync(SecurityEventTypes.PasswordResetRequested, user.Id).ConfigureAwait(false);

        try
        {
            var link = links.Build(ResetPath, token);
            await emailSender.SendAsync(new EmailMessage(
                user.Email,
                "Dersium şifre sıfırlama",
                $"""
                Merhaba {user.DisplayName ?? user.UserName},

                Dersium hesabınız için şifre sıfırlama isteği aldık. Yeni şifrenizi belirlemek için bağlantıyı açın:

                {link}

                Bağlantı {settings.Value.PasswordResetTokenMinutes} dakika geçerlidir ve yalnızca bir kez kullanılabilir.
                Bu isteği siz yapmadıysanız bu e-postayı dikkate almayın; şifreniz değişmez.
                """)).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is EmailDeliveryException or InvalidOperationException)
        {
            // The public answer stays generic, but the failure is recorded (never as "sent").
            LogDeliveryFailed(logger, user.Id, ex);
            await events.RecordAsync(SecurityEventTypes.PasswordResetEmailFailed, user.Id, details: ex.GetType().Name).ConfigureAwait(false);
            var tokenHash = SecureTokens.Hash(token);
            await db.PasswordResetTokens.Where(t => t.TokenHash == tokenHash)
                .ExecuteUpdateAsync(t => t.SetProperty(x => x.UsedAtUtc, now)).ConfigureAwait(false);
        }
    }

    public async Task<string> CreateTokenAsync(Guid userId, PasswordTokenPurpose purpose)
    {
        var token = SecureTokens.Create();
        var now = timeProvider.GetUtcNow();
        db.PasswordResetTokens.Add(new PasswordResetToken
        {
            UserId = userId,
            TokenHash = SecureTokens.Hash(token),
            Purpose = purpose,
            CreatedAtUtc = now,
            ExpiresAtUtc = purpose == PasswordTokenPurpose.Activation
                ? now.AddHours(settings.Value.ActivationTokenHours)
                : now.AddMinutes(settings.Value.PasswordResetTokenMinutes),
        });
        await db.SaveChangesAsync().ConfigureAwait(false);
        return token;
    }

    public async Task<PasswordTokenState> CheckAsync(string? token) =>
        (await FindAsync(token).ConfigureAwait(false)).State;

    public async Task<PasswordResetOutcome> ResetAsync(string? token, string password)
    {
        var (state, record) = await FindAsync(token).ConfigureAwait(false);
        if (state != PasswordTokenState.Valid || record is null)
        {
            return new PasswordResetOutcome(state);
        }

        var user = await userManager.FindByIdAsync(record.UserId.ToString()).ConfigureAwait(false);
        if (user is null || !user.IsActive)
        {
            return new PasswordResetOutcome(PasswordTokenState.Invalid);
        }

        var messages = await PasswordRules.ValidateAsync(userManager, user, password).ConfigureAwait(false);
        if (messages.Length > 0)
        {
            return new PasswordResetOutcome(PasswordTokenState.Valid, new Dictionary<string, string[]> { ["password"] = messages });
        }

        var now = timeProvider.GetUtcNow();

        // Single use, also under concurrency: only the request that flips UsedAtUtc proceeds.
        var claimed = await db.PasswordResetTokens.Where(t => t.Id == record.Id && t.UsedAtUtc == null)
            .ExecuteUpdateAsync(t => t.SetProperty(x => x.UsedAtUtc, now)).ConfigureAwait(false);
        if (claimed != 1)
        {
            return new PasswordResetOutcome(PasswordTokenState.Used);
        }

        // Every other outstanding link of the user stops working as well.
        await db.PasswordResetTokens.Where(t => t.UserId == user.Id && t.UsedAtUtc == null)
            .ExecuteUpdateAsync(t => t.SetProperty(x => x.UsedAtUtc, now)).ConfigureAwait(false);

        user.PasswordHash = userManager.PasswordHasher.HashPassword(user, password);
        user.LockoutEnd = null;
        user.AccessFailedCount = 0;
        user.EmailConfirmed = true; // the single-use link was only sent to this address
        // Rotating the security stamp invalidates cookies issued before the change.
        await userManager.UpdateSecurityStampAsync(user).ConfigureAwait(false);
        await sessions.RevokeAllAsync(user.Id).ConfigureAwait(false);

        await events.RecordAsync(
            record.Purpose == PasswordTokenPurpose.Activation ? SecurityEventTypes.AccountActivated : SecurityEventTypes.PasswordResetCompleted,
            user.Id).ConfigureAwait(false);
        return new PasswordResetOutcome(PasswordTokenState.Valid);
    }

    private async Task<(PasswordTokenState State, PasswordResetToken? Record)> FindAsync(string? token)
    {
        if (!SecureTokens.LooksValid(token))
        {
            return (PasswordTokenState.Invalid, null);
        }

        var hash = SecureTokens.Hash(token!);
        var record = await db.PasswordResetTokens.FirstOrDefaultAsync(t => t.TokenHash == hash).ConfigureAwait(false);
        if (record is null)
        {
            return (PasswordTokenState.Invalid, null);
        }

        if (record.UsedAtUtc is not null)
        {
            return (PasswordTokenState.Used, record);
        }

        return record.ExpiresAtUtc <= timeProvider.GetUtcNow()
            ? (PasswordTokenState.Expired, record)
            : (PasswordTokenState.Valid, record);
    }

    [LoggerMessage(EventId = 2200, Level = LogLevel.Error, Message = "Password reset email for user {UserId} could not be delivered")]
    private static partial void LogDeliveryFailed(ILogger logger, Guid userId, Exception exception);
}
