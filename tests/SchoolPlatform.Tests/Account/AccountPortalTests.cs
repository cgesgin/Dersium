using System.Net;
using SchoolPlatform.Tests.Infrastructure;

namespace SchoolPlatform.Tests.Account;

/// <summary>Hesabım: pages, profile, contact details, pending invitations and own applications.</summary>
public sealed class AccountPortalTests(PlatformApiFactory factory)
{
    [Theory]
    [InlineData("/hesap")]
    [InlineData("/hesap/okullar")]
    [InlineData("/hesap/basvurular")]
    [InlineData("/hesap/profil")]
    [InlineData("/hesap/guvenlik")]
    [InlineData("/hesap/iletisim")]
    public async Task Portal_pages_need_a_session_and_are_not_cached(string path)
    {
        using var browser = factory.CreateBrowser();
        using (var anonymous = await browser.GetAsync(path))
        {
            Assert.Equal(HttpStatusCode.Redirect, anonymous.StatusCode);
            Assert.Contains("/login?returnUrl=", anonymous.Headers.Location!.ToString(), StringComparison.Ordinal);
        }

        await browser.SignInAsync((await factory.CreateUserWithIdAsync()).UserName);
        using var page = await browser.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.True(page.Headers.CacheControl!.NoStore);
        Assert.DoesNotContain("<!--#", await page.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/select-school")]
    [InlineData("/no-school")]
    public async Task Old_addresses_lead_to_the_portal(string path)
    {
        using var browser = factory.CreateBrowser();
        await browser.SignInAsync((await factory.CreateUserWithIdAsync()).UserName);
        using var page = await browser.GetAsync(path);
        Assert.Equal("/hesap", page.Headers.Location!.ToString());
    }

    [Fact]
    public async Task Profile_update_changes_the_display_name_everywhere()
    {
        var (_, browser) = await SignedInAsync("Ayşe Nur Yılmaz");
        var before = await browser.GetJsonAsync("/api/account/profile");
        Assert.Equal("Ayşe Nur", before.Str("givenName")); // split at the last space
        Assert.Equal("Yılmaz", before.Str("familyName"));

        using (var update = await browser.PutAsync("/api/account/profile", new { givenName = " Ayşe ", familyName = "Demir", title = "Müdür" }))
        {
            Assert.Equal("Ayşe Demir", (await update.ExpectAsync(HttpStatusCode.OK)).Str("displayName"));
        }

        Assert.Equal("Ayşe Demir", (await browser.GetJsonAsync("/api/schools/memberships")).Str("displayName"));
        Assert.Equal("Müdür", (await browser.GetJsonAsync("/api/account/profile")).Str("title"));

        using var bad = await browser.PutAsync("/api/account/profile", new { givenName = "", familyName = new string('a', 101), title = "x\u0001" });
        var errors = (await bad.ExpectAsync(HttpStatusCode.BadRequest)).GetProperty("errors");
        Assert.Equal(["familyName", "givenName", "title"], errors.EnumerateObject().Select(e => e.Name).Order(StringComparer.Ordinal));
        browser.Dispose();
    }

    [Fact]
    public async Task Contact_details_are_normalised_and_the_email_is_read_only()
    {
        var (user, browser) = await SignedInAsync();

        using (var update = await browser.PutAsync("/api/account/contact", new { phone = "05321234567", securityAlerts = false, email = "baska@example.test" }))
        {
            Assert.Equal("0532 123 45 67", (await update.ExpectAsync(HttpStatusCode.OK)).Str("phone"));
        }

        var profile = await browser.GetJsonAsync("/api/account/profile");
        Assert.Equal(user.Email, profile.Str("email"));
        Assert.False(profile.GetProperty("securityAlerts").GetBoolean());

        using (var bad = await browser.PutAsync("/api/account/contact", new { phone = "123", securityAlerts = true }))
        {
            Assert.True((await bad.ExpectAsync(HttpStatusCode.BadRequest)).GetProperty("errors").TryGetProperty("phone", out _));
        }

        // Turning alerts off is itself announced (a stolen session cannot do it silently); a later change is not.
        using (var change = await browser.PostAsync("/api/account/password",
                   new { currentPassword = PlatformApiFactory.TestPassword, password = "Yepyeni-sifre-1", passwordConfirm = "Yepyeni-sifre-1" }))
        {
            Assert.Equal(HttpStatusCode.NoContent, change.StatusCode);
        }

        Assert.Contains("uyarıları kapatıldı", Assert.Single(factory.Mail.To(user.Email)).Subject, StringComparison.Ordinal);
        browser.Dispose();
    }

    [Fact]
    public async Task Pending_invitation_is_accepted_from_the_portal()
    {
        var (user, browser) = await SignedInAsync();
        await factory.ConfirmEmailAsync(user);
        var (school, owner) = await InviteAsync(user);

        var invitation = Assert.Single((await browser.GetJsonAsync("/api/account/invitations")).GetProperty("invitations").EnumerateArray());
        Assert.Equal(school.Name, invitation.Str("schoolName"));
        Assert.Equal("Öğretmen", invitation.Str("roleName"));

        using (var accept = await browser.PostAsync($"/api/account/invitations/{invitation.Str("id")}/accept"))
        {
            Assert.Equal("/dashboard", (await accept.ExpectAsync(HttpStatusCode.OK)).Str("redirectUrl"));
        }

        Assert.Equal(school.Name, (await browser.GetJsonAsync("/api/schools/current")).Str("name"));
        Assert.Empty((await browser.GetJsonAsync("/api/account/invitations")).GetProperty("invitations").EnumerateArray());
        browser.Dispose();
        owner.Dispose();
    }

    [Fact]
    public async Task Declined_invitation_is_gone_for_good_and_the_school_sees_it()
    {
        var (user, browser) = await SignedInAsync();
        await factory.ConfirmEmailAsync(user);
        var (school, owner) = await InviteAsync(user);
        var token = factory.Mail.LastToken(user.Email, "/invite");
        var id = (await browser.GetJsonAsync("/api/account/invitations")).GetProperty("invitations")[0].Str("id");

        using (var decline = await browser.PostAsync($"/api/account/invitations/{id}/decline"))
        {
            Assert.Equal(HttpStatusCode.NoContent, decline.StatusCode);
        }

        Assert.Equal("declined", (await owner.GetJsonAsync("/api/school/invitations"))[0].Str("status"));
        using (var accept = await browser.PostAsync("/api/invitations/accept", new { token }))
        {
            Assert.Equal("invitation_declined", await accept.ProblemCodeAsync());
        }

        // The school may invite the same person again.
        using var again = await owner.PostAsync("/api/school/invitations", new { email = user.Email, roleId = await factory.RoleIdAsync(school.Id, "teacher") });
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        browser.Dispose();
        owner.Dispose();
    }

    [Fact]
    public async Task Someone_elses_invitation_can_be_neither_seen_nor_used()
    {
        var invited = await factory.CreateUserWithIdAsync();
        var (_, owner) = await InviteAsync(invited);
        var id = (await owner.GetJsonAsync("/api/school/invitations"))[0].Str("id");
        var (stranger, browser) = await SignedInAsync();
        await factory.ConfirmEmailAsync(stranger);

        Assert.Empty((await browser.GetJsonAsync("/api/account/invitations")).GetProperty("invitations").EnumerateArray());
        using var accept = await browser.PostAsync($"/api/account/invitations/{id}/accept");
        using var decline = await browser.PostAsync($"/api/account/invitations/{id}/decline");

        Assert.Equal(HttpStatusCode.NotFound, accept.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, decline.StatusCode);
        Assert.Equal("sent", (await owner.GetJsonAsync("/api/school/invitations"))[0].Str("status"));
        browser.Dispose();
        owner.Dispose();
    }

    [Fact]
    public async Task Unverified_address_does_not_reveal_invitations_or_applications()
    {
        var (user, browser) = await SignedInAsync();
        var (_, owner) = await InviteAsync(user);
        await SubmitAsync(factory.CreateBrowser(), user.Email);

        var invitations = await browser.GetJsonAsync("/api/account/invitations");
        Assert.False(invitations.GetProperty("emailVerified").GetBoolean());
        Assert.Empty(invitations.GetProperty("invitations").EnumerateArray());
        Assert.Empty((await browser.GetJsonAsync("/api/account/applications")).EnumerateArray());
        browser.Dispose();
        owner.Dispose();
    }

    [Fact]
    public async Task Applications_are_found_by_account_or_verified_address()
    {
        var (user, browser) = await SignedInAsync();
        var signedIn = await SubmitAsync(browser, "baska.yetkili@example.test"); // sent while signed in
        var byEmail = await SubmitAsync(factory.CreateBrowser(), user.Email); // sent before signing in
        await SubmitAsync(factory.CreateBrowser(), $"ilgisiz_{Guid.NewGuid():N}@example.test");

        Assert.Equal([signedIn], await NumbersAsync(browser));
        await factory.ConfirmEmailAsync(user);
        Assert.Equal(new[] { signedIn, byEmail }.Order(StringComparer.Ordinal), (await NumbersAsync(browser)).Order(StringComparer.Ordinal));
        browser.Dispose();
    }

    [Fact]
    public async Task Password_link_sent_to_the_address_verifies_it()
    {
        var (user, browser) = await SignedInAsync();
        using (await browser.PostAsync("/api/auth/password/forgot", new { identifier = user.Email }))
        {
        }

        using (var reset = await browser.PostAsync("/api/auth/password/reset", new
               {
                   token = factory.Mail.LastToken(user.Email, "/reset-password"), password = "Yepyeni-sifre-1", passwordConfirm = "Yepyeni-sifre-1",
               }))
        {
            Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        }

        using var next = factory.CreateBrowser();
        await next.SignInAsync(user.UserName, "Yepyeni-sifre-1");
        Assert.True((await next.GetJsonAsync("/api/account/invitations")).GetProperty("emailVerified").GetBoolean());
        browser.Dispose();
    }

    private async Task<(TestUser User, TestBrowser Browser)> SignedInAsync(string displayName = "Test Kullanıcı")
    {
        var user = await factory.CreateUserWithIdAsync(displayName: displayName);
        var browser = factory.CreateBrowser();
        await browser.SignInAsync(user.UserName);
        return (user, browser);
    }

    private async Task<(TestSchool School, TestBrowser Owner)> InviteAsync(TestUser user)
    {
        var owner = await factory.CreateUserWithIdAsync();
        var school = await factory.CreateSchoolAsync(owner);
        var browser = factory.CreateBrowser();
        await browser.SignInAsync(owner.UserName);
        using var invite = await browser.PostAsync("/api/school/invitations", new { email = user.Email, roleId = await factory.RoleIdAsync(school.Id, "teacher") });
        await invite.ExpectAsync(HttpStatusCode.OK);
        return (school, browser);
    }

    private static async Task<string> SubmitAsync(TestBrowser browser, string contactEmail)
    {
        using var response = await browser.PostAsync("/api/applications", SchoolTestData.Form(contactEmail));
        return (await response.ExpectAsync(HttpStatusCode.OK)).Str("number")!;
    }

    private static async Task<List<string>> NumbersAsync(TestBrowser browser) =>
        (await browser.GetJsonAsync("/api/account/applications")).EnumerateArray().Select(a => a.Str("number")!).ToList();
}
