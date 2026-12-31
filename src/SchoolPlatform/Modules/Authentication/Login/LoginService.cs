using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SchoolPlatform.Modules.Authentication.Accounts;
using SchoolPlatform.Modules.Authentication.Domain;
using SchoolPlatform.Modules.Authentication.Persistence;
using SchoolPlatform.Modules.Authentication.Sessions;
using SchoolPlatform.Modules.Authentication.TwoFactor;
using SchoolPlatform.SharedKernel.Identity;
using SchoolPlatform.SharedKernel.Security;

namespace SchoolPlatform.Modules.Authentication.Login;

internal enum LoginStatus
{
    Succeeded,
    InvalidCredentials,
    AccountInactive,
    LockedOut,

    /// <summary>Correct password, but the account needs a second factor; a challenge was issued.</summary>
    TwoFactorRequired,

    /// <summary>Platform administrator without a configured authenticator: sign-in is refused.</summary>
    TwoFactorSetupRequired,
}

internal sealed record LoginResult(
    LoginStatus Status,
    ApplicationUser? User = null,
    string? SessionId = null,
    string? ChallengeToken = null);

internal enum TwoFactorStatus
{
    Succeeded,
    InvalidCode,

    /// <summary>Unknown, expired, already used or exhausted challenge: the user must sign in again.</summary>
    ChallengeInvalid,
    LockedOut,
    AccountInactive,
}

internal sealed record TwoFactorResult(
    TwoFactorStatus Status,
    ApplicationUser? User = null,
    string? SessionId = null,
    string? ReturnUrl = null,
    bool IsPlatformAdmin = false);

/// <summary>
/// Credential verification and sign-in.
/// Order of checks (chosen to avoid account enumeration and password oracles):
/// 1. Unknown identifier → InvalidCredentials (after a dummy hash to equalise timing).
/// 2. Locked account → LockedOut, without checking the password (lockout stops guessing).
/// 3. Wrong password → failed-attempt counter; InvalidCredentials (or LockedOut once the limit is hit).
/// 4. Correct password but inactive account → AccountInactive (only revealed with the right password).
/// 5. Accounts with two-factor (mandatory for platform administrators) → TOTP challenge (no session yet);
///    others → session cookie issued.
/// </summary>
internal sealed partial class LoginService(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    IPasswordHasher<ApplicationUser> passwordHasher,
    SessionManager sessions,
    TwoFactorService twoFactor,
    PlatformRoleService platformRoles,
    AuthDbContext db,
    ISecurityEventLog events,
    IOptions<AuthenticationSettings> settings,
    TimeProvider timeProvider,
    ILogger<LoginService> logger)
{
    private static readonly ApplicationUser DummyUser = new() { UserName = "dummy" };
    private static string? dummyPasswordHash;

    public async Task<LoginResult> LoginAsync(string identifier, string password, bool rememberMe, string? returnUrl)
    {
        var user = await userManager.FindByIdentifierAsync(identifier).ConfigureAwait(false);
        if (user is null)
        {
            // Spend the same hashing cost as a real verification.
            dummyPasswordHash ??= passwordHasher.HashPassword(DummyUser, Guid.NewGuid().ToString());
            passwordHasher.VerifyHashedPassword(DummyUser, dummyPasswordHash, password);
            LogUnknownIdentifier(logger);
            await events.RecordAsync(SecurityEventTypes.LoginFailed, null, details: "unknown_identifier").ConfigureAwait(false);
            return new LoginResult(LoginStatus.InvalidCredentials);
        }

        if (await userManager.IsLockedOutAsync(user).ConfigureAwait(false))
        {
            LogLockedOut(logger, user.Id);
            await events.RecordAsync(SecurityEventTypes.LoginLockedOut, user.Id).ConfigureAwait(false);
            return new LoginResult(LoginStatus.LockedOut);
        }

        if (!await userManager.CheckPasswordAsync(user, password).ConfigureAwait(false))
        {
            await CountFailedAttemptAsync(user).ConfigureAwait(false);
            if (await userManager.IsLockedOutAsync(user).ConfigureAwait(false))
            {
                LogLockedOut(logger, user.Id);
                await events.RecordAsync(SecurityEventTypes.LoginLockedOut, user.Id, details: "wrong_password").ConfigureAwait(false);
                return new LoginResult(LoginStatus.LockedOut);
            }

            LogWrongPassword(logger, user.Id);
            await events.RecordAsync(SecurityEventTypes.LoginFailed, user.Id, details: "wrong_password").ConfigureAwait(false);
            return new LoginResult(LoginStatus.InvalidCredentials);
        }

        if (!user.IsActive)
        {
            LogInactive(logger, user.Id);
            await events.RecordAsync(SecurityEventTypes.LoginInactive, user.Id).ConfigureAwait(false);
            return new LoginResult(LoginStatus.AccountInactive);
        }

        var twoFactorEnabled = await twoFactor.IsEnabledAsync(user.Id).ConfigureAwait(false);
        if (!twoFactorEnabled && settings.Value.RequirePlatformAdminTwoFactor
            && await platformRoles.IsPlatformAdminAsync(user.Id).ConfigureAwait(false))
        {
            await events.RecordAsync(SecurityEventTypes.TwoFactorSetupMissing, user.Id).ConfigureAwait(false);
            return new LoginResult(LoginStatus.TwoFactorSetupRequired);
        }

        if (twoFactorEnabled)
        {
            // The password step is done, but this is NOT a session: only a short-lived,
            // single-use challenge whose token is kept in an HttpOnly cookie.
            var token = SecureTokens.Create();
            var now = timeProvider.GetUtcNow();
            db.LoginChallenges.Add(new LoginChallenge
            {
                TokenHash = SecureTokens.Hash(token),
                UserId = user.Id,
                RememberMe = rememberMe,
                ReturnUrl = returnUrl,
                CreatedAtUtc = now,
                ExpiresAtUtc = now.AddMinutes(settings.Value.TwoFactorChallengeMinutes),
            });
            await db.SaveChangesAsync().ConfigureAwait(false);
            await events.RecordAsync(SecurityEventTypes.TwoFactorRequired, user.Id).ConfigureAwait(false);
            return new LoginResult(LoginStatus.TwoFactorRequired, user, ChallengeToken: token);
        }

        await ResetFailedAttemptsAsync(user.Id).ConfigureAwait(false);
        var sessionId = await SignInAsync(user, rememberMe, twoFactorVerified: false).ConfigureAwait(false);
        return new LoginResult(LoginStatus.Succeeded, user, sessionId);
    }

    public async Task<TwoFactorResult> VerifyTwoFactorAsync(string? challengeToken, string? code)
    {
        if (!SecureTokens.LooksValid(challengeToken))
        {
            return new TwoFactorResult(TwoFactorStatus.ChallengeInvalid);
        }

        var hash = SecureTokens.Hash(challengeToken!);
        var now = timeProvider.GetUtcNow();
        var challenge = await db.LoginChallenges.FirstOrDefaultAsync(c => c.TokenHash == hash).ConfigureAwait(false);
        if (challenge is null || challenge.ConsumedAtUtc is not null || challenge.ExpiresAtUtc <= now)
        {
            return new TwoFactorResult(TwoFactorStatus.ChallengeInvalid);
        }

        var user = await userManager.FindByIdAsync(challenge.UserId.ToString()).ConfigureAwait(false);
        if (user is null)
        {
            challenge.ConsumedAtUtc = now;
            await db.SaveChangesAsync().ConfigureAwait(false);
            return new TwoFactorResult(TwoFactorStatus.ChallengeInvalid);
        }

        if (await userManager.IsLockedOutAsync(user).ConfigureAwait(false))
        {
            challenge.ConsumedAtUtc = now;
            await db.SaveChangesAsync().ConfigureAwait(false);
            await events.RecordAsync(SecurityEventTypes.LoginLockedOut, user.Id, details: "two_factor").ConfigureAwait(false);
            return new TwoFactorResult(TwoFactorStatus.LockedOut);
        }

        var result = await twoFactor.VerifyAsync(user.Id, code).ConfigureAwait(false);
        if (result == TwoFactorCodeResult.Invalid)
        {
            challenge.FailedAttempts++;
            if (challenge.FailedAttempts >= settings.Value.TwoFactorMaxAttempts)
            {
                challenge.ConsumedAtUtc = now;
            }

            await db.SaveChangesAsync().ConfigureAwait(false);
            await CountFailedAttemptAsync(user).ConfigureAwait(false);
            await events.RecordAsync(SecurityEventTypes.TwoFactorFailed, user.Id).ConfigureAwait(false);

            if (await userManager.IsLockedOutAsync(user).ConfigureAwait(false))
            {
                challenge.ConsumedAtUtc = now;
                await db.SaveChangesAsync().ConfigureAwait(false);
                return new TwoFactorResult(TwoFactorStatus.LockedOut);
            }

            return challenge.ConsumedAtUtc is null
                ? new TwoFactorResult(TwoFactorStatus.InvalidCode)
                : new TwoFactorResult(TwoFactorStatus.ChallengeInvalid);
        }

        // Single use: the challenge can never complete a second sign-in.
        challenge.ConsumedAtUtc = now;
        await db.SaveChangesAsync().ConfigureAwait(false);

        if (!user.IsActive)
        {
            await events.RecordAsync(SecurityEventTypes.LoginInactive, user.Id, details: "two_factor").ConfigureAwait(false);
            return new TwoFactorResult(TwoFactorStatus.AccountInactive);
        }

        await ResetFailedAttemptsAsync(user.Id).ConfigureAwait(false);
        await events.RecordAsync(SecurityEventTypes.TwoFactorSucceeded, user.Id).ConfigureAwait(false);
        var sessionId = await SignInAsync(user, challenge.RememberMe, twoFactorVerified: true).ConfigureAwait(false);
        return new TwoFactorResult(TwoFactorStatus.Succeeded, user, sessionId, challenge.ReturnUrl,
            await platformRoles.IsPlatformAdminAsync(user.Id).ConfigureAwait(false));
    }

    /// <summary>Issues a brand-new server-side session and the authentication cookie.</summary>
    public async Task<string> SignInAsync(ApplicationUser user, bool rememberMe, bool twoFactorVerified)
    {
        ArgumentNullException.ThrowIfNull(user);
        var now = timeProvider.GetUtcNow();
        // Written directly: simultaneous sign-ins of one user must not fail on the row's concurrency stamp.
        await db.Users.Where(u => u.Id == user.Id)
            .ExecuteUpdateAsync(update => update.SetProperty(u => u.LastLoginAtUtc, now)).ConfigureAwait(false);

        // A brand-new server-side session for every login (no session id reuse / fixation).
        var sessionId = await sessions.CreateAsync(user.Id, rememberMe, twoFactorVerified).ConfigureAwait(false);
        var properties = new AuthenticationProperties
        {
            IsPersistent = rememberMe,
            AllowRefresh = true,
            // Non-persistent sessions get the cookie handler's ExpireTimeSpan (SessionHours).
            ExpiresUtc = rememberMe ? now.AddDays(settings.Value.RememberMeDays) : null,
        };
        properties.Items[SessionManager.SessionIdItem] = sessionId;

        await signInManager.SignInAsync(user, properties, authenticationMethod: twoFactorVerified ? "mfa" : "pwd")
            .ConfigureAwait(false);
        LogSucceeded(logger, user.Id, rememberMe);
        await events.RecordAsync(SecurityEventTypes.LoginSucceeded, user.Id, details: twoFactorVerified ? "mfa" : "pwd")
            .ConfigureAwait(false);
        return sessionId;
    }

    /// <summary>
    /// Every wrong attempt counts towards the lockout, also when several arrive at once: when another request
    /// changed the row first, the current values are read and the attempt is counted again.
    /// </summary>
    private async Task CountFailedAttemptAsync(ApplicationUser user)
    {
        const int maxTries = 20;
        for (var attempt = 1; ; attempt++)
        {
            var result = await userManager.AccessFailedAsync(user).ConfigureAwait(false);
            if (result.Succeeded)
            {
                return;
            }

            // Also drops the unsaved change, which would make the next save fail.
            await db.Entry(user).ReloadAsync().ConfigureAwait(false);
            if (await userManager.IsLockedOutAsync(user).ConfigureAwait(false))
            {
                return;
            }

            if (attempt == maxTries)
            {
                throw new InvalidOperationException("The failed sign-in could not be counted.");
            }
        }
    }

    private Task<int> ResetFailedAttemptsAsync(Guid userId) =>
        db.Users.Where(u => u.Id == userId && u.AccessFailedCount != 0)
            .ExecuteUpdateAsync(update => update.SetProperty(u => u.AccessFailedCount, 0));

    // Identifiers are never logged: users sometimes type their password into the username field.
    [LoggerMessage(EventId = 2000, Level = LogLevel.Information, Message = "User {UserId} signed in (persistent: {Persistent})")]
    private static partial void LogSucceeded(ILogger logger, Guid userId, bool persistent);

    [LoggerMessage(EventId = 2001, Level = LogLevel.Warning, Message = "Failed sign-in: unknown identifier")]
    private static partial void LogUnknownIdentifier(ILogger logger);

    [LoggerMessage(EventId = 2002, Level = LogLevel.Warning, Message = "Failed sign-in for user {UserId}: wrong password")]
    private static partial void LogWrongPassword(ILogger logger, Guid userId);

    [LoggerMessage(EventId = 2003, Level = LogLevel.Warning, Message = "Sign-in rejected for user {UserId}: account locked out")]
    private static partial void LogLockedOut(ILogger logger, Guid userId);

    [LoggerMessage(EventId = 2004, Level = LogLevel.Warning, Message = "Sign-in rejected for user {UserId}: account inactive")]
    private static partial void LogInactive(ILogger logger, Guid userId);
}
