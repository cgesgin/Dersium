using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SchoolPlatform.Infrastructure.Email;
using SchoolPlatform.Modules.Authentication.Domain;
using SchoolPlatform.Modules.Authentication.Passwords;
using SchoolPlatform.Modules.Authentication.Persistence;
using SchoolPlatform.Modules.Authentication.Sessions;
using SchoolPlatform.Modules.Authentication.TwoFactor;
using SchoolPlatform.SharedKernel.Identity;
using SchoolPlatform.SharedKernel.Validation;

namespace SchoolPlatform.Modules.Authentication.Accounts;

internal enum AccountError
{
    None,
    Validation,
    LockedOut,
    InvalidCode,
    TwoFactorAlreadyEnabled,
    TwoFactorNotEnabled,
    TwoFactorMandatory,

    /// <summary>Platform administrator without an authenticator: only the operator sets it up.</summary>
    TwoFactorSetupByOperator,
}

internal sealed record AccountOutcome(AccountError Error, IReadOnlyDictionary<string, string[]>? Errors = null)
{
    public static readonly AccountOutcome Success = new(AccountError.None);

    public static AccountOutcome Invalid(string field, string message) =>
        new(AccountError.Validation, new Dictionary<string, string[]> { [field] = [message] });
}

/// <summary>
/// What a signed-in user may change about their own account (profile, contact details, password,
/// two-factor). The user always comes from the validated session, never from the request.
/// Wrong passwords and codes count towards the account lockout, exactly like at sign-in.
/// </summary>
internal sealed partial class AccountPortalService(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    AuthDbContext db,
    SessionManager sessions,
    TwoFactorService twoFactor,
    PlatformRoleService platformRoles,
    IEmailSender emailSender,
    ISecurityEventLog events,
    TimeProvider timeProvider,
    ILogger<AccountPortalService> logger)
{
    public async Task<ApplicationUser> GetUserAsync(Guid userId) =>
        await userManager.FindByIdAsync(userId.ToString()).ConfigureAwait(false)
        ?? throw new InvalidOperationException("The session's user does not exist.");

    // ---------------------------------------------------------------- profile and contact details

    public async Task<AccountOutcome> UpdateProfileAsync(ApplicationUser user, string? givenName, string? familyName, string? title)
    {
        var errors = new Dictionary<string, string[]>();
        var given = CheckText(givenName, "givenName", "Adınızı girin.", errors);
        var family = CheckText(familyName, "familyName", "Soyadınızı girin.", errors);
        var newTitle = CheckText(title, "title", null, errors);
        if (errors.Count == 0 && given.Length + 1 + family.Length > ApplicationUser.DisplayNameMaxLength)
        {
            errors["familyName"] = [$"Ad ve soyad birlikte en fazla {ApplicationUser.DisplayNameMaxLength} karakter olabilir."];
        }

        if (errors.Count > 0)
        {
            return new AccountOutcome(AccountError.Validation, errors);
        }

        user.SetName(given, family);
        user.Title = newTitle.Length == 0 ? null : newTitle;
        await SaveAsync(user).ConfigureAwait(false);
        await events.RecordAsync(SecurityEventTypes.ProfileChanged, user.Id, details: "profile").ConfigureAwait(false);
        return AccountOutcome.Success;
    }

    public async Task<AccountOutcome> UpdateContactAsync(ApplicationUser user, string? phone, bool securityAlerts)
    {
        string? normalized = null;
        if (!string.IsNullOrWhiteSpace(phone))
        {
            normalized = ContactFormats.NormalizePhone(phone.Trim());
            if (normalized is null)
            {
                return AccountOutcome.Invalid("phone", "Geçerli bir telefon numarası girin. Örnek: 0532 123 45 67");
            }
        }

        var alertsTurnedOff = user.SecurityAlerts && !securityAlerts;
        user.PhoneNumber = normalized;
        user.SecurityAlerts = securityAlerts;
        await SaveAsync(user).ConfigureAwait(false);
        await events.RecordAsync(SecurityEventTypes.ProfileChanged, user.Id, details: "contact").ConfigureAwait(false);
        if (alertsTurnedOff)
        {
            // Always sent: otherwise a stolen session could silence every later warning.
            await SendAlertAsync(user, "Dersium güvenlik uyarıları kapatıldı", "Dersium hesabınızda güvenlik uyarısı e-postaları kapatıldı.")
                .ConfigureAwait(false);
        }

        return AccountOutcome.Success;
    }

    // ---------------------------------------------------------------- password

    /// <summary>Changes the password, ends every other session and renews the cookie of this one.</summary>
    public async Task<AccountOutcome> ChangePasswordAsync(ApplicationUser user, string sessionId, string currentPassword, string newPassword)
    {
        var confirmed = await ConfirmPasswordAsync(user, currentPassword, "currentPassword", "Mevcut şifreniz hatalı.").ConfigureAwait(false);
        if (confirmed.Error != AccountError.None)
        {
            return confirmed;
        }

        var messages = await PasswordRules.ValidateAsync(userManager, user, newPassword).ConfigureAwait(false);
        if (messages.Length > 0)
        {
            return new AccountOutcome(AccountError.Validation, new Dictionary<string, string[]> { ["password"] = messages });
        }

        user.PasswordHash = userManager.PasswordHasher.HashPassword(user, newPassword);
        // AccessFailedCount stays: resetting it would allow unlimited guesses at the two-factor code.
        // Saves the new hash together with a new security stamp (older cookies stop validating).
        EnsureSucceeded(await userManager.UpdateSecurityStampAsync(user).ConfigureAwait(false));

        var now = timeProvider.GetUtcNow();
        await db.PasswordResetTokens.Where(t => t.UserId == user.Id && t.UsedAtUtc == null)
            .ExecuteUpdateAsync(t => t.SetProperty(x => x.UsedAtUtc, now)).ConfigureAwait(false);
        await sessions.RevokeOthersAsync(user.Id, sessionId).ConfigureAwait(false);
        await signInManager.RefreshSignInAsync(user).ConfigureAwait(false);

        await events.RecordAsync(SecurityEventTypes.PasswordChanged, user.Id).ConfigureAwait(false);
        await NotifyAsync(user, "Dersium şifreniz değişti", "Dersium hesabınızın şifresi değiştirildi ve diğer cihazlardaki oturumlarınız kapatıldı.")
            .ConfigureAwait(false);
        return AccountOutcome.Success;
    }

    // ---------------------------------------------------------------- two-factor

    /// <summary>Starts setup after the password was confirmed. An enabled authenticator is never replaced silently.</summary>
    public async Task<(AccountOutcome Outcome, TwoFactorSetup? Setup)> BeginTwoFactorAsync(ApplicationUser user, string password)
    {
        if (await twoFactor.IsEnabledAsync(user.Id).ConfigureAwait(false))
        {
            return (new AccountOutcome(AccountError.TwoFactorAlreadyEnabled), null);
        }

        if (await platformRoles.IsPlatformAdminAsync(user.Id).ConfigureAwait(false))
        {
            return (new AccountOutcome(AccountError.TwoFactorSetupByOperator), null);
        }

        var confirmed = await ConfirmPasswordAsync(user, password, "password", "Şifreniz hatalı.").ConfigureAwait(false);
        return confirmed.Error != AccountError.None
            ? (confirmed, null)
            : (AccountOutcome.Success, await twoFactor.BeginSetupAsync(user.Id, user.Email ?? user.UserName!).ConfigureAwait(false));
    }

    public async Task<(AccountOutcome Outcome, IReadOnlyList<string>? RecoveryCodes)> ConfirmTwoFactorAsync(
        ApplicationUser user, string sessionId, string code)
    {
        if (await twoFactor.IsEnabledAsync(user.Id).ConfigureAwait(false))
        {
            return (new AccountOutcome(AccountError.TwoFactorAlreadyEnabled), null);
        }

        if (await platformRoles.IsPlatformAdminAsync(user.Id).ConfigureAwait(false))
        {
            return (new AccountOutcome(AccountError.TwoFactorSetupByOperator), null);
        }

        if (await userManager.IsLockedOutAsync(user).ConfigureAwait(false))
        {
            return (new AccountOutcome(AccountError.LockedOut), null);
        }

        var codes = await twoFactor.ConfirmSetupAsync(user.Id, code).ConfigureAwait(false);
        if (codes is null)
        {
            return (await FailedAttemptAsync(user, "account_code", new AccountOutcome(AccountError.InvalidCode)).ConfigureAwait(false), null);
        }

        // Sessions opened with only the password do not survive.
        await sessions.RevokeOthersAsync(user.Id, sessionId).ConfigureAwait(false);
        await NotifyAsync(user, "Dersium iki aşamalı doğrulama açıldı", "Dersium hesabınızda iki aşamalı doğrulama açıldı.").ConfigureAwait(false);
        return (AccountOutcome.Success, codes);
    }

    public async Task<AccountOutcome> DisableTwoFactorAsync(ApplicationUser user, string code)
    {
        if (await platformRoles.IsPlatformAdminAsync(user.Id).ConfigureAwait(false))
        {
            return new AccountOutcome(AccountError.TwoFactorMandatory);
        }

        var verified = await ConfirmCodeAsync(user, code).ConfigureAwait(false);
        if (verified.Error != AccountError.None)
        {
            return verified;
        }

        await twoFactor.DisableAsync(user.Id).ConfigureAwait(false);
        await NotifyAsync(user, "Dersium iki aşamalı doğrulama kapatıldı", "Dersium hesabınızda iki aşamalı doğrulama kapatıldı.").ConfigureAwait(false);
        return AccountOutcome.Success;
    }

    public async Task<(AccountOutcome Outcome, IReadOnlyList<string>? RecoveryCodes)> RenewRecoveryCodesAsync(ApplicationUser user, string code)
    {
        var verified = await ConfirmCodeAsync(user, code).ConfigureAwait(false);
        return verified.Error != AccountError.None
            ? (verified, null)
            : (AccountOutcome.Success, await twoFactor.RenewRecoveryCodesAsync(user.Id).ConfigureAwait(false));
    }

    // ---------------------------------------------------------------- helpers

    private async Task<AccountOutcome> ConfirmPasswordAsync(ApplicationUser user, string password, string field, string message)
    {
        if (await userManager.IsLockedOutAsync(user).ConfigureAwait(false))
        {
            return new AccountOutcome(AccountError.LockedOut);
        }

        return await userManager.CheckPasswordAsync(user, password).ConfigureAwait(false)
            ? AccountOutcome.Success
            : await FailedAttemptAsync(user, "account_password", AccountOutcome.Invalid(field, message)).ConfigureAwait(false);
    }

    private async Task<AccountOutcome> ConfirmCodeAsync(ApplicationUser user, string code)
    {
        if (!await twoFactor.IsEnabledAsync(user.Id).ConfigureAwait(false))
        {
            return new AccountOutcome(AccountError.TwoFactorNotEnabled);
        }

        if (await userManager.IsLockedOutAsync(user).ConfigureAwait(false))
        {
            return new AccountOutcome(AccountError.LockedOut);
        }

        return await twoFactor.VerifyAsync(user.Id, code).ConfigureAwait(false) != TwoFactorCodeResult.Invalid
            ? AccountOutcome.Success
            : await FailedAttemptAsync(user, "account_code", new AccountOutcome(AccountError.InvalidCode)).ConfigureAwait(false);
    }

    private async Task<AccountOutcome> FailedAttemptAsync(ApplicationUser user, string details, AccountOutcome failure)
    {
        await userManager.AccessFailedAsync(user).ConfigureAwait(false);
        var locked = await userManager.IsLockedOutAsync(user).ConfigureAwait(false);
        await events.RecordAsync(locked ? SecurityEventTypes.LoginLockedOut : SecurityEventTypes.LoginFailed, user.Id, details: details)
            .ConfigureAwait(false);
        return locked ? new AccountOutcome(AccountError.LockedOut) : failure;
    }

    /// <summary>The change is already done: a failed notification is recorded, not reported as a failed change.</summary>
    private Task NotifyAsync(ApplicationUser user, string subject, string text) =>
        user.SecurityAlerts ? SendAlertAsync(user, subject, text) : Task.CompletedTask;

    private async Task SendAlertAsync(ApplicationUser user, string subject, string text)
    {
        if (string.IsNullOrEmpty(user.Email))
        {
            return;
        }

        try
        {
            await emailSender.SendAsync(new EmailMessage(user.Email, subject,
                $"""
                Merhaba {user.DisplayName ?? user.UserName},

                {text}

                Bu işlemi siz yapmadıysanız hemen giriş ekranındaki "Şifremi unuttum" bağlantısıyla şifrenizi yenileyin.
                """)).ConfigureAwait(false);
        }
        catch (EmailDeliveryException ex)
        {
            LogNotificationFailed(logger, user.Id, ex);
            await events.RecordAsync(SecurityEventTypes.EmailDeliveryFailed, user.Id, details: "security_alert").ConfigureAwait(false);
        }
    }

    private async Task SaveAsync(ApplicationUser user) => EnsureSucceeded(await userManager.UpdateAsync(user).ConfigureAwait(false));

    private static void EnsureSucceeded(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException("Account update failed: " + string.Join(", ", result.Errors.Select(e => e.Code)));
        }
    }

    private static string CheckText(string? value, string field, string? requiredMessage, Dictionary<string, string[]> errors)
    {
        var text = value?.Trim() ?? string.Empty;
        if (text.Length == 0 && requiredMessage is not null)
        {
            errors[field] = [requiredMessage];
        }
        else if (text.Length > ApplicationUser.DisplayNameMaxLength)
        {
            errors[field] = [$"En fazla {ApplicationUser.DisplayNameMaxLength} karakter olabilir."];
        }
        else if (text.Any(char.IsControl))
        {
            errors[field] = ["Geçersiz karakter içeriyor."];
        }

        return text;
    }

    [LoggerMessage(EventId = 2300, Level = LogLevel.Error, Message = "Security alert email for user {UserId} could not be delivered")]
    private static partial void LogNotificationFailed(ILogger logger, Guid userId, Exception exception);
}
