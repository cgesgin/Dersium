using SchoolPlatform.Infrastructure.Security;
using SchoolPlatform.Infrastructure.Web;
using SchoolPlatform.Modules.Authentication.Accounts;
using SchoolPlatform.Modules.Authentication.Domain;
using SchoolPlatform.Modules.Authentication.Sessions;
using SchoolPlatform.Modules.Authentication.TwoFactor;
using SchoolPlatform.SharedKernel.Identity;

namespace SchoolPlatform.Modules.Authentication.Endpoints;

public sealed record AccountProfileResponse(
    string UserName, string DisplayName, string? GivenName, string? FamilyName, string? Title,
    string? Email, bool EmailVerified, string? Phone, bool SecurityAlerts);

public sealed record UpdateProfileRequest(string? GivenName, string? FamilyName, string? Title);

public sealed record UpdateContactRequest(string? Phone, bool SecurityAlerts);

public sealed record ChangePasswordRequest(string? CurrentPassword, string? Password, string? PasswordConfirm);

public sealed record ConfirmPasswordRequest(string? Password);

public sealed record TwoFactorStateResponse(bool Enabled, DateTimeOffset? EnabledAtUtc, bool Required, int RecoveryCodesLeft);

/// <summary>Shown once, only to the account's own user, before the authenticator is confirmed.</summary>
public sealed record TwoFactorSetupResponse(string Secret, IReadOnlyList<string> Qr);

public sealed record RecoveryCodesResponse(IReadOnlyList<string> RecoveryCodes);

/// <summary>The signed-in user's own account ("Hesabım"). Every endpoint works on the session's user only.</summary>
internal static class AccountEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/account").WithTags("Account").NoStore().RequireAuthorization();

        group.MapGet("/profile", async (HttpContext http, AccountPortalService account) =>
            TypedResults.Ok(ToProfile(await UserAsync(http, account).ConfigureAwait(false))));

        group.MapPut("/profile", async (UpdateProfileRequest? request, HttpContext http, AccountPortalService account) =>
        {
            if (request is null)
            {
                return ApiResults.EmptyBody();
            }

            var user = await UserAsync(http, account).ConfigureAwait(false);
            var outcome = await account.UpdateProfileAsync(user, request.GivenName, request.FamilyName, request.Title).ConfigureAwait(false);
            return Problem(outcome) ?? Results.Ok(ToProfile(user));
        }).RequireAntiforgeryToken();

        group.MapPut("/contact", async (UpdateContactRequest? request, HttpContext http, AccountPortalService account) =>
        {
            if (request is null)
            {
                return ApiResults.EmptyBody();
            }

            var user = await UserAsync(http, account).ConfigureAwait(false);
            var outcome = await account.UpdateContactAsync(user, request.Phone, request.SecurityAlerts).ConfigureAwait(false);
            return Problem(outcome) ?? Results.Ok(ToProfile(user));
        }).RequireAntiforgeryToken();

        group.MapPost("/password", async (ChangePasswordRequest? request, HttpContext http, AccountPortalService account) =>
        {
            var errors = new ResetPasswordRequest(null, request?.Password, request?.PasswordConfirm).Validate();
            if (string.IsNullOrEmpty(request?.CurrentPassword))
            {
                errors["currentPassword"] = ["Mevcut şifrenizi girin."];
            }

            if (errors.Count > 0)
            {
                return ApiResults.Validation(errors);
            }

            var user = await UserAsync(http, account).ConfigureAwait(false);
            var outcome = await account.ChangePasswordAsync(user, http.GetCurrentSession()!.SessionId, request!.CurrentPassword!, request.Password!)
                .ConfigureAwait(false);
            return Problem(outcome) ?? Results.NoContent();
        }).RequireAntiforgeryToken();

        MapSessions(group);
        MapTwoFactor(group);
    }

    private static void MapSessions(RouteGroupBuilder group)
    {
        group.MapGet("/sessions", async (HttpContext http, SessionManager sessions) =>
        {
            var session = http.GetCurrentSession()!;
            return TypedResults.Ok(await sessions.ListAsync(session.UserId, session.SessionId).ConfigureAwait(false));
        });

        group.MapDelete("/sessions/{id}", async (string id, HttpContext http, SessionManager sessions, ISecurityEventLog events) =>
        {
            var userId = http.GetCurrentSession()!.UserId;
            if (!await sessions.RevokeByReferenceAsync(userId, id).ConfigureAwait(false))
            {
                return ApiResults.NotFound("Oturum bulunamadı; zaten kapanmış olabilir.");
            }

            await events.RecordAsync(SecurityEventTypes.SessionsRevoked, userId, details: "one").ConfigureAwait(false);
            return Results.NoContent();
        }).RequireAntiforgeryToken();

        group.MapPost("/sessions/end-others", async (HttpContext http, SessionManager sessions, ISecurityEventLog events) =>
        {
            var session = http.GetCurrentSession()!;
            await sessions.RevokeOthersAsync(session.UserId, session.SessionId).ConfigureAwait(false);
            await events.RecordAsync(SecurityEventTypes.SessionsRevoked, session.UserId, details: "others").ConfigureAwait(false);
            return Results.NoContent();
        }).RequireAntiforgeryToken();
    }

    private static void MapTwoFactor(RouteGroupBuilder group)
    {
        group.MapGet("/two-factor", async (HttpContext http, TwoFactorService twoFactor, PlatformRoleService roles) =>
        {
            var userId = http.GetCurrentSession()!.UserId;
            var enabledAt = await twoFactor.EnabledAtAsync(userId).ConfigureAwait(false);
            return TypedResults.Ok(new TwoFactorStateResponse(
                enabledAt is not null,
                enabledAt,
                await roles.IsPlatformAdminAsync(userId).ConfigureAwait(false),
                await twoFactor.CountRecoveryCodesAsync(userId).ConfigureAwait(false)));
        });

        group.MapPost("/two-factor/setup", async (ConfirmPasswordRequest? request, HttpContext http, AccountPortalService account) =>
        {
            if (string.IsNullOrEmpty(request?.Password))
            {
                return Problem(AccountOutcome.Invalid("password", "Şifrenizi girin."))!;
            }

            var user = await UserAsync(http, account).ConfigureAwait(false);
            var (outcome, setup) = await account.BeginTwoFactorAsync(user, request.Password).ConfigureAwait(false);
            return Problem(outcome) ?? Results.Ok(new TwoFactorSetupResponse(setup!.Base32Secret, QrCodes.Rows(setup.ProvisioningUri)));
        }).RequireAntiforgeryToken();

        group.MapPost("/two-factor/confirm", async (TwoFactorRequest? request, HttpContext http, AccountPortalService account) =>
        {
            var user = await UserAsync(http, account).ConfigureAwait(false);
            var (outcome, codes) = await account.ConfirmTwoFactorAsync(user, http.GetCurrentSession()!.SessionId, request?.Code ?? string.Empty).ConfigureAwait(false);
            return Problem(outcome) ?? Results.Ok(new RecoveryCodesResponse(codes!));
        }).RequireAntiforgeryToken();

        group.MapPost("/two-factor/disable", async (TwoFactorRequest? request, HttpContext http, AccountPortalService account) =>
        {
            var user = await UserAsync(http, account).ConfigureAwait(false);
            return Problem(await account.DisableTwoFactorAsync(user, request?.Code ?? string.Empty).ConfigureAwait(false)) ?? Results.NoContent();
        }).RequireAntiforgeryToken();

        group.MapPost("/two-factor/recovery-codes", async (TwoFactorRequest? request, HttpContext http, AccountPortalService account) =>
        {
            var user = await UserAsync(http, account).ConfigureAwait(false);
            var (outcome, codes) = await account.RenewRecoveryCodesAsync(user, request?.Code ?? string.Empty).ConfigureAwait(false);
            return Problem(outcome) ?? Results.Ok(new RecoveryCodesResponse(codes!));
        }).RequireAntiforgeryToken();
    }

    private static Task<ApplicationUser> UserAsync(HttpContext http, AccountPortalService account) =>
        account.GetUserAsync(http.GetCurrentSession()!.UserId);

    private static AccountProfileResponse ToProfile(ApplicationUser user) =>
        new(user.UserName!, user.DisplayName ?? user.UserName!, user.GivenName, user.FamilyName, user.Title,
            user.Email, user.EmailConfirmed, user.PhoneNumber, user.SecurityAlerts);

    private static IResult? Problem(AccountOutcome outcome) => outcome.Error switch
    {
        AccountError.None => null,
        AccountError.Validation => ApiResults.Validation(outcome.Errors!.ToDictionary(e => e.Key, e => e.Value)),
        AccountError.LockedOut => AuthEndpoints.LockedOut(),
        AccountError.InvalidCode => ApiResults.Problem(StatusCodes.Status400BadRequest, "invalid_code",
            "Kod doğrulanamadı. Uygulamanızdaki güncel kodu girip tekrar deneyin."),
        AccountError.TwoFactorAlreadyEnabled => ApiResults.Problem(StatusCodes.Status409Conflict, "two_factor_already_enabled",
            "İki aşamalı doğrulama zaten açık."),
        AccountError.TwoFactorNotEnabled => ApiResults.Problem(StatusCodes.Status409Conflict, "two_factor_not_enabled",
            "İki aşamalı doğrulama açık değil."),
        AccountError.TwoFactorSetupByOperator => ApiResults.Problem(StatusCodes.Status403Forbidden, "two_factor_setup_required",
            "Yönetici hesaplarında doğrulama uygulamasını platform işletmecisi kurar."),
        _ => ApiResults.Problem(StatusCodes.Status409Conflict, "two_factor_mandatory",
            "Platform yöneticileri iki aşamalı doğrulamayı kapatamaz."),
    };
}
