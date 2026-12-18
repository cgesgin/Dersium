using System.Security.Cryptography;
using System.Text;

namespace SchoolPlatform.SharedKernel.Security;

/// <summary>
/// High-entropy URL-safe tokens (links, challenges). Only the SHA-256 hash is stored, so a
/// database leak does not reveal usable tokens. 256-bit random tokens do not need a slow hash.
/// </summary>
public static class SecureTokens
{
    public const int MaxTokenLength = 128;

    public static string Create(int bytes = 32) =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(bytes))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static string Hash(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }

    /// <summary>Cheap shape check before any database lookup.</summary>
    public static bool LooksValid(string? token) =>
        !string.IsNullOrEmpty(token)
        && token.Length is >= 16 and <= MaxTokenLength
        && token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
}
