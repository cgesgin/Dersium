using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using SchoolPlatform.Modules.Authentication.Domain;
using SchoolPlatform.Modules.Authentication.Persistence;
using SchoolPlatform.SharedKernel.Identity;
using SchoolPlatform.SharedKernel.Security;

namespace SchoolPlatform.Modules.Authentication.TwoFactor;

internal sealed record TwoFactorSetup(string Base32Secret, string ProvisioningUri);

internal enum TwoFactorCodeResult
{
    Invalid,
    TotpAccepted,
    RecoveryCodeAccepted,
}

/// <summary>
/// TOTP authenticator management and verification. Secrets are encrypted with Data Protection,
/// accepted codes cannot be replayed (time step must increase) and recovery codes are stored
/// as SHA-256 hashes and are single-use.
/// </summary>
internal sealed class TwoFactorService(
    AuthDbContext db,
    IDataProtectionProvider dataProtection,
    TimeProvider timeProvider,
    ISecurityEventLog events)
{
    public const string Issuer = "Dersium";
    public const int RecoveryCodeCount = 10;
    private const string Purpose = "SchoolPlatform.TwoFactor.Secret.v1";

    private IDataProtector Protector => dataProtection.CreateProtector(Purpose);

    public Task<bool> IsEnabledAsync(Guid userId) =>
        db.UserTwoFactors.AnyAsync(t => t.UserId == userId && t.EnabledAtUtc != null);

    /// <summary>When the authenticator was turned on; null while it is off.</summary>
    public Task<DateTimeOffset?> EnabledAtAsync(Guid userId) =>
        db.UserTwoFactors.Where(t => t.UserId == userId).Select(t => t.EnabledAtUtc).FirstOrDefaultAsync();

    /// <summary>Starts (or restarts) authenticator setup. The secret is shown once: in the operator CLI or on the user's own security page.</summary>
    public async Task<TwoFactorSetup> BeginSetupAsync(Guid userId, string accountName)
    {
        var secret = Totp.ToBase32(Totp.NewSecret());
        var existing = await db.UserTwoFactors.FirstOrDefaultAsync(t => t.UserId == userId).ConfigureAwait(false);
        var now = timeProvider.GetUtcNow();
        if (existing is null)
        {
            db.UserTwoFactors.Add(new UserTwoFactor
            {
                UserId = userId,
                ProtectedSecret = Protector.Protect(secret),
                CreatedAtUtc = now,
            });
        }
        else
        {
            existing.ProtectedSecret = Protector.Protect(secret);
            existing.CreatedAtUtc = now;
            existing.EnabledAtUtc = null;
            existing.LastUsedTimeStep = 0;
        }

        await db.SaveChangesAsync().ConfigureAwait(false);
        return new TwoFactorSetup(secret, Totp.ProvisioningUri(Issuer, accountName, secret));
    }

    /// <summary>Completes setup with a valid code; returns new recovery codes (shown once), or null for a wrong code.</summary>
    public async Task<IReadOnlyList<string>?> ConfirmSetupAsync(Guid userId, string code)
    {
        var twoFactor = await db.UserTwoFactors.FirstOrDefaultAsync(t => t.UserId == userId).ConfigureAwait(false);
        if (twoFactor is null)
        {
            return null;
        }

        var step = Totp.Match(Secret(twoFactor), Normalize(code), timeProvider.GetUtcNow());
        if (step is null)
        {
            return null;
        }

        twoFactor.EnabledAtUtc = timeProvider.GetUtcNow();
        twoFactor.LastUsedTimeStep = step.Value;

        var codes = await ReplaceRecoveryCodesAsync(userId).ConfigureAwait(false);
        await events.RecordAsync(SecurityEventTypes.TwoFactorEnabled, userId).ConfigureAwait(false);
        return codes;
    }

    /// <summary>Replaces every recovery code; the new ones are returned once and stored only as hashes.</summary>
    public async Task<IReadOnlyList<string>> RenewRecoveryCodesAsync(Guid userId)
    {
        var codes = await ReplaceRecoveryCodesAsync(userId).ConfigureAwait(false);
        await events.RecordAsync(SecurityEventTypes.RecoveryCodesRenewed, userId).ConfigureAwait(false);
        return codes;
    }

    public Task<int> CountRecoveryCodesAsync(Guid userId) =>
        db.UserRecoveryCodes.CountAsync(c => c.UserId == userId && c.UsedAtUtc == null);

    /// <summary>Removes the authenticator and its recovery codes. Callers verify a code and the "mandatory" rule first.</summary>
    public async Task DisableAsync(Guid userId)
    {
        await db.UserTwoFactors.Where(t => t.UserId == userId).ExecuteDeleteAsync().ConfigureAwait(false);
        await db.UserRecoveryCodes.Where(c => c.UserId == userId).ExecuteDeleteAsync().ConfigureAwait(false);
        await events.RecordAsync(SecurityEventTypes.TwoFactorDisabled, userId).ConfigureAwait(false);
    }

    private async Task<IReadOnlyList<string>> ReplaceRecoveryCodesAsync(Guid userId)
    {
        await db.UserRecoveryCodes.Where(c => c.UserId == userId).ExecuteDeleteAsync().ConfigureAwait(false);
        var codes = new List<string>(RecoveryCodeCount);
        for (var i = 0; i < RecoveryCodeCount; i++)
        {
            var raw = Totp.ToBase32(RandomNumberGenerator.GetBytes(7))[..10].ToLowerInvariant();
            var formatted = $"{raw[..5]}-{raw[5..]}";
            codes.Add(formatted);
            db.UserRecoveryCodes.Add(new UserRecoveryCode { UserId = userId, CodeHash = SecureTokens.Hash(raw) });
        }

        await db.SaveChangesAsync().ConfigureAwait(false);
        return codes;
    }

    /// <summary>Checks a 6-digit authenticator code or a recovery code (each usable once).</summary>
    public async Task<TwoFactorCodeResult> VerifyAsync(Guid userId, string? code)
    {
        var normalized = Normalize(code);
        if (normalized.Length == 0 || normalized.Length > 32)
        {
            return TwoFactorCodeResult.Invalid;
        }

        var twoFactor = await db.UserTwoFactors
            .FirstOrDefaultAsync(t => t.UserId == userId && t.EnabledAtUtc != null).ConfigureAwait(false);
        if (twoFactor is null)
        {
            return TwoFactorCodeResult.Invalid;
        }

        if (normalized.Length == Totp.Digits && normalized.All(char.IsAsciiDigit))
        {
            var step = Totp.Match(Secret(twoFactor), normalized, timeProvider.GetUtcNow());
            if (step is null || step.Value <= twoFactor.LastUsedTimeStep)
            {
                return TwoFactorCodeResult.Invalid; // wrong, or already used (replay)
            }

            twoFactor.LastUsedTimeStep = step.Value;
            await db.SaveChangesAsync().ConfigureAwait(false);
            return TwoFactorCodeResult.TotpAccepted;
        }

        var hash = SecureTokens.Hash(normalized.ToLowerInvariant());
        var recovery = await db.UserRecoveryCodes
            .FirstOrDefaultAsync(c => c.UserId == userId && c.CodeHash == hash && c.UsedAtUtc == null).ConfigureAwait(false);
        if (recovery is null)
        {
            return TwoFactorCodeResult.Invalid;
        }

        recovery.UsedAtUtc = timeProvider.GetUtcNow();
        await db.SaveChangesAsync().ConfigureAwait(false);
        await events.RecordAsync(SecurityEventTypes.RecoveryCodeUsed, userId).ConfigureAwait(false);
        return TwoFactorCodeResult.RecoveryCodeAccepted;
    }

    /// <summary>Test/CLI helper: the current code for a user's authenticator.</summary>
    internal async Task<string?> CurrentCodeForTestingAsync(Guid userId, DateTimeOffset at)
    {
        var twoFactor = await db.UserTwoFactors.FirstOrDefaultAsync(t => t.UserId == userId).ConfigureAwait(false);
        return twoFactor is null ? null : Totp.Compute(Secret(twoFactor), Totp.TimeStep(at));
    }

    private byte[] Secret(UserTwoFactor twoFactor) => Totp.FromBase32(Protector.Unprotect(twoFactor.ProtectedSecret));

    private static string Normalize(string? code) =>
        new((code ?? string.Empty).Where(c => !char.IsWhiteSpace(c) && c != '-').ToArray());
}
