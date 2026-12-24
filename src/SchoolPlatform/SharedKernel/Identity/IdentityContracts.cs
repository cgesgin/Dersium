namespace SchoolPlatform.SharedKernel.Identity;

/// <summary>The validated server-side session of the current request (set by the Authentication module).</summary>
public sealed record CurrentSession(string SessionId, Guid UserId, Guid? ActiveOkulId, bool TwoFactorVerified);

/// <summary>Reads the validated session of the current request.</summary>
public static class CurrentSessionExtensions
{
    private const string ItemKey = "sp.session";

    public static CurrentSession? GetCurrentSession(this HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        return httpContext.Items.TryGetValue(ItemKey, out var value) ? value as CurrentSession : null;
    }

    public static void SetCurrentSession(this HttpContext httpContext, CurrentSession? session)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        if (session is null)
        {
            httpContext.Items.Remove(ItemKey);
        }
        else
        {
            httpContext.Items[ItemKey] = session;
        }
    }
}

/// <summary>Public, non-sensitive view of a user account.</summary>
public sealed record UserAccountInfo(Guid Id, string UserName, string? DisplayName, string? Email, bool IsActive, bool HasPassword, bool EmailConfirmed);

public sealed record NewUserAccount(string Email, string UserName, string DisplayName, string? Password);

/// <summary>Result of an account operation; <see cref="Errors"/> holds Turkish, user-facing messages keyed by field.</summary>
public sealed record AccountOperationResult(Guid? UserId, IReadOnlyDictionary<string, string[]> Errors)
{
    public bool Succeeded => UserId is not null && Errors.Count == 0;

    public static AccountOperationResult Success(Guid userId) => new(userId, new Dictionary<string, string[]>());

    public static AccountOperationResult Failure(IReadOnlyDictionary<string, string[]> errors) => new(null, errors);
}

/// <summary>
/// Account operations other modules may use (Authentication owns the accounts).
/// A person has exactly one global account; school relationships live elsewhere.
/// </summary>
public interface IUserAccountService
{
    Task<UserAccountInfo?> FindByIdAsync(Guid userId);

    Task<UserAccountInfo?> FindByEmailAsync(string email);

    Task<IReadOnlyDictionary<Guid, UserAccountInfo>> FindManyAsync(IReadOnlyCollection<Guid> userIds);

    /// <summary>Validates a user name and (optionally) a password without creating anything.</summary>
    Task<IReadOnlyDictionary<string, string[]>> ValidateNewAccountAsync(string userName, string? password);

    /// <summary>Creates an account. A null password creates an account that must be activated via an emailed link.</summary>
    Task<AccountOperationResult> CreateAsync(NewUserAccount account);

    /// <summary>Generates an unused user name derived from an email address (for accounts created on approval).</summary>
    Task<string> SuggestUserNameAsync(string email);

    /// <summary>Signs the user in on the current request with a fresh server-side session; returns the session id.</summary>
    Task<string> SignInAsync(Guid userId, bool rememberMe);

    /// <summary>Creates a single-use, time-limited link token that lets the user set a password.</summary>
    Task<string> CreateActivationTokenAsync(Guid userId);
}

/// <summary>Platform-level (non-school) roles. School roles can never grant these.</summary>
public interface IPlatformRoleService
{
    Task<bool> IsPlatformAdminAsync(Guid userId);

    /// <summary>True when the session may use the administrator's rights: the role, and two-factor verification where it is required.</summary>
    Task<bool> IsPlatformAdminSessionAsync(CurrentSession session);
}

/// <summary>Stores the active school on the server-side session record.</summary>
public interface ISessionSchoolStore
{
    Task SetActiveSchoolAsync(string sessionId, Guid? okulId);
}

/// <summary>Decides where a freshly signed-in user goes (school dashboard, school selection, …).</summary>
public interface IPostLoginNavigator
{
    Task<string> ResolveAsync(Guid userId, string sessionId, bool isPlatformAdmin, string? returnUrl);
}

/// <summary>Security audit trail (logins, 2FA, school changes, invitations, account changes).</summary>
public interface ISecurityEventLog
{
    /// <param name="details">Short, non-sensitive context. Never pass passwords, tokens or secrets.</param>
    Task RecordAsync(string eventType, Guid? userId, Guid? okulId = null, string? details = null);
}

/// <summary>Event type names stored in the audit trail.</summary>
public static class SecurityEventTypes
{
    public const string LoginSucceeded = "login.succeeded";
    public const string LoginFailed = "login.failed";
    public const string LoginLockedOut = "login.locked_out";
    public const string LoginInactive = "login.inactive";
    public const string Logout = "logout";
    public const string TwoFactorRequired = "two_factor.challenge";
    public const string TwoFactorSucceeded = "two_factor.succeeded";
    public const string TwoFactorFailed = "two_factor.failed";
    public const string TwoFactorSetupMissing = "two_factor.setup_missing";
    public const string TwoFactorEnabled = "two_factor.enabled";
    public const string TwoFactorDisabled = "two_factor.disabled";
    public const string RecoveryCodesRenewed = "two_factor.recovery_codes_renewed";
    public const string RecoveryCodeUsed = "two_factor.recovery_code_used";
    public const string PasswordResetRequested = "password_reset.requested";
    public const string PasswordResetEmailFailed = "password_reset.email_failed";
    public const string PasswordResetCompleted = "password_reset.completed";
    public const string PasswordChanged = "password.changed";
    public const string ProfileChanged = "account.profile_changed";
    public const string SessionsRevoked = "session.revoked";
    public const string SchoolSelected = "school.selected";
    public const string SchoolSelectionDenied = "school.selection_denied";
    public const string InvitationCreated = "invitation.created";
    public const string InvitationCancelled = "invitation.cancelled";
    public const string InvitationAccepted = "invitation.accepted";
    public const string InvitationDeclined = "invitation.declined";
    public const string InvitationRejected = "invitation.rejected";
    public const string AccountCreated = "account.created";
    public const string AccountActivated = "account.activated";
    public const string AccountDeactivated = "account.deactivated";
    public const string AccountUnlocked = "account.unlocked";
    public const string PlatformRoleGranted = "platform_role.granted";
    public const string ApplicationSubmitted = "application.submitted";
    public const string ApplicationStatusChanged = "application.status_changed";
    public const string SchoolProvisioned = "school.provisioned";
    public const string MembershipChanged = "membership.changed";
    public const string RoleChanged = "school_role.changed";
    public const string EmailDeliveryFailed = "email.delivery_failed";
}
