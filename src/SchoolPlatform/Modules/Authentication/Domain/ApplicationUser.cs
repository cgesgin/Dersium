using Microsoft.AspNetCore.Identity;

namespace SchoolPlatform.Modules.Authentication.Domain;

/// <summary>
/// Platform-wide user account (ASP.NET Core Identity). One person = one account.
/// Accounts are deliberately independent of schools: school relationships are
/// SchoolMembership records (Schools module), so one account can belong to many schools.
/// </summary>
public sealed class ApplicationUser : IdentityUser<Guid>
{
    public const int DisplayNameMaxLength = 100;

    /// <summary>Optional human-readable name shown in the UI.</summary>
    public string? DisplayName { get; set; }

    /// <summary>Inactive accounts cannot sign in; existing sessions are revoked on deactivation.</summary>
    public bool IsActive { get; set; } = true;

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset? LastLoginAtUtc { get; set; }
}
