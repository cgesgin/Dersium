using SchoolPlatform.Infrastructure.Email;
using SchoolPlatform.Infrastructure.Persistence;
using SchoolPlatform.Infrastructure.Security;
using SchoolPlatform.Infrastructure.Web;

namespace SchoolPlatform.Infrastructure.Hosting;

/// <summary>
/// Settings a Production server cannot do without. The server refuses to start while one is missing,
/// instead of failing later in front of a user. Messages name the setting and never repeat its value.
/// </summary>
internal static class ProductionReadiness
{
    private const string KeysPath = $"{SecurityOptions.SectionName}:{nameof(SecurityOptions.DataProtectionKeysPath)}";

    public static IReadOnlyList<string> FindProblems(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var problems = new List<string>(FindCommandProblems(configuration));
        var app = configuration.GetSection(AppOptions.SectionName).Get<AppOptions>() ?? new AppOptions();
        var security = configuration.GetSection(SecurityOptions.SectionName).Get<SecurityOptions>() ?? new SecurityOptions();
        var email = configuration.GetSection(EmailOptions.SectionName).Get<EmailOptions>() ?? new EmailOptions();

        var isPublicAddressValid = IsHttps(app.PublicBaseUrl, out var publicAddress);
        Require(isPublicAddressValid, "App:PublicBaseUrl must be the public https:// address; emailed links are built from it.");
        Require(AllowsOnlyNamedHosts(configuration["AllowedHosts"], isPublicAddressValid ? publicAddress!.Host : null),
            "AllowedHosts must list the public host name(s) of App:PublicBaseUrl, not \"*\".");
        Require(security.RequireSecureCookies, "Security:RequireSecureCookies must stay true.");
        Require(configuration.GetValue("Authentication:RequirePlatformAdminTwoFactor", true),
            "Authentication:RequirePlatformAdminTwoFactor must stay true; administrators can reach every school.");
        Require(email.Provider == EmailProvider.Smtp, "Email:Provider must be Smtp; invitations and password resets are sent by email.");
        Require(email.Provider != EmailProvider.Smtp || email.Smtp.EnableSsl, "Email:Smtp:EnableSsl must stay true; messages carry secret links.");
        return problems;

        void Require(bool condition, string problem)
        {
            if (!condition)
            {
                problems.Add(problem);
            }
        }
    }

    /// <summary>
    /// Legal pages that still have a blank to fill in (<c>ds-fill</c>) or the draft mark (<c>data-draft</c>).
    /// People accept these texts, so an unfinished one must not go live.
    /// </summary>
    public static IReadOnlyList<string> FindUnfinishedPages(string contentRootPath)
    {
        var folder = Path.Combine(contentRootPath, "Pages", "legal");
        return [.. Directory.EnumerateFiles(folder, "*.html")
            .Where(file => File.ReadAllText(file) is var html
                           && (html.Contains("ds-fill", StringComparison.Ordinal) || html.Contains("data-draft", StringComparison.Ordinal)))
            .Select(file => $"Pages/legal/{Path.GetFileName(file)} is a draft; fill in the marked blanks and remove the draft mark.")
            .Order(StringComparer.Ordinal)];
    }

    /// <summary>
    /// The subset the account commands need. The key folder matters there too: authenticator secrets written
    /// with other keys than the server's could never be read by it.
    /// </summary>
    public static IReadOnlyList<string> FindCommandProblems(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var problems = new List<string>();
        if (string.IsNullOrWhiteSpace(configuration.GetConnectionString(DatabaseOptions.ConnectionStringName)))
        {
            problems.Add($"ConnectionStrings:{DatabaseOptions.ConnectionStringName} is not set.");
        }

        var keysPath = configuration[KeysPath];
        if (string.IsNullOrWhiteSpace(keysPath) || !Path.IsPathFullyQualified(keysPath))
        {
            problems.Add($"{KeysPath} must be an absolute path outside the application folder; sessions and two-factor secrets depend on these keys.");
        }
        else if (!IsWritable(keysPath))
        {
            problems.Add($"{KeysPath} is not writable by this process.");
        }

        return problems;
    }

    private static bool IsHttps(string? url, out Uri? uri) =>
        Uri.TryCreate(url, UriKind.Absolute, out uri) && uri.Scheme == Uri.UriSchemeHttps;

    private static bool AllowsOnlyNamedHosts(string? allowedHosts, string? publicHost)
    {
        var hosts = (allowedHosts ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return hosts.Length > 0
               && !hosts.Contains("*")
               && (publicHost is null || hosts.Any(h => h.StartsWith("*.", StringComparison.Ordinal)
                   ? publicHost.EndsWith(h[1..], StringComparison.OrdinalIgnoreCase)
                   : string.Equals(h, publicHost, StringComparison.OrdinalIgnoreCase)));
    }

    private static bool IsWritable(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            var probe = Path.Combine(folder, $".write-test-{Guid.NewGuid():N}");
            using (File.Create(probe, 1, FileOptions.DeleteOnClose))
            {
                return true;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
