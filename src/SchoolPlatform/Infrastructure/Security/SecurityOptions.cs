namespace SchoolPlatform.Infrastructure.Security;

/// <summary>Cross-cutting security settings, bound from the "Security" section.</summary>
public sealed class SecurityOptions
{
    public const string SectionName = "Security";

    /// <summary>
    /// When true (default), authentication and CSRF cookies are marked Secure and use the
    /// "__Host-" prefix, so they are only sent over HTTPS. Only Development may turn this off
    /// to allow plain-HTTP local runs.
    /// </summary>
    public bool RequireSecureCookies { get; init; } = true;

    /// <summary>
    /// Optional folder for ASP.NET Core Data Protection keys (cookie encryption).
    /// Set this in production so keys survive restarts and are shared between instances.
    /// </summary>
    public string? DataProtectionKeysPath { get; init; }

    /// <summary>Requests per client IP and window for public forms (password reset, applications, invitations, 2FA).</summary>
    public int PublicFormRateLimitPermits { get; init; } = 20;

    public int PublicFormRateLimitWindowSeconds { get; init; } = 300;

    /// <summary>Returns the cookie name with the "__Host-" prefix when secure cookies are required.</summary>
    public string CookieName(string baseName) => RequireSecureCookies ? "__Host-" + baseName : baseName;
}
