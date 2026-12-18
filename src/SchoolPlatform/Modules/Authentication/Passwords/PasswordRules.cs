using Microsoft.AspNetCore.Identity;
using SchoolPlatform.Modules.Authentication.Domain;

namespace SchoolPlatform.Modules.Authentication.Passwords;

/// <summary>
/// Password policy shown in the interface: "En az 8 karakter; harf ve rakam içermeli."
/// (length and digit via Identity options, the letter requirement here).
/// </summary>
internal sealed class LetterRequiredPasswordValidator : IPasswordValidator<ApplicationUser>
{
    public Task<IdentityResult> ValidateAsync(UserManager<ApplicationUser> manager, ApplicationUser user, string? password) =>
        Task.FromResult(password is not null && password.Any(char.IsLetter)
            ? IdentityResult.Success
            : IdentityResult.Failed(new IdentityError { Code = "PasswordRequiresLetter", Description = "Şifre en az bir harf içermelidir." }));
}

/// <summary>User names: 3–64 characters, starting with a letter or digit (characters are limited by Identity options).</summary>
internal sealed class UserNameRulesValidator : IUserValidator<ApplicationUser>
{
    public const int MinLength = 3;
    public const int MaxLength = 64;

    public Task<IdentityResult> ValidateAsync(UserManager<ApplicationUser> manager, ApplicationUser user)
    {
        ArgumentNullException.ThrowIfNull(user);
        var name = user.UserName ?? string.Empty;
        if (name.Length is < MinLength or > MaxLength)
        {
            return Task.FromResult(IdentityResult.Failed(new IdentityError
            {
                Code = "InvalidUserNameLength",
                Description = $"Kullanıcı adı {MinLength}–{MaxLength} karakter olmalıdır.",
            }));
        }

        if (!char.IsAsciiLetterOrDigit(name[0]))
        {
            return Task.FromResult(IdentityResult.Failed(new IdentityError
            {
                Code = "InvalidUserNameStart",
                Description = "Kullanıcı adı bir harf veya rakamla başlamalıdır.",
            }));
        }

        return Task.FromResult(IdentityResult.Success);
    }
}

internal static class PasswordRules
{
    public const int MinLength = 8;
    public const int MaxLength = 128;

    public static async Task<string[]> ValidateAsync(UserManager<ApplicationUser> userManager, ApplicationUser user, string password)
    {
        if (password.Length > MaxLength)
        {
            return [$"Şifre en fazla {MaxLength} karakter olabilir."];
        }

        var messages = new List<string>();
        foreach (var validator in userManager.PasswordValidators)
        {
            var result = await validator.ValidateAsync(userManager, user, password).ConfigureAwait(false);
            messages.AddRange(result.Errors.Select(e => e.Description));
        }

        return messages.Distinct().ToArray();
    }
}

/// <summary>Turkish, user-facing Identity messages.</summary>
internal sealed class TurkishIdentityErrorDescriber : IdentityErrorDescriber
{
    public override IdentityError DuplicateUserName(string userName) =>
        new() { Code = nameof(DuplicateUserName), Description = "Bu kullanıcı adı kullanılıyor." };

    public override IdentityError DuplicateEmail(string email) =>
        new() { Code = nameof(DuplicateEmail), Description = "Bu e-posta adresiyle kayıtlı bir hesap var." };

    public override IdentityError InvalidUserName(string? userName) =>
        new() { Code = nameof(InvalidUserName), Description = "Kullanıcı adı yalnızca harf, rakam ve . _ - karakterlerini içerebilir." };

    public override IdentityError InvalidEmail(string? email) =>
        new() { Code = nameof(InvalidEmail), Description = "Geçerli bir e-posta adresi girin." };

    public override IdentityError PasswordTooShort(int length) =>
        new() { Code = nameof(PasswordTooShort), Description = $"Şifre en az {length} karakter olmalıdır." };

    public override IdentityError PasswordRequiresDigit() =>
        new() { Code = nameof(PasswordRequiresDigit), Description = "Şifre en az bir rakam içermelidir." };

    public override IdentityError PasswordRequiresLower() =>
        new() { Code = nameof(PasswordRequiresLower), Description = "Şifre en az bir küçük harf içermelidir." };

    public override IdentityError PasswordRequiresUpper() =>
        new() { Code = nameof(PasswordRequiresUpper), Description = "Şifre en az bir büyük harf içermelidir." };

    public override IdentityError PasswordRequiresNonAlphanumeric() =>
        new() { Code = nameof(PasswordRequiresNonAlphanumeric), Description = "Şifre en az bir sembol içermelidir." };

    public override IdentityError PasswordRequiresUniqueChars(int uniqueChars) =>
        new() { Code = nameof(PasswordRequiresUniqueChars), Description = $"Şifre en az {uniqueChars} farklı karakter içermelidir." };

    public override IdentityError DefaultError() =>
        new() { Code = nameof(DefaultError), Description = "İşlem tamamlanamadı. Lütfen tekrar deneyin." };
}
