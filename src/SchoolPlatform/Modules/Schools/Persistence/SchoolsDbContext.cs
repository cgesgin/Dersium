using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using SchoolPlatform.Modules.Schools.Domain;
using SchoolPlatform.Modules.Schools.Tenancy;
using SchoolPlatform.SharedKernel.Tenancy;

namespace SchoolPlatform.Modules.Schools.Persistence;

/// <summary>
/// Schools module store ("schools" schema).
/// Tenant isolation:
/// - Every <see cref="IOkulScoped"/> entity has a global query filter <c>OkulId == active school</c>;
///   with no active school these queries return nothing (fail closed). Filters also apply to
///   ExecuteUpdate/ExecuteDelete and to navigation loads.
/// - <see cref="SaveChangesAsync(bool, CancellationToken)"/> assigns OkulId to new records from the
///   trusted tenant context and refuses inserts/updates/deletes for any other school.
/// - Relationships between school-owned tables are composite foreign keys that include OkulId,
///   so the database itself refuses links across schools.
/// </summary>
public sealed class SchoolsDbContext(DbContextOptions<SchoolsDbContext> options, ITenantContext tenant) : DbContext(options)
{
    public const string Schema = "schools";
    public const string ApplicationNumberSequence = "ApplicationNumbers";

    /// <summary>Evaluated per query by the global filters.</summary>
    public Guid? CurrentOkulId => tenant.OkulId;

    public DbSet<School> Schools => Set<School>();

    public DbSet<SchoolSettings> Settings => Set<SchoolSettings>();

    public DbSet<SchoolMembership> Memberships => Set<SchoolMembership>();

    public DbSet<MembershipRole> MembershipRoles => Set<MembershipRole>();

    public DbSet<SchoolRole> Roles => Set<SchoolRole>();

    public DbSet<RolePermissionGrant> RolePermissions => Set<RolePermissionGrant>();

    public DbSet<PermissionDefinition> Permissions => Set<PermissionDefinition>();

    public DbSet<Invitation> Invitations => Set<Invitation>();

    public DbSet<InvitationStatusChange> InvitationStatusChanges => Set<InvitationStatusChange>();

    public DbSet<SchoolApplication> Applications => Set<SchoolApplication>();

    public DbSet<SchoolApplicationStatusChange> ApplicationStatusChanges => Set<SchoolApplicationStatusChange>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        EnforceTenant();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        EnforceTenant();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.HasSequence<long>(ApplicationNumberSequence).StartsAt(1).IncrementsBy(1);

        modelBuilder.Entity<School>(school =>
        {
            school.ToTable("Schools");
            school.HasKey(s => s.Id);
            school.Property(s => s.Name).HasMaxLength(School.NameMaxLength);
            school.Property(s => s.KurumKodu).HasMaxLength(School.KurumKoduLength).IsUnicode(false).IsFixedLength();
            school.Property(s => s.Il).HasMaxLength(School.PlaceMaxLength);
            school.Property(s => s.Ilce).HasMaxLength(School.PlaceMaxLength);
            school.Property(s => s.Address).HasMaxLength(School.AddressMaxLength);
            school.HasIndex(s => s.KurumKodu).IsUnique();
        });

        modelBuilder.Entity<SchoolSettings>(settings =>
        {
            settings.ToTable("SchoolSettings");
            settings.HasKey(s => s.OkulId);
            settings.Property(s => s.TimeZoneId).HasMaxLength(64).IsUnicode(false);
            settings.Property(s => s.Locale).HasMaxLength(16).IsUnicode(false);
            settings.HasOne<School>().WithOne().HasForeignKey<SchoolSettings>(s => s.OkulId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<SchoolRole>(role =>
        {
            role.ToTable("SchoolRoles");
            role.HasKey(r => r.Id);
            role.HasAlternateKey(r => new { r.OkulId, r.Id });
            role.Property(r => r.Name).HasMaxLength(SchoolRole.NameMaxLength);
            role.Property(r => r.Template).HasMaxLength(32).IsUnicode(false);
            role.HasIndex(r => new { r.OkulId, r.Name }).IsUnique();
            role.HasOne<School>().WithMany().HasForeignKey(r => r.OkulId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PermissionDefinition>(PermissionDefinition =>
        {
            PermissionDefinition.ToTable("Permissions");
            PermissionDefinition.HasKey(p => p.Key);
            PermissionDefinition.Property(p => p.Key).HasMaxLength(64).IsUnicode(false);
            PermissionDefinition.Property(p => p.Name).HasMaxLength(100);
            PermissionDefinition.Property(p => p.Description).HasMaxLength(300);
            PermissionDefinition.HasData(SchoolPermissions.Catalogue);
        });

        modelBuilder.Entity<RolePermissionGrant>(rolePermission =>
        {
            rolePermission.ToTable("SchoolRolePermissions");
            rolePermission.HasKey(p => new { p.RoleId, p.PermissionKey });
            rolePermission.Property(p => p.PermissionKey).HasMaxLength(64).IsUnicode(false);
            rolePermission.HasOne<SchoolRole>().WithMany(r => r.Permissions)
                .HasForeignKey(p => new { p.OkulId, p.RoleId }).HasPrincipalKey(r => new { r.OkulId, r.Id })
                .OnDelete(DeleteBehavior.Cascade);
            rolePermission.HasOne<PermissionDefinition>().WithMany().HasForeignKey(p => p.PermissionKey).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<SchoolMembership>(membership =>
        {
            membership.ToTable("SchoolMemberships");
            membership.HasKey(m => m.Id);
            membership.HasAlternateKey(m => new { m.OkulId, m.Id });
            membership.HasIndex(m => new { m.OkulId, m.UserId }).IsUnique();
            membership.HasIndex(m => m.UserId);
            membership.HasOne<School>().WithMany().HasForeignKey(m => m.OkulId).OnDelete(DeleteBehavior.Restrict);
            // UserId → auth.Users(Id) is created by the migration (cross-module FK, not modelled here).
        });

        modelBuilder.Entity<MembershipRole>(membershipRole =>
        {
            membershipRole.ToTable("MembershipRoles");
            membershipRole.HasKey(r => new { r.MembershipId, r.RoleId });
            membershipRole.HasOne<SchoolMembership>().WithMany(m => m.Roles)
                .HasForeignKey(r => new { r.OkulId, r.MembershipId }).HasPrincipalKey(m => new { m.OkulId, m.Id })
                .OnDelete(DeleteBehavior.Cascade);
            membershipRole.HasOne(r => r.Role).WithMany()
                .HasForeignKey(r => new { r.OkulId, r.RoleId }).HasPrincipalKey(r => new { r.OkulId, r.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Invitation>(invitation =>
        {
            invitation.ToTable("Invitations");
            invitation.HasKey(i => i.Id);
            invitation.HasAlternateKey(i => new { i.OkulId, i.Id });
            invitation.Property(i => i.Email).HasMaxLength(Invitation.EmailMaxLength);
            invitation.Property(i => i.NormalizedEmail).HasMaxLength(Invitation.EmailMaxLength);
            invitation.Property(i => i.TokenHash).HasMaxLength(64).IsUnicode(false);
            invitation.HasIndex(i => i.TokenHash).IsUnique();
            // At most one pending invitation per address and school.
            invitation.HasIndex(i => new { i.OkulId, i.NormalizedEmail })
                .IsUnique()
                .HasFilter($"[Status] = {(int)InvitationStatus.Sent}");
            invitation.HasOne(i => i.Role).WithMany()
                .HasForeignKey(i => new { i.OkulId, i.RoleId }).HasPrincipalKey(r => new { r.OkulId, r.Id })
                .OnDelete(DeleteBehavior.Restrict);
            invitation.HasOne<School>().WithMany().HasForeignKey(i => i.OkulId).OnDelete(DeleteBehavior.Restrict);
            // InvitedByUserId / AcceptedByUserId / CancelledByUserId → auth.Users(Id): created by the migration.
        });

        modelBuilder.Entity<InvitationStatusChange>(change =>
        {
            change.ToTable("InvitationStatusChanges");
            change.HasKey(c => c.Id);
            change.HasOne<Invitation>().WithMany()
                .HasForeignKey(c => new { c.OkulId, c.InvitationId }).HasPrincipalKey(i => new { i.OkulId, i.Id })
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SchoolApplication>(application =>
        {
            application.ToTable("SchoolApplications");
            application.HasKey(a => a.Id);
            application.Property(a => a.Number).HasMaxLength(20).IsUnicode(false);
            application.Property(a => a.SchoolName).HasMaxLength(School.NameMaxLength);
            application.Property(a => a.KurumKodu).HasMaxLength(School.KurumKoduLength).IsUnicode(false).IsFixedLength();
            application.Property(a => a.Il).HasMaxLength(School.PlaceMaxLength);
            application.Property(a => a.Ilce).HasMaxLength(School.PlaceMaxLength);
            application.Property(a => a.Address).HasMaxLength(School.AddressMaxLength);
            application.Property(a => a.ContactFullName).HasMaxLength(SchoolApplication.ContactNameMaxLength);
            application.Property(a => a.ContactTitle).HasMaxLength(SchoolApplication.ContactTitleMaxLength);
            application.Property(a => a.ContactEmail).HasMaxLength(Invitation.EmailMaxLength);
            application.Property(a => a.ContactPhone).HasMaxLength(SchoolApplication.PhoneMaxLength).IsUnicode(false);
            application.Property(a => a.DecisionNote).HasMaxLength(SchoolApplication.NoteMaxLength);
            application.Property(a => a.RowVersion).IsRowVersion();
            application.HasIndex(a => a.Number).IsUnique();
            application.HasIndex(a => a.SubmissionKey).IsUnique();
            application.HasIndex(a => new { a.Status, a.SubmittedAtUtc });
            application.HasIndex(a => a.ContactEmail);
            // SubmittedByUserId → auth.Users(Id): created by the migration.
            application.HasIndex(a => a.SubmittedByUserId);
            // One open (not rejected) application per institution code.
            application.HasIndex(a => a.KurumKodu)
                .IsUnique()
                .HasFilter($"[Status] <> {(int)ApplicationStatus.Rejected}")
                .HasDatabaseName("IX_SchoolApplications_KurumKodu_Open");
            application.HasOne<School>().WithMany().HasForeignKey(a => a.SchoolId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<SchoolApplicationStatusChange>(change =>
        {
            change.ToTable("SchoolApplicationStatusChanges");
            change.HasKey(c => c.Id);
            change.Property(c => c.Note).HasMaxLength(SchoolApplication.NoteMaxLength);
            change.HasOne<SchoolApplication>().WithMany(a => a.History).HasForeignKey(c => c.ApplicationId).OnDelete(DeleteBehavior.Cascade);
        });

        ApplyTenantFilter<SchoolSettings>(modelBuilder);
        ApplyTenantFilter<SchoolMembership>(modelBuilder);
        ApplyTenantFilter<MembershipRole>(modelBuilder);
        ApplyTenantFilter<SchoolRole>(modelBuilder);
        ApplyTenantFilter<RolePermissionGrant>(modelBuilder);
        ApplyTenantFilter<Invitation>(modelBuilder);
        ApplyTenantFilter<InvitationStatusChange>(modelBuilder);
    }

    private void ApplyTenantFilter<TEntity>(ModelBuilder modelBuilder)
        where TEntity : class, IOkulScoped =>
        modelBuilder.Entity<TEntity>().HasQueryFilter(e => e.OkulId == CurrentOkulId);

    /// <summary>Write-side tenant guard (reads are guarded by the query filters).</summary>
    private void EnforceTenant()
    {
        foreach (var entry in ChangeTracker.Entries<IOkulScoped>())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    var active = tenant.OkulId ?? throw new TenantViolationException("Cannot create school data without an active school.");
                    if (entry.Entity.OkulId == Guid.Empty)
                    {
                        entry.Entity.OkulId = active;
                    }
                    else if (entry.Entity.OkulId != active)
                    {
                        throw new TenantViolationException("Cannot create data for another school.");
                    }

                    break;

                case EntityState.Modified:
                case EntityState.Deleted:
                    if (tenant.OkulId is null || entry.Entity.OkulId != tenant.OkulId || OkulIdChanged(entry))
                    {
                        throw new TenantViolationException("Cannot change data of another school.");
                    }

                    break;
            }
        }
    }

    private static bool OkulIdChanged(EntityEntry<IOkulScoped> entry)
    {
        var property = entry.Property(nameof(IOkulScoped.OkulId));
        return property.IsModified && !Equals(property.OriginalValue, property.CurrentValue);
    }
}
