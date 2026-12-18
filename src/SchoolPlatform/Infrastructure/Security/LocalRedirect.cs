namespace SchoolPlatform.Infrastructure.Security;

/// <summary>Open-redirect protection: only same-site, path-relative URLs are accepted.</summary>
public static class LocalRedirect
{
    public const int MaxLength = 2048;

    /// <summary>
    /// True for URLs such as "/dashboard" or "/a/b?x=1". Rejects absolute URLs,
    /// protocol-relative ("//host"), backslash tricks ("/\host"), control characters
    /// and anything that does not start with a single "/".
    /// </summary>
    public static bool IsLocalUrl(string? url)
    {
        if (string.IsNullOrEmpty(url) || url.Length > MaxLength || url[0] != '/')
        {
            return false;
        }

        if (url.Length == 1)
        {
            return true;
        }

        if (url[1] is '/' or '\\')
        {
            return false;
        }

        foreach (var c in url)
        {
            if (char.IsControl(c) || c == '\\')
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Returns <paramref name="url"/> when it is local, otherwise <paramref name="fallback"/>.</summary>
    public static string OrDefault(string? url, string fallback) => IsLocalUrl(url) ? url! : fallback;
}
