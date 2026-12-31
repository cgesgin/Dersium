using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SchoolPlatform.Infrastructure.Email;
using SchoolPlatform.Infrastructure.Persistence;
using SchoolPlatform.Infrastructure.Web;
using SchoolPlatform.Modules.Schools.Applications;
using SchoolPlatform.Modules.Schools.Domain;
using SchoolPlatform.Modules.Schools.Memberships;
using SchoolPlatform.Modules.Schools.Persistence;
using SchoolPlatform.Modules.Schools.Roles;
using SchoolPlatform.SharedKernel.Identity;
using SchoolPlatform.SharedKernel.Security;
using SchoolPlatform.SharedKernel.Tenancy;

using SchoolPlatform.SharedKernel.Validation;

namespace SchoolPlatform.Modules.Schools.Invitations;

public enum InvitationError
{
    None,
    Invalid,
    Expired,
    Cancelled,
    Declined,
    AlreadyAccepted,
    EmailMismatch,
    AlreadyMember,
    AccountExists,
    PendingExists,
    RoleNotAllowed,
    NotFound,
    EmailFailed,
    Validation,
}

/// <summary>What the invitation page may show (no token, no ids of other users).</summary>
public sealed record InvitationView(
    string SchoolName,
    string SchoolInitials,
    string InvitedBy,
    string RoleName,
    string? RoleTemplate,
    string Email,
    bool AccountExists,
    string? SuggestedUserName);

public sealed record InvitationListItem(Guid Id, string Email, string RoleName, string Status, DateTimeOffset CreatedAtUtc, DateTimeOffset ExpiresAtUtc);

/// <summary>A pending invitation as its recipient sees it in the account portal.</summary>
public sealed record PendingInvitation(
    Guid Id, string SchoolName, string SchoolInitials, string Il, string RoleName, string InvitedBy, DateTimeOffset ExpiresAtUtc);

public sealed record InvitationOutcome(
    InvitationError Error,
    InvitationView? View = null,
    IReadOnlyDictionary<string, string[]>? Errors = null,
    Guid? OkulId = null,
    InvitationListItem? Created = null,
    Guid? UserId = null)
{
    public bool Succeeded => Error == InvitationError.None;
}

public sealed record NewAccountDetails(string? FullName, string? UserName);

/// <summary>
/// School invitations: single-use, time-limited, bound to one email address, one school and one role.
/// The school and role always come from the stored invitation, never from the request.
/// </summary>
internal sealed partial class InvitationService(
    SchoolsDbContext db,
    ITenantContext tenant,
    PlatformTransaction transaction,
    IUserAccountService accounts,
    IEmailSender emailSender,
    PublicLinkBuilder links,
    ISecurityEventLog events,
    TimeProvider timeProvider,
    ILogger<InvitationService> logger)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    // ---------- School side (tenant-scoped; callers are authorized by RequireSchoolPermission) ----------

    public async Task<IReadOnlyList<InvitationListItem>> ListAsync()
    {
        await ExpireOverdueAsync().ConfigureAwait(false);
        var rows = await db.Invitations.AsNoTracking().Include(i => i.Role)
            .OrderByDescending(i => i.CreatedAtUtc).Take(500).ToListAsync().ConfigureAwait(false);
        return rows.Select(ToListItem).ToList();
    }

    public async Task<InvitationOutcome> CreateAsync(SchoolAccess actor, Guid inviterId, string? email, Guid roleId)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var address = email?.Trim() ?? string.Empty;
        if (address.Length == 0 || !ContactFormats.IsEmail(address))
        {
            return Validation("email", address.Length == 0 ? "E-posta adresini girin." : "Geçerli bir e-posta adresi girin.");
        }

        // Role lookup goes through the tenant filter: a role of another school is simply "not found".
        var role = await db.Roles.Include(r => r.Permissions).FirstOrDefaultAsync(r => r.Id == roleId).ConfigureAwait(false);
        if (role is null)
        {
            return Validation("roleId", "Rol seçin.");
        }

        if (!RolePolicy.CanAssign(actor, role))
        {
            return new InvitationOutcome(InvitationError.RoleNotAllowed);
        }

        var normalized = Normalize(address);
        var existingUser = await accounts.FindByEmailAsync(address).ConfigureAwait(false);
        if (existingUser is not null &&
            await db.Memberships.AnyAsync(m => m.UserId == existingUser.Id && m.Status == MembershipStatus.Active).ConfigureAwait(false))
        {
            return new InvitationOutcome(InvitationError.AlreadyMember);
        }

        await ExpireOverdueAsync().ConfigureAwait(false);
        if (await db.Invitations.AnyAsync(i => i.NormalizedEmail == normalized && i.Status == InvitationStatus.Sent).ConfigureAwait(false))
        {
            return new InvitationOutcome(InvitationError.PendingExists);
        }

        var now = timeProvider.GetUtcNow();
        var token = SecureTokens.Create();
        var invitation = new Invitation
        {
            Id = Guid.NewGuid(),
            Email = address,
            NormalizedEmail = normalized,
            RoleId = role.Id,
            TokenHash = SecureTokens.Hash(token),
            Status = InvitationStatus.Sent,
            InvitedByUserId = inviterId,
            CreatedAtUtc = now,
            ExpiresAtUtc = now.Add(Lifetime),
        };
        db.Invitations.Add(invitation);
        db.InvitationStatusChanges.Add(new InvitationStatusChange
        {
            InvitationId = invitation.Id, ToStatus = InvitationStatus.Sent, ChangedAtUtc = now, ChangedByUserId = inviterId,
        });

        try
        {
            await db.SaveChangesAsync().ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            db.ChangeTracker.Clear();
            return new InvitationOutcome(InvitationError.PendingExists);
        }

        var school = await db.Schools.AsNoTracking().FirstAsync(s => s.Id == tenant.RequiredOkulId).ConfigureAwait(false);
        var inviter = await accounts.FindByIdAsync(inviterId).ConfigureAwait(false);
        try
        {
            await emailSender.SendAsync(new EmailMessage(address, $"{school.Name} sizi Dersium’a davet etti",
                $"""
                Merhaba,

                {DisplayName(inviter)}, sizi {school.Name} okuluna {role.Name} olarak davet etti.
                Daveti kabul etmek için aşağıdaki bağlantıyı açın. Bağlantı {invitation.ExpiresAtUtc.ToOffset(TimeSpan.FromHours(3)):dd.MM.yyyy HH:mm} tarihine kadar geçerlidir ve yalnızca bir kez kullanılabilir.
                {links.Build("/invite", token)}

                Bu daveti beklemiyorsanız bu e-postayı yok sayabilirsiniz.
                """)).ConfigureAwait(false);
        }
        catch (EmailDeliveryException ex)
        {
            // Never report an invitation as sent when the email did not go out: withdraw it.
            LogInvitationEmailFailed(logger, ex);
            await ChangeStatusAsync(invitation.Id, InvitationStatus.Cancelled, inviterId).ConfigureAwait(false);
            await events.RecordAsync(SecurityEventTypes.EmailDeliveryFailed, inviterId, tenant.OkulId, "invitation").ConfigureAwait(false);
            return new InvitationOutcome(InvitationError.EmailFailed);
        }

        await events.RecordAsync(SecurityEventTypes.InvitationCreated, inviterId, tenant.OkulId, role.Name).ConfigureAwait(false);
        return new InvitationOutcome(InvitationError.None, Created: ToListItem(invitation) with { RoleName = role.Name });
    }

    public async Task<InvitationOutcome> CancelAsync(Guid invitationId, Guid actorId)
    {
        var invitation = await db.Invitations.FirstOrDefaultAsync(i => i.Id == invitationId).ConfigureAwait(false);
        if (invitation is null)
        {
            return new InvitationOutcome(InvitationError.NotFound);
        }

        if (invitation.Status != InvitationStatus.Sent)
        {
            return new InvitationOutcome(StateError(invitation.Status));
        }

        if (!await ChangeStatusAsync(invitation.Id, InvitationStatus.Cancelled, actorId).ConfigureAwait(false))
        {
            return new InvitationOutcome(InvitationError.Invalid);
        }

        await events.RecordAsync(SecurityEventTypes.InvitationCancelled, actorId, tenant.OkulId).ConfigureAwait(false);
        return new InvitationOutcome(InvitationError.None);
    }

    // ---------- Recipient side (public, identified only by the token) ----------

    public async Task<InvitationOutcome> LookupAsync(string? token)
    {
        var (error, invitation) = await FindUsableAsync(token).ConfigureAwait(false);
        if (error != InvitationError.None)
        {
            return new InvitationOutcome(error);
        }

        using (tenant.BeginSystemScope(invitation!.OkulId))
        {
            var school = await db.Schools.AsNoTracking().FirstAsync(s => s.Id == invitation.OkulId).ConfigureAwait(false);
            var role = await db.Roles.AsNoTracking().FirstAsync(r => r.Id == invitation.RoleId).ConfigureAwait(false);
            var inviter = await accounts.FindByIdAsync(invitation.InvitedByUserId).ConfigureAwait(false);
            var account = await accounts.FindByEmailAsync(invitation.Email).ConfigureAwait(false);
            var suggestion = account is null ? await accounts.SuggestUserNameAsync(invitation.Email).ConfigureAwait(false) : null;
            return new InvitationOutcome(InvitationError.None, new InvitationView(
                school.Name, Initials(school.Name), DisplayName(inviter), role.Name, role.Template, invitation.Email, account is not null, suggestion));
        }
    }

    /// <summary>Step 1 (personal information) of a new account: validated on the server before step 2.</summary>
    public async Task<InvitationOutcome> ValidateDetailsAsync(string? token, NewAccountDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);
        var (error, invitation) = await FindUsableAsync(token).ConfigureAwait(false);
        if (error != InvitationError.None)
        {
            return new InvitationOutcome(error);
        }

        if (await accounts.FindByEmailAsync(invitation!.Email).ConfigureAwait(false) is not null)
        {
            return new InvitationOutcome(InvitationError.AccountExists);
        }

        var errors = await ValidateDetailsCoreAsync(details, password: null).ConfigureAwait(false);
        return errors.Count > 0 ? new InvitationOutcome(InvitationError.Validation, Errors: errors) : new InvitationOutcome(InvitationError.None);
    }

    /// <summary>Creates the account (the invited email address), the membership and the invited role, in one transaction.</summary>
    public async Task<InvitationOutcome> AcceptAsNewUserAsync(string? token, NewAccountDetails details, string? password, string? passwordConfirm, bool termsAccepted)
    {
        ArgumentNullException.ThrowIfNull(details);
        var (error, invitation) = await FindUsableAsync(token).ConfigureAwait(false);
        if (error != InvitationError.None)
        {
            return new InvitationOutcome(error);
        }

        if (await accounts.FindByEmailAsync(invitation!.Email).ConfigureAwait(false) is not null)
        {
            return new InvitationOutcome(InvitationError.AccountExists);
        }

        var errors = await ValidateDetailsCoreAsync(details, password ?? string.Empty).ConfigureAwait(false);
        if (string.IsNullOrEmpty(password))
        {
            errors["password"] = ["Şifre belirleyin."];
        }

        if (string.IsNullOrEmpty(passwordConfirm))
        {
            errors["passwordConfirm"] = ["Şifreyi tekrar girin."];
        }
        else if (!string.Equals(password, passwordConfirm, StringComparison.Ordinal))
        {
            errors["passwordConfirm"] = ["Şifreler eşleşmiyor."];
        }

        if (!termsAccepted)
        {
            errors["termsAccepted"] = ["Devam etmek için Kullanım Koşulları’nı kabul edin ve KVKK Aydınlatma Metni’ni okuduğunuzu işaretleyin."];
        }

        if (errors.Count > 0)
        {
            return new InvitationOutcome(InvitationError.Validation, Errors: errors);
        }

        var result = await transaction.ExecuteAsync(async () =>
        {
            var account = await accounts.CreateAsync(new NewUserAccount(invitation.Email, details.UserName!.Trim(), details.FullName!.Trim(), password))
                .ConfigureAwait(false);
            if (!account.Succeeded)
            {
                return (InvitationError.Validation, (Guid?)null, account.Errors);
            }

            var claim = await ClaimAndJoinAsync(invitation, account.UserId!.Value).ConfigureAwait(false);
            if (claim != InvitationError.None)
            {
                throw new InvitationRaceException(claim);
            }

            return (InvitationError.None, account.UserId, (IReadOnlyDictionary<string, string[]>?)null);
        }).ConfigureAwait(false);

        if (result.Item1 != InvitationError.None)
        {
            return new InvitationOutcome(result.Item1, Errors: result.Item3);
        }

        await events.RecordAsync(SecurityEventTypes.InvitationAccepted, result.Item2, invitation.OkulId, "new account").ConfigureAwait(false);
        return new InvitationOutcome(InvitationError.None, OkulId: invitation.OkulId, UserId: result.Item2);
    }

    /// <summary>
    /// An already signed-in user accepts: the signed-in account's email must be the invited address.
    /// Existing memberships and roles in other schools are left untouched.
    /// </summary>
    public async Task<InvitationOutcome> AcceptAsExistingUserAsync(string? token, Guid userId)
    {
        var (error, invitation) = await FindUsableAsync(token).ConfigureAwait(false);
        if (error != InvitationError.None)
        {
            return new InvitationOutcome(error);
        }

        var user = await accounts.FindByIdAsync(userId).ConfigureAwait(false);
        if (user?.Email is null || Normalize(user.Email) != invitation!.NormalizedEmail)
        {
            await events.RecordAsync(SecurityEventTypes.InvitationRejected, userId, invitation?.OkulId, "email mismatch").ConfigureAwait(false);
            return new InvitationOutcome(InvitationError.EmailMismatch);
        }

        return await JoinAsync(invitation, userId).ConfigureAwait(false);
    }

    // ---------- Recipient side without a link (account portal) ----------

    /// <summary>Narrow cross-school read: pending invitations of ONE verified address (the signed-in user's own).</summary>
    public async Task<IReadOnlyList<PendingInvitation>> ListPendingForUserAsync(UserAccountInfo user)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (!user.EmailConfirmed || user.Email is null)
        {
            return [];
        }

        var email = Normalize(user.Email);
        var now = timeProvider.GetUtcNow();
        var rows = await db.Invitations.IgnoreQueryFilters().AsNoTracking()
            .Where(i => i.NormalizedEmail == email && i.Status == InvitationStatus.Sent && i.ExpiresAtUtc > now)
            .Join(db.Schools.Where(s => s.Status == SchoolStatus.Active), i => i.OkulId, s => s.Id,
                (i, s) => new { i.Id, s.Name, s.Il, RoleName = i.Role!.Name, i.InvitedByUserId, i.CreatedAtUtc, i.ExpiresAtUtc })
            .OrderByDescending(x => x.CreatedAtUtc).Take(100).ToListAsync().ConfigureAwait(false);
        var inviters = await accounts.FindManyAsync(rows.Select(r => r.InvitedByUserId).Distinct().ToList()).ConfigureAwait(false);
        return rows.Select(r => new PendingInvitation(
            r.Id, r.Name, Initials(r.Name), r.Il, r.RoleName, DisplayName(inviters.GetValueOrDefault(r.InvitedByUserId)), r.ExpiresAtUtc)).ToList();
    }

    public async Task<InvitationOutcome> AcceptOwnAsync(Guid invitationId, UserAccountInfo user)
    {
        var (error, invitation) = await FindOwnAsync(invitationId, user).ConfigureAwait(false);
        return error != InvitationError.None
            ? new InvitationOutcome(error)
            : await JoinAsync(invitation!, user.Id).ConfigureAwait(false);
    }

    public async Task<InvitationOutcome> DeclineOwnAsync(Guid invitationId, UserAccountInfo user)
    {
        var (error, invitation) = await FindOwnAsync(invitationId, user).ConfigureAwait(false);
        if (error != InvitationError.None)
        {
            return new InvitationOutcome(error);
        }

        using (tenant.BeginSystemScope(invitation!.OkulId))
        {
            if (!await ChangeStatusAsync(invitation.Id, InvitationStatus.Declined, user.Id).ConfigureAwait(false))
            {
                return new InvitationOutcome(InvitationError.Invalid); // accepted or cancelled in the meantime
            }
        }

        await events.RecordAsync(SecurityEventTypes.InvitationDeclined, user.Id, invitation.OkulId).ConfigureAwait(false);
        return new InvitationOutcome(InvitationError.None, OkulId: invitation.OkulId);
    }

    /// <summary>Someone else's invitation is "not found", whatever its state.</summary>
    private async Task<(InvitationError Error, Invitation? Invitation)> FindOwnAsync(Guid invitationId, UserAccountInfo user)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (!user.EmailConfirmed || user.Email is null)
        {
            return (InvitationError.NotFound, null);
        }

        var email = Normalize(user.Email);
        var invitation = await db.Invitations.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == invitationId && i.NormalizedEmail == email).ConfigureAwait(false);
        return invitation is null ? (InvitationError.NotFound, null) : await CheckUsableAsync(invitation).ConfigureAwait(false);
    }

    private async Task<InvitationOutcome> JoinAsync(Invitation invitation, Guid userId)
    {
        InvitationError claim;
        try
        {
            claim = await transaction.ExecuteAsync(() => ClaimAndJoinAsync(invitation, userId)).ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            claim = InvitationError.AlreadyMember;
        }

        if (claim != InvitationError.None)
        {
            return new InvitationOutcome(claim);
        }

        await events.RecordAsync(SecurityEventTypes.InvitationAccepted, userId, invitation.OkulId, "existing account").ConfigureAwait(false);
        return new InvitationOutcome(InvitationError.None, OkulId: invitation.OkulId);
    }

    /// <summary>
    /// Inside the caller's transaction: atomically claims the invitation (Sent → Accepted, only once)
    /// and adds/reactivates the membership with exactly the invited role.
    /// </summary>
    private async Task<InvitationError> ClaimAndJoinAsync(Invitation invitation, Guid userId)
    {
        using var scope = tenant.BeginSystemScope(invitation.OkulId);
        var now = timeProvider.GetUtcNow();
        var membership = await db.Memberships.Include(m => m.Roles).FirstOrDefaultAsync(m => m.UserId == userId).ConfigureAwait(false);
        if (membership is { Status: MembershipStatus.Active })
        {
            return InvitationError.AlreadyMember;
        }

        var claimed = await db.Invitations
            .Where(i => i.Id == invitation.Id && i.Status == InvitationStatus.Sent && i.ExpiresAtUtc > now)
            .ExecuteUpdateAsync(s => s
                .SetProperty(i => i.Status, InvitationStatus.Accepted)
                .SetProperty(i => i.AcceptedAtUtc, now)
                .SetProperty(i => i.AcceptedByUserId, userId)).ConfigureAwait(false);
        if (claimed != 1)
        {
            return InvitationError.Invalid;
        }

        db.InvitationStatusChanges.Add(new InvitationStatusChange
        {
            InvitationId = invitation.Id, ToStatus = InvitationStatus.Accepted, ChangedAtUtc = now, ChangedByUserId = userId,
        });

        if (membership is null)
        {
            membership = new SchoolMembership
            {
                Id = Guid.NewGuid(), UserId = userId, Status = MembershipStatus.Active, JoinedAtUtc = now, StatusChangedAtUtc = now,
            };
            membership.Roles.Add(new MembershipRole { RoleId = invitation.RoleId });
            db.Memberships.Add(membership);
        }
        else
        {
            // A former (disabled/revoked) member re-invited by the school: reactivate with the invited role added.
            membership.Status = MembershipStatus.Active;
            membership.StatusChangedAtUtc = now;
            if (membership.Roles.All(r => r.RoleId != invitation.RoleId))
            {
                membership.Roles.Add(new MembershipRole { RoleId = invitation.RoleId });
            }
        }

        await db.SaveChangesAsync().ConfigureAwait(false);
        await events.RecordAsync(SecurityEventTypes.MembershipChanged, userId, invitation.OkulId, "joined by invitation").ConfigureAwait(false);
        return InvitationError.None;
    }

    private async Task<Dictionary<string, string[]>> ValidateDetailsCoreAsync(NewAccountDetails details, string? password)
    {
        var errors = new Dictionary<string, string[]>();
        var fullName = details.FullName?.Trim() ?? string.Empty;
        if (fullName.Length == 0)
        {
            errors["fullName"] = ["Ad soyad girin."];
        }
        else if (fullName.Length < 3 || !fullName.Contains(' ', StringComparison.Ordinal))
        {
            errors["fullName"] = ["Ad ve soyadı birlikte girin."];
        }
        else if (fullName.Length > 100 || fullName.Any(char.IsControl))
        {
            errors["fullName"] = ["Ad soyad en fazla 100 karakter olabilir."];
        }

        var userName = details.UserName?.Trim() ?? string.Empty;
        if (userName.Length == 0)
        {
            errors["userName"] = ["Kullanıcı adı girin."];
        }
        else
        {
            foreach (var (key, messages) in await accounts.ValidateNewAccountAsync(userName, password).ConfigureAwait(false))
            {
                errors[key] = messages;
            }
        }

        return errors;
    }

    /// <summary>
    /// Narrow cross-school read: finds ONE invitation by the hash of the token the recipient holds.
    /// </summary>
    private async Task<(InvitationError Error, Invitation? Invitation)> FindUsableAsync(string? token)
    {
        if (!SecureTokens.LooksValid(token))
        {
            return (InvitationError.Invalid, null);
        }

        var hash = SecureTokens.Hash(token!);
        var invitation = await db.Invitations.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(i => i.TokenHash == hash).ConfigureAwait(false);
        return invitation is null ? (InvitationError.Invalid, null) : await CheckUsableAsync(invitation).ConfigureAwait(false);
    }

    private async Task<(InvitationError Error, Invitation? Invitation)> CheckUsableAsync(Invitation invitation)
    {
        if (invitation.Status == InvitationStatus.Sent && invitation.ExpiresAtUtc <= timeProvider.GetUtcNow())
        {
            using (tenant.BeginSystemScope(invitation.OkulId))
            {
                await ChangeStatusAsync(invitation.Id, InvitationStatus.Expired, null).ConfigureAwait(false);
            }

            return (InvitationError.Expired, null);
        }

        if (invitation.Status != InvitationStatus.Sent)
        {
            return (StateError(invitation.Status), null);
        }

        var schoolActive = await db.Schools.AnyAsync(s => s.Id == invitation.OkulId && s.Status == SchoolStatus.Active).ConfigureAwait(false);
        return schoolActive ? (InvitationError.None, invitation) : (InvitationError.Invalid, null);
    }

    /// <summary>Marks the active school's overdue invitations Expired (persisted status, with history).</summary>
    private async Task ExpireOverdueAsync()
    {
        var now = timeProvider.GetUtcNow();
        var overdue = await db.Invitations.Where(i => i.Status == InvitationStatus.Sent && i.ExpiresAtUtc <= now)
            .Select(i => i.Id).ToListAsync().ConfigureAwait(false);
        foreach (var id in overdue)
        {
            await ChangeStatusAsync(id, InvitationStatus.Expired, null).ConfigureAwait(false);
        }
    }

    /// <summary>Sent → Cancelled/Expired/Declined transition (only from Sent; tenant filter applies).</summary>
    private async Task<bool> ChangeStatusAsync(Guid id, InvitationStatus to, Guid? actorId)
    {
        var now = timeProvider.GetUtcNow();
        var changed = to == InvitationStatus.Cancelled
            ? await db.Invitations.Where(i => i.Id == id && i.Status == InvitationStatus.Sent)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.Status, to).SetProperty(i => i.CancelledAtUtc, now).SetProperty(i => i.CancelledByUserId, actorId))
                .ConfigureAwait(false)
            : await db.Invitations.Where(i => i.Id == id && i.Status == InvitationStatus.Sent)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.Status, to)).ConfigureAwait(false);
        if (changed != 1)
        {
            return false;
        }

        db.InvitationStatusChanges.Add(new InvitationStatusChange { InvitationId = id, ToStatus = to, ChangedAtUtc = now, ChangedByUserId = actorId });
        await db.SaveChangesAsync().ConfigureAwait(false);
        return true;
    }

    private static InvitationError StateError(InvitationStatus status) => status switch
    {
        InvitationStatus.Accepted => InvitationError.AlreadyAccepted,
        InvitationStatus.Expired => InvitationError.Expired,
        InvitationStatus.Cancelled => InvitationError.Cancelled,
        InvitationStatus.Declined => InvitationError.Declined,
        _ => InvitationError.Invalid,
    };

    private static InvitationOutcome Validation(string field, string message) =>
        new(InvitationError.Validation, Errors: new Dictionary<string, string[]> { [field] = [message] });

    private static InvitationListItem ToListItem(Invitation i) =>
        new(i.Id, i.Email, i.Role?.Name ?? string.Empty, i.Status switch
        {
            InvitationStatus.Sent => "sent",
            InvitationStatus.Accepted => "accepted",
            InvitationStatus.Expired => "expired",
            InvitationStatus.Declined => "declined",
            _ => "cancelled",
        }, i.CreatedAtUtc, i.ExpiresAtUtc);

    internal static string Normalize(string email) => email.Trim().ToUpperInvariant();

    private static string DisplayName(UserAccountInfo? user) =>
        user is null ? "Okul yönetimi" : !string.IsNullOrWhiteSpace(user.DisplayName) ? user.DisplayName! : user.UserName;

    internal static string Initials(string name)
    {
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(w => char.IsLetter(w[0])).ToList();
        var culture = System.Globalization.CultureInfo.GetCultureInfo("tr-TR");
        return words.Count switch
        {
            0 => "?",
            1 => words[0][..1].ToUpper(culture),
            _ => (words[0][..1] + words[1][..1]).ToUpper(culture),
        };
    }

    [LoggerMessage(EventId = 3200, Level = LogLevel.Error, Message = "Invitation email could not be delivered; the invitation was withdrawn")]
    private static partial void LogInvitationEmailFailed(ILogger logger, Exception exception);

    /// <summary>Rolls the account creation back when the invitation was used concurrently.</summary>
    private sealed class InvitationRaceException(InvitationError error) : Exception("Invitation could not be claimed.")
    {
        public InvitationError Error { get; } = error;
    }

    public async Task<InvitationOutcome> AcceptAsNewUserSafeAsync(string? token, NewAccountDetails details, string? password, string? passwordConfirm, bool termsAccepted)
    {
        try
        {
            return await AcceptAsNewUserAsync(token, details, password, passwordConfirm, termsAccepted).ConfigureAwait(false);
        }
        catch (InvitationRaceException ex)
        {
            return new InvitationOutcome(ex.Error);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            return new InvitationOutcome(InvitationError.AccountExists);
        }
    }
}
