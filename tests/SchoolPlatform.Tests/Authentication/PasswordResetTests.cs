using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SchoolPlatform.Modules.Authentication.Persistence;
using SchoolPlatform.SharedKernel.Security;
using SchoolPlatform.Tests.Infrastructure;

namespace SchoolPlatform.Tests.Authentication;

public sealed class PasswordResetTests(PlatformApiFactory factory)
{
    private const string NewPassword = "Yeni-sifre-2026";

    [Fact]
    public async Task Existing_account_receives_a_link_and_can_set_a_new_password()
    {
        var user = await factory.CreateUserWithIdAsync();
        using var oldSession = factory.CreateBrowser();
        await oldSession.SignInAsync(user.UserName);

        using var browser = factory.CreateBrowser();
        using var forgot = await browser.PostAsync("/api/auth/password/forgot", new { identifier = user.Email });
        var body = await forgot.ExpectAsync(HttpStatusCode.OK);
        Assert.Equal("u***" + user.Email[(user.Email.IndexOf('@') - 1)..], body.Str("maskedEmail"));

        var token = factory.Mail.LastToken(user.Email, "/reset-password");
        Assert.NotNull(token);
        using (var check = await browser.PostAsync("/api/auth/password/check", new { token }))
        {
            Assert.Equal(HttpStatusCode.OK, check.StatusCode);
        }

        using (var reset = await browser.PostAsync("/api/auth/password/reset", new { token, password = NewPassword, passwordConfirm = NewPassword }))
        {
            Assert.Equal("/login?reset=1", (await reset.ExpectAsync(HttpStatusCode.OK)).Str("redirectUrl"));
        }

        // Old password no longer works, the new one does, and existing sessions were ended.
        using (var oldLogin = await browser.LoginAsync(user.UserName, PlatformApiFactory.TestPassword))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, oldLogin.StatusCode);
        }

        await browser.SignInAsync(user.UserName, NewPassword);
        Assert.False((await oldSession.GetStatusAsync()).GetProperty("isAuthenticated").GetBoolean());
    }

    [Fact]
    public async Task Unknown_account_gets_the_same_response_and_no_email()
    {
        using var browser = factory.CreateBrowser();
        var address = $"yok_{Guid.NewGuid():N}@example.test";

        using var forgot = await browser.PostAsync("/api/auth/password/forgot", new { identifier = address });

        var body = await forgot.ExpectAsync(HttpStatusCode.OK);
        Assert.StartsWith("y***", body.Str("maskedEmail"), StringComparison.Ordinal);
        Assert.Empty(factory.Mail.To(address));

        using var byName = await browser.PostAsync("/api/auth/password/forgot", new { identifier = "olmayan_kullanici" });
        var nameBody = await byName.ExpectAsync(HttpStatusCode.OK);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, nameBody.GetProperty("maskedEmail").ValueKind);
    }

    [Fact]
    public async Task Used_token_is_rejected()
    {
        var user = await factory.CreateUserWithIdAsync();
        using var browser = factory.CreateBrowser();
        using (await browser.PostAsync("/api/auth/password/forgot", new { identifier = user.UserName }))
        {
        }

        var token = factory.Mail.LastToken(user.Email, "/reset-password");
        using (var first = await browser.PostAsync("/api/auth/password/reset", new { token, password = NewPassword, passwordConfirm = NewPassword }))
        {
            Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        }

        using var second = await browser.PostAsync("/api/auth/password/reset", new { token, password = "Baska-sifre-99", passwordConfirm = "Baska-sifre-99" });
        Assert.Equal("token_used", await second.ProblemCodeAsync());
        using var check = await browser.PostAsync("/api/auth/password/check", new { token });
        Assert.Equal("token_used", await check.ProblemCodeAsync());
    }

    [Fact]
    public async Task Expired_token_is_rejected()
    {
        var user = await factory.CreateUserWithIdAsync();
        using var browser = factory.CreateBrowser();
        using (await browser.PostAsync("/api/auth/password/forgot", new { identifier = user.Email }))
        {
        }

        var token = factory.Mail.LastToken(user.Email, "/reset-password")!;
        await factory.WithServicesAsync(async services =>
        {
            var hash = SecureTokens.Hash(token);
            await services.GetRequiredService<AuthDbContext>().PasswordResetTokens.Where(t => t.TokenHash == hash)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.ExpiresAtUtc, DateTimeOffset.UtcNow.AddMinutes(-1)));
        });

        using var reset = await browser.PostAsync("/api/auth/password/reset", new { token, password = NewPassword, passwordConfirm = NewPassword });
        Assert.Equal("token_expired", await reset.ProblemCodeAsync());
    }

    [Fact]
    public async Task Invalid_token_and_weak_passwords_are_rejected()
    {
        var user = await factory.CreateUserWithIdAsync();
        using var browser = factory.CreateBrowser();
        using (var bogus = await browser.PostAsync("/api/auth/password/check", new { token = "bogus-token-value-123456" }))
        {
            Assert.Equal("token_invalid", await bogus.ProblemCodeAsync());
        }

        using (await browser.PostAsync("/api/auth/password/forgot", new { identifier = user.Email }))
        {
        }

        var token = factory.Mail.LastToken(user.Email, "/reset-password");
        using var weak = await browser.PostAsync("/api/auth/password/reset", new { token, password = "sadeceharf", passwordConfirm = "sadeceharf" });
        var problem = await weak.ExpectAsync(HttpStatusCode.BadRequest);
        Assert.True(problem.GetProperty("errors").TryGetProperty("password", out _));
        using var mismatch = await browser.PostAsync("/api/auth/password/reset", new { token, password = NewPassword, passwordConfirm = "farkli-123" });
        Assert.True((await mismatch.ExpectAsync(HttpStatusCode.BadRequest)).GetProperty("errors").TryGetProperty("passwordConfirm", out _));
    }

    [Fact]
    public async Task Email_delivery_failure_keeps_the_generic_response_and_is_recorded()
    {
        var user = await factory.CreateUserWithIdAsync();
        factory.Mail.FailFor(user.Email);
        using var browser = factory.CreateBrowser();

        using var forgot = await browser.PostAsync("/api/auth/password/forgot", new { identifier = user.Email });

        Assert.Equal(HttpStatusCode.OK, forgot.StatusCode);
        var recorded = await factory.WithServicesAsync(services =>
            services.GetRequiredService<AuthDbContext>().SecurityEvents.AnyAsync(e => e.UserId == user.Id && e.EventType == "password_reset.email_failed"));
        Assert.True(recorded);
    }
}
