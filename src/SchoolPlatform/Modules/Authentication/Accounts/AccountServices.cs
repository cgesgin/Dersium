using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SchoolPlatform.Modules.Authentication.Domain;
using SchoolPlatform.Modules.Authentication.Login;
using SchoolPlatform.Modules.Authentication.Passwords;
using SchoolPlatform.Modules.Authentication.Persistence;
using SchoolPlatform.SharedKernel.Identity;

namespace SchoolPlatform.Modules.Authentication.Accounts;

internal static class UserManagerExtensions
{
    /// <summary>Usernames cannot contain '@', so an identifier with '@' is always an email.</summary>
    public static Task<ApplicationUser?> FindByIdentifierAsync(this UserManager<ApplicationUser> userManager, string identifier) =>
        identifier.Contains('@', StringComparison.Ordinal)
            ? userManager.FindByEmailAsync(identifier)
            : userManager.FindByNameAsync(identifier);

    public static UserAccountInfo ToInfo(this ApplicationUser user) =>
        new(user.Id, user.UserName ?? string.Empty, user.DisplayName, user.Email, user.IsActive, user.PasswordHash is not null, user.EmailConfirmed);
}

/// <summary>Platform roles stored in auth.PlatformRoleAssignments (independent of school roles).</summary>
internal sealed class PlatformRoleService(
    AuthDbContext db, TimeProvider timeProvider, ISecurityEventLog events, IOptions<AuthenticationSettings> settings)
    : IPlatformRoleService
{
    public Task<bool> IsPlatformAdminAsync(Guid userId) =>
        db.PlatformRoleAssignments.AnyAsync(r => r.UserId == userId && r.Role == PlatformRoles.PlatformAdmin);

    public async Task<bool> IsPlatformAdminSessionAsync(CurrentSession session) =>
        (session.TwoFactorVerified || !settings.Value.RequirePlatformAdminTwoFactor)
        && await IsPlatformAdminAsync(session.UserId).ConfigureAwait(false);

    public async Task<bool> GrantAsync(Guid userId, string role, string grantedBy)
    {
        if (await db.PlatformRoleAssignments.AnyAsync(r => r.UserId == userId && r.Role == role).ConfigureAwait(false))
        {
            return false;
        }

        db.PlatformRoleAssignments.Add(new PlatformRoleAssignment
        {
            UserId = userId,
            Role = role,
            GrantedAtUtc = timeProvider.GetUtcNow(),
            GrantedBy = grantedBy,
        });
        await db.SaveChangesAsync().ConfigureAwait(false);
        await events.RecordAsync(SecurityEventTypes.PlatformRoleGranted, userId, details: role).ConfigureAwait(false);
        return true;
    }
}

/// <summary>Implements <see cref="IUserAccountService"/> for other modules (invitations, school approval).</summary>
internal sealed class UserAccountService(
    UserManager<ApplicationUser> userManager,
    AuthDbContext db,
    LoginService loginService,
    PasswordResetService passwordReset,
    ISecurityEventLog events,
    TimeProvider timeProvider) : IUserAccountService
{
    public async Task<UserAccountInfo?> FindByIdAsync(Guid userId) =>
        (await userManager.FindByIdAsync(userId.ToString()).ConfigureAwait(false))?.ToInfo();

    public async Task<UserAccountInfo?> FindByEmailAsync(string email) =>
        string.IsNullOrWhiteSpace(email)
            ? null
            : (await userManager.FindByEmailAsync(email.Trim()).ConfigureAwait(false))?.ToInfo();

    public async Task<IReadOnlyDictionary<Guid, UserAccountInfo>> FindManyAsync(IReadOnlyCollection<Guid> userIds)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        if (userIds.Count == 0)
        {
            return new Dictionary<Guid, UserAccountInfo>();
        }

        var users = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToListAsync().ConfigureAwait(false);
        return users.ToDictionary(u => u.Id, u => u.ToInfo());
    }

    public async Task<IReadOnlyDictionary<string, string[]>> ValidateNewAccountAsync(string userName, string? password)
    {
        var errors = new Dictionary<string, string[]>();
        var probe = new ApplicationUser { UserName = userName };

        foreach (var validator in userManager.UserValidators)
        {
            var result = await validator.ValidateAsync(userManager, probe).ConfigureAwait(false);
            var messages = result.Errors.Where(e => e.Code.Contains("UserName", StringComparison.Ordinal))
                .Select(e => e.Description).ToArray();
            if (messages.Length > 0)
            {
                errors["userName"] = messages;
            }
        }

        if (password is not null)
        {
            var messages = await PasswordRules.ValidateAsync(userManager, probe, password).ConfigureAwait(false);
            if (messages.Length > 0)
            {
                errors["password"] = messages;
            }
        }

        return errors;
    }

    public async Task<AccountOperationResult> CreateAsync(NewUserAccount account)
    {
        ArgumentNullException.ThrowIfNull(account);
        var user = new ApplicationUser
        {
            UserName = account.UserName,
            Email = account.Email,
            // The address was proven by receiving the invitation / approval email link.
            EmailConfirmed = true,
            IsActive = true,
            CreatedAtUtc = timeProvider.GetUtcNow(),
        };
        user.SetFullName(account.DisplayName);

        var result = account.Password is null
            ? await userManager.CreateAsync(user).ConfigureAwait(false)
            : await userManager.CreateAsync(user, account.Password).ConfigureAwait(false);

        if (!result.Succeeded)
        {
            var errors = new Dictionary<string, string[]>();
            foreach (var group in result.Errors.GroupBy(e => FieldOf(e.Code)))
            {
                errors[group.Key] = group.Select(e => e.Description).ToArray();
            }

            db.ChangeTracker.Clear();
            return AccountOperationResult.Failure(errors);
        }

        await events.RecordAsync(SecurityEventTypes.AccountCreated, user.Id).ConfigureAwait(false);
        return AccountOperationResult.Success(user.Id);
    }

    public async Task<string> SuggestUserNameAsync(string email)
    {
        ArgumentNullException.ThrowIfNull(email);
        var local = email.Split('@')[0].ToLowerInvariant();
        var cleaned = new string(local.Where(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-').ToArray()).Trim('.', '-', '_');
        if (cleaned.Length < 3)
        {
            cleaned = "kullanici" + cleaned;
        }

        cleaned = cleaned.Length > 40 ? cleaned[..40] : cleaned;
        var candidate = cleaned;
        for (var i = 2; await userManager.FindByNameAsync(candidate).ConfigureAwait(false) is not null; i++)
        {
            candidate = $"{cleaned}{i}";
        }

        return candidate;
    }

    public async Task<string> SignInAsync(Guid userId, bool rememberMe)
    {
        var user = await userManager.FindByIdAsync(userId.ToString()).ConfigureAwait(false)
                   ?? throw new InvalidOperationException("User not found.");
        return await loginService.SignInAsync(user, rememberMe, twoFactorVerified: false).ConfigureAwait(false);
    }

    public Task<string> CreateActivationTokenAsync(Guid userId) =>
        passwordReset.CreateTokenAsync(userId, PasswordTokenPurpose.Activation);

    private static string FieldOf(string code) =>
        code.Contains("Password", StringComparison.Ordinal) ? "password"
        : code.Contains("Email", StringComparison.Ordinal) ? "email"
        : code.Contains("UserName", StringComparison.Ordinal) ? "userName"
        : "account";
}
