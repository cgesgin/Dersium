using Microsoft.AspNetCore.Identity;
using SchoolPlatform.Modules.Authentication.Domain;
using SchoolPlatform.Modules.Authentication.Sessions;
using SchoolPlatform.Modules.Authentication.TwoFactor;
using SchoolPlatform.SharedKernel.Identity;

namespace SchoolPlatform.Modules.Authentication.Accounts;

/// <summary>
/// Operator-level account maintenance used by the command line tool (and tests).
/// This is not self-service registration; there is no HTTP endpoint for it.
/// </summary>
internal sealed class UserAccountAdmin(
    UserManager<ApplicationUser> userManager,
    SessionManager sessions,
    PlatformRoleService platformRoles,
    TwoFactorService twoFactor,
    ISecurityEventLog events,
    TimeProvider timeProvider)
{
    public async Task<IdentityResult> CreateAsync(
        string userName, string email, string password, string? displayName, bool isActive)
    {
        var user = new ApplicationUser
        {
            UserName = userName,
            Email = email,
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? null : displayName.Trim(),
            IsActive = isActive,
            CreatedAtUtc = timeProvider.GetUtcNow(),
        };

        var result = await userManager.CreateAsync(user, password).ConfigureAwait(false);
        if (result.Succeeded)
        {
            await events.RecordAsync(SecurityEventTypes.AccountCreated, user.Id, details: "cli").ConfigureAwait(false);
        }

        return result;
    }

    /// <summary>Activates/deactivates an account. Deactivation revokes all of its sessions immediately.</summary>
    public async Task<bool> SetActiveAsync(string identifier, bool isActive)
    {
        var user = await FindAsync(identifier).ConfigureAwait(false);
        if (user is null)
        {
            return false;
        }

        user.IsActive = isActive;
        await userManager.UpdateAsync(user).ConfigureAwait(false);

        if (!isActive)
        {
            await RevokeSessionsAsync(user).ConfigureAwait(false);
        }

        await events.RecordAsync(isActive ? SecurityEventTypes.AccountActivated : SecurityEventTypes.AccountDeactivated, user.Id)
            .ConfigureAwait(false);
        return true;
    }

    public async Task<bool> UnlockAsync(string identifier)
    {
        var user = await FindAsync(identifier).ConfigureAwait(false);
        if (user is null)
        {
            return false;
        }

        await userManager.SetLockoutEndDateAsync(user, null).ConfigureAwait(false);
        await userManager.ResetAccessFailedCountAsync(user).ConfigureAwait(false);
        await events.RecordAsync(SecurityEventTypes.AccountUnlocked, user.Id).ConfigureAwait(false);
        return true;
    }

    /// <summary>Grants the platform administrator role (requires TOTP at every sign-in).</summary>
    public async Task<bool?> GrantPlatformAdminAsync(string identifier)
    {
        var user = await FindAsync(identifier).ConfigureAwait(false);
        return user is null ? null : await platformRoles.GrantAsync(user.Id, PlatformRoles.PlatformAdmin, "cli").ConfigureAwait(false);
    }

    public async Task<(ApplicationUser User, TwoFactorSetup Setup)?> BeginTwoFactorSetupAsync(string identifier)
    {
        var user = await FindAsync(identifier).ConfigureAwait(false);
        if (user is null)
        {
            return null;
        }

        var setup = await twoFactor.BeginSetupAsync(user.Id, user.Email ?? user.UserName ?? user.Id.ToString()).ConfigureAwait(false);
        return (user, setup);
    }

    public Task<IReadOnlyList<string>?> ConfirmTwoFactorSetupAsync(Guid userId, string code) =>
        twoFactor.ConfirmSetupAsync(userId, code);

    /// <summary>Deletes every server-side session and rotates the security stamp.</summary>
    public async Task RevokeSessionsAsync(ApplicationUser user)
    {
        ArgumentNullException.ThrowIfNull(user);
        await userManager.UpdateSecurityStampAsync(user).ConfigureAwait(false);
        await sessions.RevokeAllAsync(user.Id).ConfigureAwait(false);
    }

    public Task<ApplicationUser?> FindAsync(string identifier) => userManager.FindByIdentifierAsync(identifier);
}
