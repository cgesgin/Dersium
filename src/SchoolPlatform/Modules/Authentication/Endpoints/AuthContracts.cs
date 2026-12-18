using SchoolPlatform.Infrastructure.Security;
using SchoolPlatform.Modules.Authentication.Domain;
using SchoolPlatform.Modules.Authentication.Passwords;

namespace SchoolPlatform.Modules.Authentication.Endpoints;

public sealed record LoginRequest(string? Identifier, string? Password, bool RememberMe = false, string? ReturnUrl = null)
{
    public const int IdentifierMaxLength = 256;

    /// <summary>Upper bound protects the server from hashing huge inputs.</summary>
    public const int PasswordMaxLength = 128;

    /// <summary>Server-side validation; messages are shown to the user (Turkish).</summary>
    public Dictionary<string, string[]> Validate()
    {
        var errors = new Dictionary<string, string[]>();
        ValidateIdentifier(Identifier, errors);

        if (string.IsNullOrEmpty(Password))
        {
            errors["password"] = ["Şifre zorunludur."];
        }
        else if (Password.Length > PasswordMaxLength)
        {
            errors["password"] = [$"Şifre en fazla {PasswordMaxLength} karakter olabilir."];
        }

        if (ReturnUrl is { Length: > LocalRedirect.MaxLength })
        {
            errors["returnUrl"] = ["Dönüş adresi çok uzun."];
        }

        return errors;
    }

    internal static void ValidateIdentifier(string? value, Dictionary<string, string[]> errors)
    {
        var identifier = value?.Trim();
        if (string.IsNullOrEmpty(identifier))
        {
            errors["identifier"] = ["E-posta adresi veya kullanıcı adı zorunludur."];
        }
        else if (identifier.Length > IdentifierMaxLength)
        {
            errors["identifier"] = [$"E-posta adresi veya kullanıcı adı en fazla {IdentifierMaxLength} karakter olabilir."];
        }
        else if (identifier.Any(char.IsControl))
        {
            errors["identifier"] = ["E-posta adresi veya kullanıcı adı geçersiz karakter içeriyor."];
        }
    }
}

/// <summary>The only user data the API exposes. Never add Identity internals (hashes, stamps, lockout data).</summary>
public sealed record UserSummary(string UserName, string? DisplayName, string? Email)
{
    internal static UserSummary From(ApplicationUser user) =>
        new(user.UserName ?? string.Empty, user.DisplayName, user.Email);
}

public static class LoginResponseStatus
{
    public const string SignedIn = "signed_in";
    public const string TwoFactorRequired = "two_factor_required";
}

/// <summary>
/// <see cref="Status"/> "signed_in": a session exists, go to <see cref="RedirectUrl"/>.
/// "two_factor_required": no session yet; continue at <see cref="RedirectUrl"/> (/login/verify).
/// </summary>
public sealed record LoginResponse(string Status, UserSummary? User, string RedirectUrl);

public sealed record AuthStatusResponse(bool IsAuthenticated, UserSummary? User);

public sealed record TwoFactorRequest(string? Code);

public sealed record RedirectResponse(string RedirectUrl);

public sealed record ForgotPasswordRequest(string? Identifier)
{
    public Dictionary<string, string[]> Validate()
    {
        var errors = new Dictionary<string, string[]>();
        LoginRequest.ValidateIdentifier(Identifier, errors);
        return errors;
    }
}

/// <summary><see cref="MaskedEmail"/> is only derived from what the user typed (never from the account).</summary>
public sealed record ForgotPasswordResponse(string? MaskedEmail);

public sealed record TokenRequest(string? Token);

public sealed record ResetPasswordRequest(string? Token, string? Password, string? PasswordConfirm)
{
    public Dictionary<string, string[]> Validate()
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrEmpty(Password))
        {
            errors["password"] = ["Şifre zorunludur."];
        }
        else if (Password.Length > PasswordRules.MaxLength)
        {
            errors["password"] = [$"Şifre en fazla {PasswordRules.MaxLength} karakter olabilir."];
        }

        if (string.IsNullOrEmpty(PasswordConfirm))
        {
            errors["passwordConfirm"] = ["Şifreyi tekrar girin."];
        }
        else if (!string.Equals(Password, PasswordConfirm, StringComparison.Ordinal))
        {
            errors["passwordConfirm"] = ["Şifreler eşleşmiyor."];
        }

        return errors;
    }
}
