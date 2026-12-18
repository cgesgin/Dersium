using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SchoolPlatform.Modules.Schools.Applications;
using SchoolPlatform.Modules.Schools.Domain;
using SchoolPlatform.Modules.Schools.Persistence;
using SchoolPlatform.SharedKernel.Tenancy;

namespace SchoolPlatform.Tests.Infrastructure;

public sealed record TestSchool(Guid Id, string Name, string KurumKodu, Guid OwnerUserId);

/// <summary>Creates schools through the real application → approval → provisioning path.</summary>
public static class SchoolTestData
{
    private static int counter = Random.Shared.Next(100_000, 400_000);

    public static string NewKurumKodu() =>
        Interlocked.Increment(ref counter).ToString("D6", CultureInfo.InvariantCulture);

    public static ApplicationForm Form(string? contactEmail = null, string? kurumKodu = null, string? schoolName = null) => new(
        SchoolName: schoolName ?? $"Test Okulu {Guid.NewGuid().ToString("N")[..6]}",
        Level: "lise",
        KurumKodu: kurumKodu ?? NewKurumKodu(),
        Il: "Ankara",
        Ilce: "Çankaya",
        Address: "Atatürk Bulvarı No: 1, Kızılay",
        ContactFullName: "Deneme Yetkili",
        ContactTitle: "Okul müdürü",
        ContactEmail: contactEmail ?? $"yetkili_{Guid.NewGuid().ToString("N")[..10]}@example.test",
        ContactPhone: "0532 123 45 67",
        KvkkAccepted: true,
        SubmissionKey: Guid.NewGuid());

    /// <summary>Submits and approves an application whose contact is <paramref name="owner"/> (an existing account).</summary>
    public static async Task<TestSchool> CreateSchoolAsync(this PlatformApiFactory factory, TestUser owner, string? name = null)
    {
        var admin = await factory.CreateUserWithIdAsync(displayName: "Onaylayan");
        return await factory.WithServicesAsync(async services =>
        {
            var form = Form(owner.Email, schoolName: name);
            var submitted = await services.GetRequiredService<ApplicationService>().SubmitAsync(form);
            Assert.NotNull(submitted.Application);
            var db = services.GetRequiredService<SchoolsDbContext>();
            var application = await db.Applications.AsNoTracking().SingleAsync(a => a.Number == submitted.Application!.Number);
            var outcome = await services.GetRequiredService<ApplicationReviewService>().ApproveAsync(application.Id, admin.Id, null);
            Assert.True(outcome.Succeeded, outcome.Error.ToString());
            var school = await db.Schools.AsNoTracking().SingleAsync(s => s.KurumKodu == form.KurumKodu);
            return new TestSchool(school.Id, school.Name, school.KurumKodu, owner.Id);
        });
    }

    /// <summary>Adds an active membership with one of the school's default roles (template key).</summary>
    public static Task AddMemberAsync(this PlatformApiFactory factory, Guid okulId, Guid userId, string roleTemplate,
        MembershipStatus status = MembershipStatus.Active) =>
        factory.WithServicesAsync(async services =>
        {
            var tenant = services.GetRequiredService<ITenantContext>();
            var db = services.GetRequiredService<SchoolsDbContext>();
            using var scope = tenant.BeginSystemScope(okulId);
            var role = await db.Roles.SingleAsync(r => r.Template == roleTemplate);
            var membership = new SchoolMembership
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                Status = status,
                JoinedAtUtc = DateTimeOffset.UtcNow,
                StatusChangedAtUtc = DateTimeOffset.UtcNow,
            };
            membership.Roles.Add(new MembershipRole { RoleId = role.Id });
            db.Memberships.Add(membership);
            await db.SaveChangesAsync();
        });

    public static Task<Guid> RoleIdAsync(this PlatformApiFactory factory, Guid okulId, string roleTemplate) =>
        factory.WithServicesAsync(async services =>
        {
            using var scope = services.GetRequiredService<ITenantContext>().BeginSystemScope(okulId);
            return await services.GetRequiredService<SchoolsDbContext>().Roles.Where(r => r.Template == roleTemplate).Select(r => r.Id).SingleAsync();
        });
}
