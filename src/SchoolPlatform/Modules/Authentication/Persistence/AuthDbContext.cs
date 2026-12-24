using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SchoolPlatform.Modules.Authentication.Domain;

namespace SchoolPlatform.Modules.Authentication.Persistence;

/// <summary>
/// Identity store of the Authentication module, in its own "auth" schema.
/// Uses <see cref="IdentityUserContext{TUser,TKey}"/> (users, claims, logins, tokens):
/// roles are intentionally not part of this phase.
/// </summary>
public sealed class AuthDbContext(DbContextOptions<AuthDbContext> options)
    : IdentityUserContext<ApplicationUser, Guid>(options)
{
    public const string Schema = "auth";

    public DbSet<UserSession> UserSessions => Set<UserSession>();

    public DbSet<PlatformRoleAssignment> PlatformRoleAssignments => Set<PlatformRoleAssignment>();

    public DbSet<UserTwoFactor> UserTwoFactors => Set<UserTwoFactor>();

    public DbSet<UserRecoveryCode> UserRecoveryCodes => Set<UserRecoveryCode>();

    public DbSet<LoginChallenge> LoginChallenges => Set<LoginChallenge>();

    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();

    public DbSet<SecurityEvent> SecurityEvents => Set<SecurityEvent>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.HasDefaultSchema(Schema);

        builder.Entity<ApplicationUser>(user =>
        {
            user.ToTable("Users");
            user.Property(u => u.DisplayName).HasMaxLength(ApplicationUser.DisplayNameMaxLength);
            user.Property(u => u.GivenName).HasMaxLength(ApplicationUser.DisplayNameMaxLength);
            user.Property(u => u.FamilyName).HasMaxLength(ApplicationUser.DisplayNameMaxLength);
            user.Property(u => u.Title).HasMaxLength(ApplicationUser.DisplayNameMaxLength);
        });

        builder.Entity<IdentityUserClaim<Guid>>().ToTable("UserClaims");
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("UserLogins");
        builder.Entity<IdentityUserToken<Guid>>().ToTable("UserTokens");

        builder.Entity<UserSession>(session =>
        {
            session.ToTable("UserSessions");
            session.HasKey(s => s.Id);
            session.Property(s => s.Id).HasMaxLength(UserSession.IdMaxLength).IsUnicode(false);
            session.Property(s => s.DeviceLabel).HasMaxLength(UserSession.DeviceLabelMaxLength);
            session.HasIndex(s => s.UserId);
            session.HasIndex(s => s.ExpiresAtUtc);
            session.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(s => s.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<PlatformRoleAssignment>(role =>
        {
            role.ToTable("PlatformRoleAssignments");
            role.HasKey(r => r.Id);
            role.Property(r => r.Role).HasMaxLength(PlatformRoleAssignment.RoleMaxLength).IsUnicode(false);
            role.Property(r => r.GrantedBy).HasMaxLength(64);
            role.HasIndex(r => new { r.UserId, r.Role }).IsUnique();
            role.HasOne<ApplicationUser>().WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<UserTwoFactor>(twoFactor =>
        {
            twoFactor.ToTable("UserTwoFactor");
            twoFactor.HasKey(t => t.UserId);
            twoFactor.Property(t => t.ProtectedSecret).HasMaxLength(1024).IsUnicode(false);
            twoFactor.HasOne<ApplicationUser>().WithOne().HasForeignKey<UserTwoFactor>(t => t.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<UserRecoveryCode>(code =>
        {
            code.ToTable("UserRecoveryCodes");
            code.HasKey(c => c.Id);
            code.Property(c => c.CodeHash).HasMaxLength(64).IsUnicode(false);
            code.HasIndex(c => new { c.UserId, c.CodeHash }).IsUnique();
            code.HasOne<ApplicationUser>().WithMany().HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<LoginChallenge>(challenge =>
        {
            challenge.ToTable("LoginChallenges");
            challenge.HasKey(c => c.TokenHash);
            challenge.Property(c => c.TokenHash).HasMaxLength(64).IsUnicode(false);
            challenge.Property(c => c.ReturnUrl).HasMaxLength(2048);
            challenge.HasIndex(c => c.ExpiresAtUtc);
            challenge.HasOne<ApplicationUser>().WithMany().HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<PasswordResetToken>(token =>
        {
            token.ToTable("PasswordResetTokens");
            token.HasKey(t => t.Id);
            token.Property(t => t.TokenHash).HasMaxLength(64).IsUnicode(false);
            token.HasIndex(t => t.TokenHash).IsUnique();
            token.HasIndex(t => new { t.UserId, t.CreatedAtUtc });
            token.HasOne<ApplicationUser>().WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<SecurityEvent>(entry =>
        {
            entry.ToTable("SecurityEvents");
            entry.HasKey(e => e.Id);
            entry.Property(e => e.EventType).HasMaxLength(SecurityEvent.TypeMaxLength).IsUnicode(false);
            entry.Property(e => e.IpAddress).HasMaxLength(SecurityEvent.IpMaxLength).IsUnicode(false);
            entry.Property(e => e.UserAgent).HasMaxLength(SecurityEvent.UserAgentMaxLength);
            entry.Property(e => e.Details).HasMaxLength(SecurityEvent.DetailsMaxLength);
            entry.HasIndex(e => e.OccurredAtUtc);
            entry.HasIndex(e => new { e.UserId, e.OccurredAtUtc });
            // No FK to Users: audit records outlive accounts and also log unknown identifiers (UserId null).
        });
    }
}
