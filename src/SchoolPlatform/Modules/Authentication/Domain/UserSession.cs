namespace SchoolPlatform.Modules.Authentication.Domain;

/// <summary>
/// Server-side record of one signed-in browser session. Its random <see cref="Id"/> travels
/// inside the encrypted authentication cookie; every request checks that the row still
/// exists, so deleting it (logout, re-login, deactivation) invalidates that cookie at once.
/// </summary>
public sealed class UserSession
{
    public const int IdMaxLength = 64;
    public const int DeviceLabelMaxLength = 60;

    public required string Id { get; init; }

    public Guid UserId { get; init; }

    public bool IsPersistent { get; init; }

    public DateTimeOffset CreatedAtUtc { get; init; }

    public DateTimeOffset LastSeenAtUtc { get; set; }

    /// <summary>Sliding server-side expiry (extended while the session is used).</summary>
    public DateTimeOffset ExpiresAtUtc { get; set; }

    /// <summary>
    /// The school selected in this session (trusted tenant source). Set only after the
    /// membership was verified; re-verified on every request.
    /// </summary>
    public Guid? ActiveOkulId { get; set; }

    /// <summary>Coarse device name such as "Chrome, Windows"; the raw User-Agent and IP address are not kept here.</summary>
    public string? DeviceLabel { get; init; }

    /// <summary>True when the sign-in completed a two-factor (TOTP / recovery code) check.</summary>
    public bool TwoFactorVerified { get; init; }
}
