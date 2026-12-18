using System.Net;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SchoolPlatform.Modules.Authentication.Domain;
using SchoolPlatform.Modules.Schools.Domain;
using SchoolPlatform.Modules.Schools.Persistence;
using SchoolPlatform.SharedKernel.Security;
using SchoolPlatform.SharedKernel.Tenancy;
using SchoolPlatform.Tests.Infrastructure;

namespace SchoolPlatform.Tests.Schools;

public sealed class InvitationTests(PlatformApiFactory factory)
{
    private const string Password = "Davet-sifre-1";

    [Fact]
    public async Task New_user_accepts_an_invitation_and_joins_with_the_invited_role()
    {
        var (school, owner) = await SchoolWithOwnerAsync();
        var email = NewEmail();
        var token = await InviteAsync(owner, email, await factory.RoleIdAsync(school.Id, "teacher"));

        using var invitee = factory.CreateBrowser();
        using (var lookup = await invitee.PostAsync("/api/invitations/lookup", new { token }))
        {
            var view = await lookup.ExpectAsync(HttpStatusCode.OK);
            Assert.Equal(school.Name, view.Str("schoolName"));
            Assert.Equal("Öğretmen", view.Str("roleName"));
            Assert.Equal("teacher", view.Str("roleTemplate"));
            Assert.Equal(email, view.Str("email"));
            Assert.False(view.GetProperty("accountExists").GetBoolean());
        }

        using (var bad = await invitee.PostAsync("/api/invitations/validate-details", new { token, fullName = "Tek", userName = "a" }))
        {
            var errors = (await bad.ExpectAsync(HttpStatusCode.BadRequest)).GetProperty("errors");
            Assert.True(errors.TryGetProperty("fullName", out _));
            Assert.True(errors.TryGetProperty("userName", out _));
        }

        var userName = $"ogretmen_{Guid.NewGuid():N}"[..20];
        using (var details = await invitee.PostAsync("/api/invitations/validate-details", new { token, fullName = "Mert Kaya", userName }))
        {
            Assert.Equal(HttpStatusCode.OK, details.StatusCode);
        }

        using (var accept = await invitee.PostAsync("/api/invitations/accept-new",
                   new { token, fullName = "Mert Kaya", userName, password = Password, passwordConfirm = Password, termsAccepted = true }))
        {
            Assert.Equal("/dashboard", (await accept.ExpectAsync(HttpStatusCode.OK)).Str("redirectUrl"));
        }

        // Signed in, inside the school, with exactly the invited role.
        var current = await invitee.GetJsonAsync("/api/schools/current");
        Assert.Equal(school.Name, current.Str("name"));
        Assert.Equal(["Öğretmen"], current.GetProperty("roles").EnumerateArray().Select(r => r.GetString()).ToList());
        Assert.Equal(InvitationStatus.Accepted, await StatusAsync(school.Id, token));

        // The token cannot be used again.
        using var reuse = await factory.CreateBrowser().PostAsync("/api/invitations/lookup", new { token });
        Assert.Equal("invitation_used", await reuse.ProblemCodeAsync());
    }

    [Fact]
    public async Task Existing_user_is_added_to_the_school_without_a_new_account()
    {
        var (school, owner) = await SchoolWithOwnerAsync();
        var existing = await factory.CreateUserWithIdAsync();
        var other = await factory.CreateSchoolAsync(await factory.CreateUserWithIdAsync());
        await factory.AddMemberAsync(other.Id, existing.Id, "staff");
        var token = await InviteAsync(owner, existing.Email.ToUpperInvariant(), await factory.RoleIdAsync(school.Id, "admin"));

        using var browser = factory.CreateBrowser();
        using (var lookup = await browser.PostAsync("/api/invitations/lookup", new { token }))
        {
            Assert.True((await lookup.ExpectAsync(HttpStatusCode.OK)).GetProperty("accountExists").GetBoolean());
        }

        using (var create = await browser.PostAsync("/api/invitations/accept-new",
                   new { token, fullName = "Ad Soyad", userName = "yeni_hesap_x", password = Password, passwordConfirm = Password, termsAccepted = true }))
        {
            Assert.Equal("account_exists", await create.ProblemCodeAsync());
        }

        await browser.SignInAsync(existing.UserName);
        using (var accept = await browser.PostAsync("/api/invitations/accept", new { token }))
        {
            Assert.Equal("/dashboard", (await accept.ExpectAsync(HttpStatusCode.OK)).Str("redirectUrl"));
        }

        var memberships = await browser.GetJsonAsync("/api/schools/memberships");
        var names = memberships.GetProperty("schools").EnumerateArray().Select(s => s.Str("name")).ToList();
        Assert.Contains(school.Name, names);
        Assert.Contains(other.Name, names); // existing membership kept
        var accounts = await factory.WithServicesAsync(s => s.GetRequiredService<UserManager<ApplicationUser>>().Users.CountAsync(u => u.Email == existing.Email));
        Assert.Equal(1, accounts);
    }

    [Fact]
    public async Task Invitation_for_another_email_cannot_be_accepted()
    {
        var (school, owner) = await SchoolWithOwnerAsync();
        var token = await InviteAsync(owner, NewEmail(), await factory.RoleIdAsync(school.Id, "teacher"));
        var stranger = await factory.CreateUserWithIdAsync();
        using var browser = factory.CreateBrowser();
        await browser.SignInAsync(stranger.UserName);

        using var accept = await browser.PostAsync("/api/invitations/accept", new { token });

        await accept.ExpectAsync(HttpStatusCode.Forbidden);
        Assert.Equal("invitation_email_mismatch", await accept.ProblemCodeAsync());
        Assert.Equal(InvitationStatus.Sent, await StatusAsync(school.Id, token));
    }

    [Fact]
    public async Task Expired_and_cancelled_invitations_are_refused()
    {
        var (school, owner) = await SchoolWithOwnerAsync();
        var role = await factory.RoleIdAsync(school.Id, "teacher");
        var expired = await InviteAsync(owner, NewEmail(), role);
        var cancelled = await InviteAsync(owner, NewEmail(), role);

        await factory.WithServicesAsync(async services =>
        {
            using var scope = services.GetRequiredService<ITenantContext>().BeginSystemScope(school.Id);
            var hash = SecureTokens.Hash(expired);
            await services.GetRequiredService<SchoolsDbContext>().Invitations.Where(i => i.TokenHash == hash)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.ExpiresAtUtc, DateTimeOffset.UtcNow.AddMinutes(-1)));
        });

        var list = await owner.GetJsonAsync("/api/school/invitations");
        var cancelId = list.EnumerateArray().Single(i => i.Str("email") == EmailOf(cancelled)).GetProperty("id").GetGuid();
        using (var cancel = await owner.PostAsync($"/api/school/invitations/{cancelId}/cancel"))
        {
            Assert.Equal(HttpStatusCode.NoContent, cancel.StatusCode);
        }

        using var browser = factory.CreateBrowser();
        using (var lookup = await browser.PostAsync("/api/invitations/lookup", new { token = expired }))
        {
            Assert.Equal("invitation_expired", await lookup.ProblemCodeAsync());
        }

        using (var lookup = await browser.PostAsync("/api/invitations/lookup", new { token = cancelled }))
        {
            Assert.Equal("invitation_cancelled", await lookup.ProblemCodeAsync());
        }

        using var accept = await browser.PostAsync("/api/invitations/accept-new",
            new { token = cancelled, fullName = "Ad Soyad", userName = "iptal_deneme", password = Password, passwordConfirm = Password, termsAccepted = true });
        Assert.Equal("invitation_cancelled", await accept.ProblemCodeAsync());
        Assert.Equal(InvitationStatus.Expired, await StatusAsync(school.Id, expired));

        using var invalid = await browser.PostAsync("/api/invitations/lookup", new { token = "bilinmeyen-davet-anahtari" });
        Assert.Equal("invitation_invalid", await invalid.ProblemCodeAsync());
    }

    [Fact]
    public async Task Members_and_pending_addresses_cannot_be_invited_twice()
    {
        var (school, owner) = await SchoolWithOwnerAsync();
        var role = await factory.RoleIdAsync(school.Id, "teacher");
        var member = await factory.CreateUserWithIdAsync();
        await factory.AddMemberAsync(school.Id, member.Id, "staff");

        using (var already = await owner.PostAsync("/api/school/invitations", new { email = member.Email, roleId = role }))
        {
            Assert.Equal("already_member", await already.ProblemCodeAsync());
        }

        var email = NewEmail();
        await InviteAsync(owner, email, role);
        using var pending = await owner.PostAsync("/api/school/invitations", new { email, roleId = role });
        Assert.Equal("invitation_pending", await pending.ProblemCodeAsync());
    }

    [Fact]
    public async Task Inviting_requires_permission_and_cannot_hand_out_the_owner_role()
    {
        var (school, _) = await SchoolWithOwnerAsync();
        var teacher = await factory.CreateUserWithIdAsync();
        await factory.AddMemberAsync(school.Id, teacher.Id, "teacher");
        var administrator = await factory.CreateUserWithIdAsync();
        await factory.AddMemberAsync(school.Id, administrator.Id, "admin");
        var ownerRole = await factory.RoleIdAsync(school.Id, "owner");

        using var teacherBrowser = factory.CreateBrowser();
        await teacherBrowser.SignInAsync(teacher.UserName);
        using (var denied = await teacherBrowser.PostAsync("/api/school/invitations", new { email = NewEmail(), roleId = await factory.RoleIdAsync(school.Id, "teacher") }))
        {
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        }

        using var adminBrowser = factory.CreateBrowser();
        await adminBrowser.SignInAsync(administrator.UserName);
        using var escalate = await adminBrowser.PostAsync("/api/school/invitations", new { email = NewEmail(), roleId = ownerRole });
        Assert.Equal("role_not_allowed", await escalate.ProblemCodeAsync());
    }

    [Fact]
    public async Task Failed_invitation_email_is_reported_and_the_invitation_withdrawn()
    {
        var (school, owner) = await SchoolWithOwnerAsync();
        var email = NewEmail();
        factory.Mail.FailFor(email);

        using var response = await owner.PostAsync("/api/school/invitations", new { email, roleId = await factory.RoleIdAsync(school.Id, "teacher") });

        Assert.Equal("email_failed", await response.ProblemCodeAsync());
        var list = await owner.GetJsonAsync("/api/school/invitations");
        Assert.Equal("cancelled", list.EnumerateArray().Single(i => i.Str("email") == email).Str("status"));
    }

    // ------------------------------------------------------------------ helpers

    private readonly Dictionary<string, string> tokenEmails = [];

    private string EmailOf(string token) => tokenEmails[token];

    private static string NewEmail() => $"davetli_{Guid.NewGuid():N}@example.test";

    private async Task<(TestSchool School, TestBrowser Owner)> SchoolWithOwnerAsync()
    {
        var owner = await factory.CreateUserWithIdAsync();
        var school = await factory.CreateSchoolAsync(owner);
        var browser = factory.CreateBrowser();
        Assert.Equal("/dashboard", (await browser.SignInAsync(owner.UserName)).Str("redirectUrl"));
        return (school, browser);
    }

    private async Task<string> InviteAsync(TestBrowser owner, string email, Guid roleId)
    {
        using var response = await owner.PostAsync("/api/school/invitations", new { email, roleId });
        var created = await response.ExpectAsync(HttpStatusCode.OK);
        Assert.Equal("sent", created.Str("status"));
        var token = factory.Mail.LastToken(email, "/invite");
        Assert.NotNull(token);
        tokenEmails[token] = email;
        return token;
    }

    private Task<InvitationStatus> StatusAsync(Guid okulId, string token) =>
        factory.WithServicesAsync(async services =>
        {
            using var scope = services.GetRequiredService<ITenantContext>().BeginSystemScope(okulId);
            var hash = SecureTokens.Hash(token);
            return await services.GetRequiredService<SchoolsDbContext>().Invitations.Where(i => i.TokenHash == hash).Select(i => i.Status).SingleAsync();
        });
}
