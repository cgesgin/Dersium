using Microsoft.EntityFrameworkCore;
using SchoolPlatform.Modules.Site.Domain;

namespace SchoolPlatform.Modules.Site.Persistence;

/// <summary>Public website data (contact messages), in its own "site" schema.</summary>
public sealed class SiteDbContext(DbContextOptions<SiteDbContext> options) : DbContext(options)
{
    public const string Schema = "site";

    public DbSet<ContactMessage> ContactMessages => Set<ContactMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);

        modelBuilder.Entity<ContactMessage>(message =>
        {
            message.ToTable("ContactMessages");
            message.HasKey(m => m.Id);
            message.Property(m => m.Id).ValueGeneratedNever();
            message.Property(m => m.FullName).HasMaxLength(ContactMessage.FullNameMaxLength);
            message.Property(m => m.Email).HasMaxLength(ContactMessage.EmailMaxLength);
            message.Property(m => m.SchoolName).HasMaxLength(ContactMessage.SchoolNameMaxLength);
            message.Property(m => m.Phone).HasMaxLength(ContactMessage.PhoneMaxLength).IsUnicode(false);
            message.Property(m => m.Topic).HasMaxLength(ContactMessage.TopicMaxLength).IsUnicode(false);
            message.Property(m => m.Message).HasMaxLength(ContactMessage.MessageMaxLength);
            message.Property(m => m.Fingerprint).HasMaxLength(ContactMessage.FingerprintLength).IsUnicode(false).IsFixedLength();
            message.HasIndex(m => m.SubmissionKey).IsUnique();
            message.HasIndex(m => new { m.Fingerprint, m.SubmittedAtUtc });
            message.HasIndex(m => new { m.Email, m.SubmittedAtUtc });
            message.HasIndex(m => m.SubmittedAtUtc);
        });
    }
}
