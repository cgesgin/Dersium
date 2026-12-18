using System.Net;
using SchoolPlatform.Tests.Infrastructure;

namespace SchoolPlatform.Tests.Schools;

/// <summary>Database-driven school roles/permissions and their policy.</summary>
public sealed class AuthorizationTests(PlatformApiFactory factory)
{
    private const string ViewMembers = "okul.uyeler.goruntule";
    private const string ManageMembers = "okul.uyeler.yonet";
    private const string ManageInvitations = "okul.davetler.yonet";
    private const string ManageRoles = "okul.roller.yonet";

    [Fact]
    public async Task Owner_manages_roles_and_the_permissions_take_effect()
    {
        var owner = await factory.CreateUserWithIdAsync();
        var school = await factory.CreateSchoolAsync(owner);
        var teacher = await factory.CreateUserWithIdAsync();
        await factory.AddMemberAsync(school.Id, teacher.Id, "teacher");
        using var ownerBrowser = await SignInAsync(owner);
        using var teacherBrowser = await SignInAsync(teacher);

        // Teacher can view members but cannot invite.
        using (var invite = await teacherBrowser.GetAsync("/api/school/invitations"))
        {
            Assert.Equal(HttpStatusCode.Forbidden, invite.StatusCode);
        }

        // Owner creates a role with the invitation permission and gives it to the teacher.
        using var create = await ownerBrowser.PostAsync("/api/school/roles", new { name = "Müdür yardımcısı", permissions = new[] { ViewMembers, ManageInvitations } });
        var role = await create.ExpectAsync(HttpStatusCode.OK);
        var roleId = role.GetProperty("id").GetGuid();
        var teacherRole = await factory.RoleIdAsync(school.Id, "teacher");
        var membershipId = await MembershipIdAsync(ownerBrowser, teacher.UserName);
        using (var assign = await ownerBrowser.PutAsync($"/api/school/members/{membershipId}/roles", new { roleIds = new[] { teacherRole, roleId } }))
        {
            Assert.Equal(HttpStatusCode.NoContent, assign.StatusCode);
        }

        using (var allowed = await teacherBrowser.GetAsync("/api/school/invitations"))
        {
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        }

        // Removing the permission from the role removes the access again.
        using (var update = await ownerBrowser.PutAsync($"/api/school/roles/{roleId}", new { name = "Müdür yardımcısı", permissions = new[] { ViewMembers } }))
        {
            Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        }

        using var denied = await teacherBrowser.GetAsync("/api/school/invitations");
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
    }

    [Fact]
    public async Task Users_cannot_grant_permissions_they_do_not_hold()
    {
        var owner = await factory.CreateUserWithIdAsync();
        var school = await factory.CreateSchoolAsync(owner);
        using var ownerBrowser = await SignInAsync(owner);
        using var create = await ownerBrowser.PostAsync("/api/school/roles", new { name = "Rol yöneticisi", permissions = new[] { ViewMembers, ManageRoles } });
        var limitedRole = (await create.ExpectAsync(HttpStatusCode.OK)).GetProperty("id").GetGuid();
        var user = await factory.CreateUserWithIdAsync();
        await factory.AddMemberAsync(school.Id, user.Id, "student");
        var membershipId = await MembershipIdAsync(ownerBrowser, user.UserName);
        using (var assign = await ownerBrowser.PutAsync($"/api/school/members/{membershipId}/roles", new { roleIds = new[] { limitedRole } }))
        {
            Assert.Equal(HttpStatusCode.NoContent, assign.StatusCode);
        }

        using var browser = await SignInAsync(user);

        // Allowed: a role within their own permissions.
        using (var ok = await browser.PostAsync("/api/school/roles", new { name = "Gözlemci", permissions = new[] { ViewMembers } }))
        {
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        }

        // Refused: granting invitation rights they do not have, or editing the administrator role.
        using (var escalate = await browser.PostAsync("/api/school/roles", new { name = "Davetçi", permissions = new[] { ManageInvitations } }))
        {
            Assert.Equal(HttpStatusCode.Forbidden, escalate.StatusCode);
        }

        var adminRole = await factory.RoleIdAsync(school.Id, "admin");
        using (var editAdmin = await browser.PutAsync($"/api/school/roles/{adminRole}", new { name = "Yönetici", permissions = new[] { ViewMembers } }))
        {
            Assert.Equal(HttpStatusCode.Forbidden, editAdmin.StatusCode);
        }

        // No member management permission at all.
        using var members = await browser.PutAsync($"/api/school/members/{membershipId}/roles", new { roleIds = new[] { adminRole } });
        Assert.Equal(HttpStatusCode.Forbidden, members.StatusCode);
    }

    [Fact]
    public async Task Owner_role_is_locked_and_the_last_owner_is_protected()
    {
        var owner = await factory.CreateUserWithIdAsync();
        var school = await factory.CreateSchoolAsync(owner);
        var administrator = await factory.CreateUserWithIdAsync();
        await factory.AddMemberAsync(school.Id, administrator.Id, "admin");
        using var ownerBrowser = await SignInAsync(owner);
        var ownerRole = await factory.RoleIdAsync(school.Id, "owner");
        var adminRole = await factory.RoleIdAsync(school.Id, "admin");

        using (var edit = await ownerBrowser.PutAsync($"/api/school/roles/{ownerRole}", new { name = "Başka", permissions = Array.Empty<string>() }))
        {
            Assert.Equal("owner_role_locked", await edit.ProblemCodeAsync());
        }

        using (var delete = await ownerBrowser.DeleteAsync($"/api/school/roles/{ownerRole}"))
        {
            Assert.Equal("owner_role_locked", await delete.ProblemCodeAsync());
        }

        // An administrator (not owner) cannot take the owner role away or suspend the owner.
        using var adminBrowser = await SignInAsync(administrator);
        var ownerMembership = await MembershipIdAsync(adminBrowser, owner.UserName);
        using (var demote = await adminBrowser.PutAsync($"/api/school/members/{ownerMembership}/roles", new { roleIds = new[] { adminRole } }))
        {
            Assert.Equal(HttpStatusCode.Forbidden, demote.StatusCode);
        }

        using (var suspend = await adminBrowser.PostAsync($"/api/school/members/{ownerMembership}/status", new { active = false }))
        {
            Assert.Equal(HttpStatusCode.Forbidden, suspend.StatusCode);
        }

        // The only owner cannot be demoted, even by an owner; roles in use cannot be deleted.
        var adminMembership = await MembershipIdAsync(ownerBrowser, administrator.UserName);
        using (var promote = await ownerBrowser.PutAsync($"/api/school/members/{adminMembership}/roles", new { roleIds = new[] { ownerRole } }))
        {
            Assert.Equal(HttpStatusCode.NoContent, promote.StatusCode); // two owners now
        }

        using (var demoteOther = await ownerBrowser.PutAsync($"/api/school/members/{adminMembership}/roles", new { roleIds = new[] { adminRole } }))
        {
            Assert.Equal(HttpStatusCode.NoContent, demoteOther.StatusCode); // back to one owner
        }

        using (var self = await ownerBrowser.PutAsync($"/api/school/members/{ownerMembership}/roles", new { roleIds = new[] { adminRole } }))
        {
            Assert.Equal("last_owner", await self.ProblemCodeAsync());
        }

        using var inUse = await ownerBrowser.DeleteAsync($"/api/school/roles/{adminRole}");
        Assert.Equal("role_in_use", await inUse.ProblemCodeAsync());
    }

    [Fact]
    public async Task Suspended_member_cannot_use_the_school_and_members_without_permission_are_refused()
    {
        var owner = await factory.CreateUserWithIdAsync();
        var school = await factory.CreateSchoolAsync(owner);
        var student = await factory.CreateUserWithIdAsync();
        await factory.AddMemberAsync(school.Id, student.Id, "student");
        using var studentBrowser = await SignInAsync(student);
        using var ownerBrowser = await SignInAsync(owner);

        using (var members = await studentBrowser.GetAsync("/api/school/members"))
        {
            Assert.Equal(HttpStatusCode.Forbidden, members.StatusCode); // students cannot list members
        }

        using (var roles = await studentBrowser.GetAsync("/api/school/roles"))
        {
            Assert.Equal(HttpStatusCode.OK, roles.StatusCode);
        }

        var membershipId = await MembershipIdAsync(ownerBrowser, student.UserName);
        using (var suspend = await ownerBrowser.PostAsync($"/api/school/members/{membershipId}/status", new { active = false }))
        {
            Assert.Equal(HttpStatusCode.NoContent, suspend.StatusCode);
        }

        using var after = await studentBrowser.GetAsync("/api/schools/current");
        Assert.Equal("no_active_school", await after.ProblemCodeAsync());
    }

    private async Task<TestBrowser> SignInAsync(TestUser user)
    {
        var browser = factory.CreateBrowser();
        Assert.Equal("/dashboard", (await browser.SignInAsync(user.UserName)).Str("redirectUrl"));
        return browser;
    }

    private static async Task<Guid> MembershipIdAsync(TestBrowser browser, string userName)
    {
        var members = await browser.GetJsonAsync("/api/school/members");
        return members.EnumerateArray().Single(m => m.Str("userName") == userName).GetProperty("membershipId").GetGuid();
    }
}
