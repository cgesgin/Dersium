using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SchoolPlatform.Modules.Schools.Domain;
using SchoolPlatform.Modules.Schools.Memberships;
using SchoolPlatform.Modules.Schools.Persistence;
using SchoolPlatform.SharedKernel.Identity;
using SchoolPlatform.SharedKernel.Tenancy;

namespace SchoolPlatform.Modules.Schools.Roles;

/// <summary>
/// Platform policy for what a school user may do with roles (anti privilege escalation):
/// - the owner role (Ana yönetici) is fixed and can only be given/taken by an owner;
/// - nobody can create, edit or hand out a role with permissions they do not hold themselves.
/// </summary>
internal static class RolePolicy
{
    public static bool CanAssign(SchoolAccess actor, SchoolRole role) =>
        role.IsOwnerRole ? actor.IsOwner : actor.IsOwner || role.Permissions.All(p => actor.Has(p.PermissionKey));

    public static bool CanGrantPermissions(SchoolAccess actor, IEnumerable<string> permissions) =>
        actor.IsOwner || permissions.All(actor.Has);
}

public sealed record PermissionItem(string Key, string Name, string Description);

public sealed record RoleItem(Guid Id, string Name, bool IsOwnerRole, IReadOnlyList<string> Permissions, int MemberCount, bool Assignable, bool Editable);

public sealed record RoleRequest(string? Name, IReadOnlyList<string>? Permissions);

public enum RoleError
{
    None,
    NotFound,
    Validation,
    Forbidden,
    OwnerRoleLocked,
    InUse,
    DuplicateName,
}

public sealed record RoleOutcome(RoleError Error, RoleItem? Role = null, IReadOnlyDictionary<string, string[]>? Errors = null)
{
    public bool Succeeded => Error == RoleError.None;
}

/// <summary>Roles and permissions of the ACTIVE school (all queries go through the tenant filters).</summary>
internal sealed class RoleService(SchoolsDbContext db, ITenantContext tenant, ISecurityEventLog events, TimeProvider timeProvider)
{
    public async Task<IReadOnlyList<PermissionItem>> PermissionsAsync() =>
        await db.Permissions.AsNoTracking().OrderBy(p => p.SortOrder)
            .Select(p => new PermissionItem(p.Key, p.Name, p.Description)).ToListAsync().ConfigureAwait(false);

    public async Task<IReadOnlyList<RoleItem>> ListAsync(SchoolAccess actor)
    {
        var roles = await db.Roles.AsNoTracking().Include(r => r.Permissions).OrderByDescending(r => r.IsOwnerRole).ThenBy(r => r.Name)
            .ToListAsync().ConfigureAwait(false);
        var counts = await db.MembershipRoles
            .Where(mr => db.Memberships.Any(m => m.Id == mr.MembershipId && m.Status == MembershipStatus.Active))
            .GroupBy(mr => mr.RoleId).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count).ConfigureAwait(false);
        return roles.Select(r => ToItem(r, actor, counts.GetValueOrDefault(r.Id))).ToList();
    }

    public async Task<RoleOutcome> CreateAsync(SchoolAccess actor, RoleRequest request)
    {
        var (name, permissions, errors) = Validate(request);
        if (errors is not null)
        {
            return new RoleOutcome(RoleError.Validation, Errors: errors);
        }

        if (!RolePolicy.CanGrantPermissions(actor, permissions))
        {
            return new RoleOutcome(RoleError.Forbidden);
        }

        var role = new SchoolRole { Id = Guid.NewGuid(), Name = name, CreatedAtUtc = timeProvider.GetUtcNow() };
        role.Permissions.AddRange(permissions.Select(p => new RolePermissionGrant { PermissionKey = p }));
        db.Roles.Add(role);
        if (!await SaveAsync().ConfigureAwait(false))
        {
            return Duplicate();
        }

        await events.RecordAsync(SecurityEventTypes.RoleChanged, null, tenant.OkulId, $"created: {name}").ConfigureAwait(false);
        return new RoleOutcome(RoleError.None, ToItem(role, actor, 0));
    }

    public async Task<RoleOutcome> UpdateAsync(SchoolAccess actor, Guid roleId, RoleRequest request)
    {
        var role = await db.Roles.Include(r => r.Permissions).FirstOrDefaultAsync(r => r.Id == roleId).ConfigureAwait(false);
        if (role is null)
        {
            return new RoleOutcome(RoleError.NotFound);
        }

        if (role.IsOwnerRole)
        {
            return new RoleOutcome(RoleError.OwnerRoleLocked);
        }

        var (name, permissions, errors) = Validate(request);
        if (errors is not null)
        {
            return new RoleOutcome(RoleError.Validation, Errors: errors);
        }

        // Both the current and the new PermissionDefinition set must be within the actor's own permissions.
        if (!RolePolicy.CanGrantPermissions(actor, permissions) || !RolePolicy.CanAssign(actor, role))
        {
            return new RoleOutcome(RoleError.Forbidden);
        }

        role.Name = name;
        role.Permissions.RemoveAll(p => !permissions.Contains(p.PermissionKey));
        foreach (var key in permissions.Where(k => role.Permissions.All(p => p.PermissionKey != k)))
        {
            role.Permissions.Add(new RolePermissionGrant { RoleId = role.Id, PermissionKey = key });
        }

        if (!await SaveAsync().ConfigureAwait(false))
        {
            return Duplicate();
        }

        await events.RecordAsync(SecurityEventTypes.RoleChanged, null, tenant.OkulId, $"updated: {name}").ConfigureAwait(false);
        var members = await db.MembershipRoles.CountAsync(mr => mr.RoleId == role.Id).ConfigureAwait(false);
        return new RoleOutcome(RoleError.None, ToItem(role, actor, members));
    }

    public async Task<RoleOutcome> DeleteAsync(SchoolAccess actor, Guid roleId)
    {
        var role = await db.Roles.Include(r => r.Permissions).FirstOrDefaultAsync(r => r.Id == roleId).ConfigureAwait(false);
        if (role is null)
        {
            return new RoleOutcome(RoleError.NotFound);
        }

        if (role.IsOwnerRole)
        {
            return new RoleOutcome(RoleError.OwnerRoleLocked);
        }

        if (!RolePolicy.CanAssign(actor, role))
        {
            return new RoleOutcome(RoleError.Forbidden);
        }

        var inUse = await db.MembershipRoles.AnyAsync(mr => mr.RoleId == roleId).ConfigureAwait(false)
                    || await db.Invitations.AnyAsync(i => i.RoleId == roleId).ConfigureAwait(false);
        if (inUse)
        {
            return new RoleOutcome(RoleError.InUse);
        }

        db.Roles.Remove(role);
        await db.SaveChangesAsync().ConfigureAwait(false);
        await events.RecordAsync(SecurityEventTypes.RoleChanged, null, tenant.OkulId, $"deleted: {role.Name}").ConfigureAwait(false);
        return new RoleOutcome(RoleError.None);
    }

    private static (string Name, HashSet<string> Permissions, Dictionary<string, string[]>? Errors) Validate(RoleRequest? request)
    {
        var errors = new Dictionary<string, string[]>();
        var name = request?.Name?.Trim() ?? string.Empty;
        if (name.Length < 2)
        {
            errors["name"] = [name.Length == 0 ? "Rol adını girin." : "Rol adı en az 2 karakter olmalıdır."];
        }
        else if (name.Length > SchoolRole.NameMaxLength || name.Any(char.IsControl))
        {
            errors["name"] = [$"Rol adı en fazla {SchoolRole.NameMaxLength} karakter olabilir."];
        }

        var permissions = (request?.Permissions ?? []).ToHashSet(StringComparer.Ordinal);
        if (permissions.Any(p => !SchoolPermissions.AllKeys.Contains(p)))
        {
            errors["permissions"] = ["Geçersiz yetki seçimi."];
        }

        return (name, permissions, errors.Count > 0 ? errors : null);
    }

    private async Task<bool> SaveAsync()
    {
        try
        {
            await db.SaveChangesAsync().ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }

    private static RoleOutcome Duplicate() =>
        new(RoleError.DuplicateName, Errors: new Dictionary<string, string[]> { ["name"] = ["Bu adda bir rol zaten var."] });

    internal static RoleItem ToItem(SchoolRole role, SchoolAccess actor, int memberCount)
    {
        var assignable = RolePolicy.CanAssign(actor, role);
        return new RoleItem(role.Id, role.Name, role.IsOwnerRole,
            role.IsOwnerRole ? [.. SchoolPermissions.AllKeys] : role.Permissions.Select(p => p.PermissionKey).Order(StringComparer.Ordinal).ToList(),
            memberCount, assignable, !role.IsOwnerRole && assignable && actor.Has(SchoolPermissions.ManageRoles));
    }
}

public sealed record MemberItem(Guid MembershipId, string DisplayName, string UserName, string? Email, string Status, IReadOnlyList<Guid> RoleIds, bool IsSelf);

public enum MemberError
{
    None,
    NotFound,
    Validation,
    Forbidden,
    LastOwner,
    Self,
}

/// <summary>Members of the ACTIVE school (tenant-filtered).</summary>
internal sealed class MemberService(SchoolsDbContext db, ITenantContext tenant, IUserAccountService accounts, ISecurityEventLog events, TimeProvider timeProvider)
{
    public async Task<IReadOnlyList<MemberItem>> ListAsync(Guid currentUserId, bool includeEmail)
    {
        var memberships = await db.Memberships.AsNoTracking().Include(m => m.Roles).ToListAsync().ConfigureAwait(false);
        var users = await accounts.FindManyAsync(memberships.Select(m => m.UserId).ToList()).ConfigureAwait(false);
        return memberships
            .Select(m =>
            {
                var user = users.GetValueOrDefault(m.UserId);
                return new MemberItem(m.Id, user?.DisplayName ?? user?.UserName ?? "—", user?.UserName ?? "—", includeEmail ? user?.Email : null,
                    m.Status switch { MembershipStatus.Active => "active", MembershipStatus.Disabled => "disabled", _ => "revoked" },
                    m.Roles.Select(r => r.RoleId).ToList(), m.UserId == currentUserId);
            })
            .OrderBy(m => m.Status != "active").ThenBy(m => m.DisplayName, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("tr-TR"), true))
            .ToList();
    }

    /// <summary>Replaces the roles of a membership (within the actor's own permissions; last owner protected).</summary>
    public async Task<MemberError> SetRolesAsync(SchoolAccess actor, Guid actorUserId, Guid membershipId, IReadOnlyList<Guid>? roleIds)
    {
        var membership = await db.Memberships.Include(m => m.Roles).ThenInclude(r => r.Role!).ThenInclude(r => r.Permissions)
            .FirstOrDefaultAsync(m => m.Id == membershipId).ConfigureAwait(false);
        if (membership is null)
        {
            return MemberError.NotFound;
        }

        var requested = (roleIds ?? []).Distinct().ToList();
        if (requested.Count == 0)
        {
            return MemberError.Validation;
        }

        var roles = await db.Roles.Include(r => r.Permissions).Where(r => requested.Contains(r.Id)).ToListAsync().ConfigureAwait(false);
        if (roles.Count != requested.Count)
        {
            return MemberError.Validation; // includes ids of other schools' roles (filtered out)
        }

        var current = membership.Roles.Select(r => r.Role!).ToList();
        var added = roles.Where(r => current.All(c => c.Id != r.Id)).ToList();
        var removed = current.Where(c => roles.All(r => r.Id != c.Id)).ToList();

        // The actor must be allowed to hand out every added role and to take away every removed role,
        // and may not change the roles of a member who holds more than they do.
        if (added.Concat(removed).Any(r => !RolePolicy.CanAssign(actor, r)) || (!actor.IsOwner && current.Any(r => !RolePolicy.CanAssign(actor, r))))
        {
            return MemberError.Forbidden;
        }

        if (removed.Any(r => r.IsOwnerRole) && !await AnotherActiveOwnerExistsAsync(membership.Id).ConfigureAwait(false))
        {
            return MemberError.LastOwner;
        }

        membership.Roles.RemoveAll(mr => removed.Any(r => r.Id == mr.RoleId));
        membership.Roles.AddRange(added.Select(r => new MembershipRole { MembershipId = membership.Id, RoleId = r.Id }));
        await db.SaveChangesAsync().ConfigureAwait(false);
        await events.RecordAsync(SecurityEventTypes.MembershipChanged, actorUserId, tenant.OkulId,
            $"roles of {membership.UserId}: {string.Join(", ", roles.Select(r => r.Name))}").ConfigureAwait(false);
        return MemberError.None;
    }

    /// <summary>Suspends or reactivates a membership. A suspended member loses access to the school on the next request.</summary>
    public async Task<MemberError> SetActiveAsync(SchoolAccess actor, Guid actorUserId, Guid membershipId, bool active)
    {
        var membership = await db.Memberships.Include(m => m.Roles).ThenInclude(r => r.Role!).ThenInclude(r => r.Permissions)
            .FirstOrDefaultAsync(m => m.Id == membershipId).ConfigureAwait(false);
        if (membership is null)
        {
            return MemberError.NotFound;
        }

        if (membership.UserId == actorUserId)
        {
            return MemberError.Self;
        }

        if (!actor.IsOwner && membership.Roles.Any(r => !RolePolicy.CanAssign(actor, r.Role!)))
        {
            return MemberError.Forbidden;
        }

        if (!active && membership.Roles.Any(r => r.Role!.IsOwnerRole) && !await AnotherActiveOwnerExistsAsync(membership.Id).ConfigureAwait(false))
        {
            return MemberError.LastOwner;
        }

        membership.Status = active ? MembershipStatus.Active : MembershipStatus.Disabled;
        membership.StatusChangedAtUtc = timeProvider.GetUtcNow();
        await db.SaveChangesAsync().ConfigureAwait(false);
        await events.RecordAsync(SecurityEventTypes.MembershipChanged, actorUserId, tenant.OkulId,
            $"{membership.UserId}: {(active ? "activated" : "disabled")}").ConfigureAwait(false);
        return MemberError.None;
    }

    private Task<bool> AnotherActiveOwnerExistsAsync(Guid exceptMembershipId) =>
        db.Memberships.AnyAsync(m => m.Id != exceptMembershipId && m.Status == MembershipStatus.Active && m.Roles.Any(r => r.Role!.IsOwnerRole));
}
