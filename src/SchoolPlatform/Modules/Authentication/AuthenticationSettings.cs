using System.ComponentModel.DataAnnotations;

namespace SchoolPlatform.Modules.Authentication;

/// <summary>Authentication behaviour, bound from the "Authentication" section.</summary>
public sealed class AuthenticationSettings
{
    public const string SectionName = "Authentication";

    /// <summary>Lifetime of a normal (non "Remember Me") session; sliding.</summary>
    [Range(1, 24)]
    public int SessionHours { get; init; } = 8;

    /// <summary>Lifetime of a persistent "Remember Me" session; sliding.</summary>
    [Range(1, 90)]
    public int RememberMeDays { get; init; } = 14;

    [Range(3, 20)]
    public int MaxFailedAccessAttempts { get; init; } = 5;

    [Range(1, 1440)]
    public int LockoutMinutes { get; init; } = 15;

    /// <summary>Login attempts allowed per client IP within <see cref="LoginRateLimitWindowSeconds"/>.</summary>
    [Range(1, 10_000)]
    public int LoginRateLimitPermits { get; init; } = 10;

    [Range(1, 3600)]
    public int LoginRateLimitWindowSeconds { get; init; } = 60;

    /// <summary>How often the security stamp (account changes) is re-validated for active sessions.</summary>
    [Range(1, 60)]
    public int SecurityStampValidationMinutes { get; init; } = 5;

    /// <summary>How long a pending two-factor sign-in (after a correct password) stays valid.</summary>
    [Range(1, 30)]
    public int TwoFactorChallengeMinutes { get; init; } = 5;

    /// <summary>Wrong codes allowed per pending two-factor sign-in before the user must start again.</summary>
    [Range(1, 20)]
    public int TwoFactorMaxAttempts { get; init; } = 5;

    /// <summary>
    /// Platform administrators must sign in with an authenticator. Switched off only for local development;
    /// a Production server refuses to start without it.
    /// </summary>
    public bool RequirePlatformAdminTwoFactor { get; init; } = true;

    /// <summary>Lifetime of a "forgot password" link.</summary>
    [Range(5, 1440)]
    public int PasswordResetTokenMinutes { get; init; } = 60;

    /// <summary>Lifetime of the first-password link sent when a school application is approved.</summary>
    [Range(1, 168)]
    public int ActivationTokenHours { get; init; } = 72;

    /// <summary>Minimum time between two reset emails for the same account.</summary>
    [Range(0, 3600)]
    public int PasswordResetCooldownSeconds { get; init; } = 60;

    /// <summary>Security audit records older than this are deleted.</summary>
    [Range(30, 3650)]
    public int SecurityEventRetentionDays { get; init; } = 365;
}
