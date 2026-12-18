using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SchoolPlatform.Modules.Schools.Domain;
using SchoolPlatform.Modules.Schools.Persistence;
using SchoolPlatform.Modules.Schools.Tenancy;
using SchoolPlatform.SharedKernel.Tenancy;
using SchoolPlatform.Tests.Infrastructure;

namespace SchoolPlatform.Tests.Schools;

/// <summary>School selection, switching and tenant isolation (HTTP and data-access level).</summary>
public sealed class TenancyTests(PlatformApiFactory factory)
{
    [Fact]
    public async Task Selecting_a_school_without_membership_is_rejected()
    {
        var user = await factory.CreateUserWithIdAsync();
        var mine = await factory.CreateSchoolAsync(user);
        var foreign = await factory.CreateSchoolAsync(await factory.CreateUserWithIdAsync());
        using var browser = factory.CreateBrowser();
        await browser.SignInAsync(user.UserName);

        using var select = await browser.PostAsync("/api/schools/select", new { okulId = foreign.Id });

        await select.ExpectAsync(HttpStatusCode.Forbidden);
        Assert.Equal("membership_invalid", await select.ProblemCodeAsync());
        var current = await browser.GetJsonAsync("/api/schools/current");
        Assert.Equal(mine.Name, current.Str("name")); // unchanged
    }

    [Fact]
    public async Task Switching_schools_revalidates_membership_and_changes_the_active_school()
    {
        var user = await factory.CreateUserWithIdAsync();
        var a = await factory.CreateSchoolAsync(await factory.CreateUserWithIdAsync());
        var b = await factory.CreateSchoolAsync(await factory.CreateUserWithIdAsync());
        await factory.AddMemberAsync(a.Id, user.Id, "teacher");
        await factory.AddMemberAsync(b.Id, user.Id, "teacher");
        using var browser = factory.CreateBrowser();
        await browser.SignInAsync(user.UserName);

        using (var select = await browser.PostAsync("/api/schools/select", new { okulId = a.Id }))
        {
            Assert.Equal("/dashboard", (await select.ExpectAsync(HttpStatusCode.OK)).Str("redirectUrl"));
        }

        Assert.Equal(a.Name, (await browser.GetJsonAsync("/api/schools/current")).Str("name"));

        using (var select = await browser.PostAsync("/api/schools/select", new { okulId = b.Id }))
        {
            await select.ExpectAsync(HttpStatusCode.OK);
        }

        Assert.Equal(b.Name, (await browser.GetJsonAsync("/api/schools/current")).Str("name"));

        // Membership in A is disabled by the school: switching back is refused.
        await DisableMembershipAsync(a.Id, user.Id);
        using var back = await browser.PostAsync("/api/schools/select", new { okulId = a.Id });
        await back.ExpectAsync(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Revoked_membership_loses_access_on_the_next_request()
    {
        var user = await factory.CreateUserWithIdAsync();
        var school = await factory.CreateSchoolAsync(await factory.CreateUserWithIdAsync());
        await factory.AddMemberAsync(school.Id, user.Id, "admin");
        using var browser = factory.CreateBrowser();
        Assert.Equal("/dashboard", (await browser.SignInAsync(user.UserName)).Str("redirectUrl"));
        using (var members = await browser.GetAsync("/api/school/members"))
        {
            Assert.Equal(HttpStatusCode.OK, members.StatusCode);
        }

        await DisableMembershipAsync(school.Id, user.Id);

        using var after = await browser.GetAsync("/api/school/members");
        Assert.Equal("no_active_school", await after.ProblemCodeAsync());
        using var page = await browser.GetAsync("/dashboard");
        Assert.Equal("/select-school", page.Headers.Location!.ToString());
    }

    [Fact]
    public async Task Query_filters_only_return_the_active_schools_records()
    {
        var a = await factory.CreateSchoolAsync(await factory.CreateUserWithIdAsync());
        var b = await factory.CreateSchoolAsync(await factory.CreateUserWithIdAsync());

        await factory.WithServicesAsync(async services =>
        {
            var tenant = services.GetRequiredService<ITenantContext>();
            var db = services.GetRequiredService<SchoolsDbContext>();

            // No active school → nothing (fail closed).
            Assert.Empty(await db.Roles.ToListAsync());
            Assert.Empty(await db.Memberships.ToListAsync());

            using (tenant.BeginSystemScope(a.Id))
            {
                Assert.All(await db.Roles.ToListAsync(), r => Assert.Equal(a.Id, r.OkulId));
                Assert.All(await db.Memberships.Include(m => m.Roles).ToListAsync(), m => Assert.Equal(a.Id, m.OkulId));
                Assert.All(await db.RolePermissions.ToListAsync(), p => Assert.Equal(a.Id, p.OkulId));
                Assert.Null(await db.Settings.FirstOrDefaultAsync(s => s.OkulId == b.Id));
                Assert.NotNull(await db.Settings.FirstOrDefaultAsync(s => s.OkulId == a.Id));
                // Bulk updates are filtered too: B's roles are untouched.
                await db.Roles.Where(r => r.OkulId == b.Id).ExecuteUpdateAsync(s => s.SetProperty(r => r.Name, "x"));
            }

            using (tenant.BeginSystemScope(b.Id))
            {
                Assert.DoesNotContain(await db.Roles.ToListAsync(), r => r.Name == "x");
            }
        });
    }

    [Fact]
    public async Task Writes_to_another_school_are_refused()
    {
        var a = await factory.CreateSchoolAsync(await factory.CreateUserWithIdAsync());
        var b = await factory.CreateSchoolAsync(await factory.CreateUserWithIdAsync());

        await factory.WithServicesAsync(async services =>
        {
            var tenant = services.GetRequiredService<ITenantContext>();
            var db = services.GetRequiredService<SchoolsDbContext>();

            SchoolRole roleOfB;
            using (tenant.BeginSystemScope(b.Id))
            {
                roleOfB = await db.Roles.FirstAsync(r => r.Template == RoleTemplates.Teacher);
            }

            using (tenant.BeginSystemScope(a.Id))
            {
                // Modifying a record of school B while A is active.
                roleOfB.Name = "Ele geçirildi";
                await Assert.ThrowsAsync<TenantViolationException>(() => db.SaveChangesAsync());
                db.ChangeTracker.Clear();

                // Creating a record for B while A is active.
                db.Roles.Add(new SchoolRole { Id = Guid.NewGuid(), OkulId = b.Id, Name = "Sızma" });
                await Assert.ThrowsAsync<TenantViolationException>(() => db.SaveChangesAsync());
                db.ChangeTracker.Clear();

                // OkulId is assigned by the server when omitted.
                var role = new SchoolRole { Id = Guid.NewGuid(), Name = $"Rol {Guid.NewGuid():N}"[..20] };
                db.Roles.Add(role);
                await db.SaveChangesAsync();
                Assert.Equal(a.Id, role.OkulId);
            }

            // Without an active school nothing can be written.
            db.Roles.Add(new SchoolRole { Id = Guid.NewGuid(), Name = "Sahipsiz" });
            await Assert.ThrowsAsync<TenantViolationException>(() => db.SaveChangesAsync());
        });
    }

    [Fact]
    public async Task Another_schools_resources_cannot_be_reached_by_id()
    {
        var owner = await factory.CreateUserWithIdAsync();
        await factory.CreateSchoolAsync(owner);
        var foreign = await factory.CreateSchoolAsync(await factory.CreateUserWithIdAsync());
        var foreignRole = await factory.RoleIdAsync(foreign.Id, "teacher");
        using var browser = factory.CreateBrowser();
        await browser.SignInAsync(owner.UserName);

        using var update = await browser.PutAsync($"/api/school/roles/{foreignRole}", new { name = "Değişti", permissions = Array.Empty<string>() });
        Assert.Equal(HttpStatusCode.NotFound, update.StatusCode);
        using var delete = await browser.DeleteAsync($"/api/school/roles/{foreignRole}");
        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
        using var invite = await browser.PostAsync("/api/school/invitations", new { email = "x@example.test", roleId = foreignRole });
        await invite.ExpectAsync(HttpStatusCode.BadRequest);

        var roles = await browser.GetJsonAsync("/api/school/roles");
        Assert.DoesNotContain(roles.EnumerateArray(), r => r.GetProperty("id").GetGuid() == foreignRole);
    }

    private Task DisableMembershipAsync(Guid okulId, Guid userId) =>
        factory.WithServicesAsync(async services =>
        {
            using var scope = services.GetRequiredService<ITenantContext>().BeginSystemScope(okulId);
            var db = services.GetRequiredService<SchoolsDbContext>();
            var membership = await db.Memberships.SingleAsync(m => m.UserId == userId);
            membership.Status = MembershipStatus.Disabled;
            await db.SaveChangesAsync();
        });
}
