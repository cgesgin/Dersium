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

    /// <summary>Given name(s); <see cref="DisplayName"/> is kept in step with it (see <see cref="SetName"/>).</summary>
    public string? GivenName { get; set; }

    public string? FamilyName { get; set; }

    /// <summary>Optional job title the user typed (information only; it grants nothing).</summary>
    public string? Title { get; set; }

    /// <summary>Email the user about password and two-factor changes.</summary>
    public bool SecurityAlerts { get; set; } = true;

    /// <summary>Inactive accounts cannot sign in; existing sessions are revoked on deactivation.</summary>
    public bool IsActive { get; set; } = true;

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset? LastLoginAtUtc { get; set; }

    public void SetName(string? givenName, string? familyName)
    {
        GivenName = givenName;
        FamilyName = familyName;
        var full = $"{givenName} {familyName}".Trim();
        DisplayName = full.Length == 0 ? null : full;
    }

    /// <summary>Sets the name from one text: everything after the last space is the family name.</summary>
    public void SetFullName(string? fullName)
    {
        var name = fullName?.Trim() ?? string.Empty;
        var space = name.LastIndexOf(' ');
        if (space < 0)
        {
            SetName(name.Length == 0 ? null : name, null);
        }
        else
        {
            SetName(name[..space].TrimEnd(), name[(space + 1)..]);
        }
    }
}
