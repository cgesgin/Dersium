using Microsoft.EntityFrameworkCore;
using SchoolPlatform.Infrastructure.Security;
using SchoolPlatform.Modules.Schools.Domain;
using SchoolPlatform.Modules.Schools.Persistence;
using SchoolPlatform.SharedKernel.Identity;
using SchoolPlatform.SharedKernel.Tenancy;

namespace SchoolPlatform.Modules.Schools.Memberships;

public sealed record MembershipSummary(Guid OkulId, string SchoolName, string Il, IReadOnlyList<string> RoleNames);

/// <summary>
/// The signed-in user's own memberships across schools. This is a deliberately narrow
/// cross-school read: it ignores the tenant filter but is always restricted to ONE user id
/// supplied by the server (the authenticated session), and only returns school names/roles.
/// </summary>
internal sealed class MembershipDirectory(SchoolsDbContext db)
{
    public async Task<IReadOnlyList<MembershipSummary>> ListActiveForUserAsync(Guid userId)
    {
        var rows = await db.Memberships.IgnoreQueryFilters()
            .Where(m => m.UserId == userId && m.Status == MembershipStatus.Active)
            .Join(db.Schools.Where(s => s.Status == SchoolStatus.Active), m => m.OkulId, s => s.Id, (m, s) => new
            {
                s.Id,
                s.Name,
                s.Il,
                Roles = m.Roles.OrderBy(r => r.Role!.Name).Select(r => r.Role!.Name).ToList(),
            })
            .OrderBy(x => x.Name)
            .ToListAsync().ConfigureAwait(false);

        return rows.Select(r => new MembershipSummary(r.Id, r.Name, r.Il, r.Roles)).ToList();
    }

    public async Task<bool> IsActiveMemberAsync(Guid userId, Guid okulId) =>
        await db.Memberships.IgnoreQueryFilters()
            .AnyAsync(m => m.UserId == userId && m.OkulId == okulId && m.Status == MembershipStatus.Active
                           && db.Schools.Any(s => s.Id == okulId && s.Status == SchoolStatus.Active))
            .ConfigureAwait(false);
}

/// <summary>Selecting / switching the active school: always re-validates the membership.</summary>
internal sealed class SchoolSelectionService(
    MembershipDirectory directory,
    ISessionSchoolStore sessions,
    ISecurityEventLog events)
{
    public async Task<bool> SelectAsync(CurrentSession session, Guid okulId, string reason = "manual")
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!await directory.IsActiveMemberAsync(session.UserId, okulId).ConfigureAwait(false))
        {
            await events.RecordAsync(SecurityEventTypes.SchoolSelectionDenied, session.UserId, okulId).ConfigureAwait(false);
            return false;
        }

        await sessions.SetActiveSchoolAsync(session.SessionId, okulId).ConfigureAwait(false);
        await events.RecordAsync(SecurityEventTypes.SchoolSelected, session.UserId, okulId,
            session.ActiveOkulId is { } previous && previous != okulId ? $"{reason}; switched" : reason).ConfigureAwait(false);
        return true;
    }
}

/// <summary>
/// Where a user lands after signing in:
/// platform administrators → school selection (with the "Yönetici Paneli" option);
/// exactly one active membership → that school is selected and its dashboard opens;
/// several → school selection; none → the "no membership" page.
/// A safe local return URL (e.g. an invitation link) takes precedence.
/// </summary>
internal sealed class PostLoginNavigator(MembershipDirectory directory, SchoolSelectionService selection) : IPostLoginNavigator
{
    public const string SchoolDashboard = "/dashboard";
    public const string SchoolSelection = "/select-school";
    public const string NoMembership = "/no-school";

    public async Task<string> ResolveAsync(Guid userId, string sessionId, bool isPlatformAdmin, string? returnUrl)
    {
        var memberships = await directory.ListActiveForUserAsync(userId).ConfigureAwait(false);
        string target;
        if (isPlatformAdmin)
        {
            target = SchoolSelection;
        }
        else if (memberships.Count == 1)
        {
            var selected = await selection.SelectAsync(new CurrentSession(sessionId, userId, null, false), memberships[0].OkulId, "auto")
                .ConfigureAwait(false);
            target = selected ? SchoolDashboard : NoMembership;
        }
        else
        {
            target = memberships.Count > 1 ? SchoolSelection : NoMembership;
        }

        return LocalRedirect.IsLocalUrl(returnUrl) && returnUrl != SchoolDashboard ? returnUrl! : target;
    }
}

/// <summary>What the current user may do in the active school.</summary>
public sealed record SchoolAccess(Guid OkulId, Guid MembershipId, bool IsOwner, IReadOnlySet<string> Permissions, IReadOnlyList<string> RoleNames)
{
    public bool Has(string PermissionDefinition) => IsOwner || Permissions.Contains(PermissionDefinition);
}

/// <summary>
/// Database-driven PermissionDefinition evaluation for the active school. Roles and permissions are read
/// through the tenant filters, so only the active school's records are considered.
/// </summary>
internal sealed class SchoolAuthorization(SchoolsDbContext db, ITenantContext tenant)
{
    private SchoolAccess? cached;
    private Guid? cachedFor;

    public async Task<SchoolAccess?> GetAccessAsync(Guid userId)
    {
        if (tenant.OkulId is not Guid okulId)
        {
            return null;
        }

        if (cached is not null && cachedFor == userId && cached.OkulId == okulId)
        {
            return cached;
        }

        var membership = await db.Memberships
            .Where(m => m.UserId == userId && m.Status == MembershipStatus.Active)
            .Select(m => new
            {
                m.Id,
                Roles = m.Roles.Select(r => new
                {
                    r.Role!.Name,
                    r.Role.IsOwnerRole,
                    Permissions = r.Role.Permissions.Select(p => p.PermissionKey).ToList(),
                }).ToList(),
            })
            .FirstOrDefaultAsync().ConfigureAwait(false);

        if (membership is null)
        {
            return null;
        }

        var isOwner = membership.Roles.Any(r => r.IsOwnerRole);
        var permissions = isOwner
            ? SchoolPermissions.AllKeys
            : membership.Roles.SelectMany(r => r.Permissions).Where(SchoolPermissions.AllKeys.Contains).ToHashSet(StringComparer.Ordinal);

        cached = new SchoolAccess(okulId, membership.Id, isOwner, permissions, membership.Roles.Select(r => r.Name).OrderBy(n => n, StringComparer.CurrentCulture).ToList());
        cachedFor = userId;
        return cached;
    }

    public void Invalidate() => cached = null;
}
