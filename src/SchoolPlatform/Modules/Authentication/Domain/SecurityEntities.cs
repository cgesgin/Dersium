namespace SchoolPlatform.Modules.Authentication.Domain;

/// <summary>Platform-level role names (separate from school roles).</summary>
public static class PlatformRoles
{
    public const string PlatformAdmin = "PlatformAdmin";
}

/// <summary>A platform-level role granted to a user (e.g. platform administrator).</summary>
public sealed class PlatformRoleAssignment
{
    public const int RoleMaxLength = 50;

    public Guid Id { get; init; }

    public Guid UserId { get; init; }

    public required string Role { get; init; }

    public DateTimeOffset GrantedAtUtc { get; init; }

    /// <summary>Who granted it ("cli" for the operator tool).</summary>
    public required string GrantedBy { get; init; }
}

/// <summary>
/// TOTP (RFC 6238) authenticator of a user. The shared secret is stored encrypted with
/// ASP.NET Core Data Protection. It is returned once, to its own user, while setup is pending.
/// </summary>
public sealed class UserTwoFactor
{
    public Guid UserId { get; init; }

    /// <summary>Data-Protection-encrypted Base32 secret.</summary>
    public required string ProtectedSecret { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>Null until the user proved possession with a valid code.</summary>
    public DateTimeOffset? EnabledAtUtc { get; set; }

    /// <summary>Highest TOTP time step accepted so far (a code can be used only once).</summary>
    public long LastUsedTimeStep { get; set; }
}

/// <summary>Single-use recovery code; only its SHA-256 hash is stored.</summary>
public sealed class UserRecoveryCode
{
    public Guid Id { get; init; }

    public Guid UserId { get; init; }

    public required string CodeHash { get; init; }

    public DateTimeOffset? UsedAtUtc { get; set; }
}

/// <summary>
/// Pending two-factor sign-in: created after a correct password, consumed by one successful
/// code verification. It is not an authenticated session. Only the token's hash is stored.
/// </summary>
public sealed class LoginChallenge
{
    public required string TokenHash { get; init; }

    public Guid UserId { get; init; }

    public bool RememberMe { get; init; }

    public string? ReturnUrl { get; init; }

    public DateTimeOffset CreatedAtUtc { get; init; }

    public DateTimeOffset ExpiresAtUtc { get; init; }

    public int FailedAttempts { get; set; }

    public DateTimeOffset? ConsumedAtUtc { get; set; }
}

public enum PasswordTokenPurpose
{
    /// <summary>"Forgot password" link.</summary>
    Reset = 0,

    /// <summary>First password of an account created on school approval.</summary>
    Activation = 1,
}

/// <summary>Password reset / activation link token. Time-limited, single-use; only its hash is stored.</summary>
public sealed class PasswordResetToken
{
    public Guid Id { get; init; }

    public Guid UserId { get; init; }

    public required string TokenHash { get; init; }

    public PasswordTokenPurpose Purpose { get; init; }

    public DateTimeOffset CreatedAtUtc { get; init; }

    public DateTimeOffset ExpiresAtUtc { get; init; }

    public DateTimeOffset? UsedAtUtc { get; set; }
}

/// <summary>Security audit record. Never contains passwords, tokens or secrets.</summary>
public sealed class SecurityEvent
{
    public const int TypeMaxLength = 64;
    public const int IpMaxLength = 45;
    public const int UserAgentMaxLength = 256;
    public const int DetailsMaxLength = 500;

    public long Id { get; init; }

    public DateTimeOffset OccurredAtUtc { get; init; }

    public required string EventType { get; init; }

    public Guid? UserId { get; init; }

    public Guid? OkulId { get; init; }

    public string? IpAddress { get; init; }

    public string? UserAgent { get; init; }

    public string? Details { get; init; }
}
