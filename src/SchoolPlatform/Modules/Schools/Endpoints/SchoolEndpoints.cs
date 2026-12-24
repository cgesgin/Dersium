using Microsoft.AspNetCore.Http.HttpResults;
using SchoolPlatform.Infrastructure.Security;
using SchoolPlatform.Infrastructure.Web;
using SchoolPlatform.Modules.Schools.Applications;
using SchoolPlatform.Modules.Schools.Domain;
using SchoolPlatform.Modules.Schools.Invitations;
using SchoolPlatform.Modules.Schools.Memberships;
using SchoolPlatform.Modules.Schools.Persistence;
using SchoolPlatform.Modules.Schools.Roles;
using SchoolPlatform.SharedKernel.Identity;
using Microsoft.EntityFrameworkCore;

namespace SchoolPlatform.Modules.Schools.Endpoints;

public sealed record SchoolCard(Guid Id, string Name, string Initials, string Il, IReadOnlyList<string> Roles);

public sealed record MembershipsResponse(string DisplayName, string? Email, bool IsPlatformAdmin, IReadOnlyList<SchoolCard> Schools);

public sealed record SelectSchoolRequest(Guid? OkulId);

public sealed record SchoolRedirect(string RedirectUrl);

public sealed record CurrentSchoolResponse(
    string Name, string Initials, string Il, string Ilce, string Level, bool IsOwner,
    IReadOnlyList<string> Roles, IReadOnlyList<string> Permissions, int SchoolCount, bool IsPlatformAdmin);

public sealed record OwnInvitationsResponse(string? Email, bool EmailVerified, IReadOnlyList<PendingInvitation> Invitations);

public sealed record InvitationTokenRequest(string? Token);

public sealed record InvitationDetailsRequest(string? Token, string? FullName, string? UserName);

public sealed record InvitationAcceptNewRequest(string? Token, string? FullName, string? UserName, string? Password, string? PasswordConfirm, bool TermsAccepted);

public sealed record CreateInvitationRequest(string? Email, Guid? RoleId);

public sealed record MemberRolesRequest(IReadOnlyList<Guid>? RoleIds);

public sealed record MemberStatusRequest(bool Active);

public sealed record DecisionRequest(string? Note);

internal static class SchoolEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        MapSession(endpoints.MapGroup("/api/schools").WithTags("Schools").NoStore());
        MapApplications(endpoints.MapGroup("/api/applications").WithTags("Applications").NoStore());
        MapAccount(endpoints.MapGroup("/api/account").WithTags("Account").NoStore().RequireAuthorization());
        MapInvitations(endpoints.MapGroup("/api/invitations").WithTags("Invitations").NoStore());
        MapSchoolAdministration(endpoints.MapGroup("/api/school").WithTags("School administration").NoStore().RequireAuthorization());
        MapPlatformAdministration(endpoints.MapGroup("/api/admin").WithTags("Platform administration").NoStore().RequireAuthorization().RequirePlatformAdmin());
    }

    // ---------------------------------------------------------------- session / school selection

    private static void MapSession(RouteGroupBuilder group)
    {
        group.MapGet("/memberships", async (HttpContext http, MembershipDirectory directory, IUserAccountService accounts) =>
        {
            var session = http.GetCurrentSession()!;
            var user = await accounts.FindByIdAsync(session.UserId).ConfigureAwait(false);
            var schools = await directory.ListActiveForUserAsync(session.UserId).ConfigureAwait(false);
            return TypedResults.Ok(new MembershipsResponse(
                user?.DisplayName ?? user?.UserName ?? string.Empty,
                user?.Email,
                await http.IsPlatformAdminSessionAsync().ConfigureAwait(false),
                schools.Select(s => new SchoolCard(s.OkulId, s.SchoolName, InvitationService.Initials(s.SchoolName), s.Il, s.RoleNames)).ToList()));
        }).RequireAuthorization();

        group.MapPost("/select", async Task<Results<Ok<SchoolRedirect>, ProblemHttpResult>> (SelectSchoolRequest? request, HttpContext http, SchoolSelectionService selection) =>
        {
            var session = http.GetCurrentSession()!;
            if (request?.OkulId is not Guid okulId || !await selection.SelectAsync(session, okulId).ConfigureAwait(false))
            {
                return ApiResults.Problem(StatusCodes.Status403Forbidden, "membership_invalid", "Bu okula erişiminiz yok ya da üyeliğiniz artık etkin değil.");
            }

            return TypedResults.Ok(new SchoolRedirect(PostLoginNavigator.SchoolDashboard));
        }).RequireAuthorization().RequireAntiforgeryToken();

        group.MapGet("/current", async (HttpContext http, SchoolsDbContext db, MembershipDirectory directory) =>
        {
            var access = http.GetSchoolAccess();
            var school = await db.Schools.AsNoTracking().FirstAsync(s => s.Id == access.OkulId).ConfigureAwait(false);
            var count = (await directory.ListActiveForUserAsync(http.GetCurrentSession()!.UserId).ConfigureAwait(false)).Count;
            return TypedResults.Ok(new CurrentSchoolResponse(
                school.Name, InvitationService.Initials(school.Name), school.Il, school.Ilce, ApplicationValidator.LevelLabel(school.Level),
                access.IsOwner, access.RoleNames, access.Permissions.Order(StringComparer.Ordinal).ToList(), count,
                await http.IsPlatformAdminSessionAsync().ConfigureAwait(false)));
        }).RequireAuthorization().RequireSchoolPermission();
    }

    // ---------------------------------------------------------------- school applications (public)

    private static void MapApplications(RouteGroupBuilder group)
    {
        group.MapGet("/locations", (LocationCatalog locations) => TypedResults.Ok(locations.Provinces))
            .AllowAnonymous();

        group.MapPost("/validate", async Task<Results<Ok, ValidationProblem>> (ApplicationStepRequest? request, ApplicationService applications) =>
        {
            if (request?.Form is null || request.Step is < ApplicationValidator.SchoolStep or > ApplicationValidator.ContactStep)
            {
                return ApiResults.EmptyBody();
            }

            // Only the fields of the requested step (and the steps before it) are validated.
            var errors = await applications.ValidateStepAsync(request.Form, request.Step).ConfigureAwait(false);
            return errors.Count > 0 ? ApiResults.Validation(errors) : TypedResults.Ok();
        }).AllowAnonymous().RequireAntiforgeryToken().RequireRateLimiting(SecurityServiceCollectionExtensions.PublicFormRateLimitPolicy);

        group.MapPost("/", async Task<Results<Ok<SubmittedApplication>, ValidationProblem>> (ApplicationForm? form, HttpContext http, ApplicationService applications) =>
        {
            if (form is null)
            {
                return ApiResults.EmptyBody();
            }

            var outcome = await applications.SubmitAsync(form, http.GetCurrentSession()?.UserId).ConfigureAwait(false);
            return outcome.Errors is { Count: > 0 }
                ? ApiResults.Validation(outcome.Errors.ToDictionary(e => e.Key, e => e.Value))
                : TypedResults.Ok(outcome.Application!);
        }).AllowAnonymous().RequireAntiforgeryToken().RequireRateLimiting(SecurityServiceCollectionExtensions.PublicFormRateLimitPolicy);
    }

    // ---------------------------------------------------------------- account portal (own invitations and applications)

    private static void MapAccount(RouteGroupBuilder group)
    {
        group.MapGet("/invitations", async (HttpContext http, IUserAccountService accounts, InvitationService invitations) =>
        {
            var user = await CurrentUserAsync(http, accounts).ConfigureAwait(false);
            return TypedResults.Ok(new OwnInvitationsResponse(user.Email, user.EmailConfirmed, await invitations.ListPendingForUserAsync(user).ConfigureAwait(false)));
        });

        group.MapPost("/invitations/{invitationId:guid}/accept", async Task<Results<Ok<SchoolRedirect>, ProblemHttpResult>> (
            Guid invitationId, HttpContext http, IUserAccountService accounts, InvitationService invitations, SchoolSelectionService selection) =>
        {
            var outcome = await invitations.AcceptOwnAsync(invitationId, await CurrentUserAsync(http, accounts).ConfigureAwait(false)).ConfigureAwait(false);
            if (!outcome.Succeeded)
            {
                return InvitationProblem(outcome.Error);
            }

            var selected = await selection.SelectAsync(http.GetCurrentSession()!, outcome.OkulId!.Value, "invitation").ConfigureAwait(false);
            return TypedResults.Ok(new SchoolRedirect(selected ? PostLoginNavigator.SchoolDashboard : PostLoginNavigator.AccountPortal));
        }).RequireAntiforgeryToken();

        group.MapPost("/invitations/{invitationId:guid}/decline", async Task<Results<NoContent, ProblemHttpResult>> (
            Guid invitationId, HttpContext http, IUserAccountService accounts, InvitationService invitations) =>
        {
            var outcome = await invitations.DeclineOwnAsync(invitationId, await CurrentUserAsync(http, accounts).ConfigureAwait(false)).ConfigureAwait(false);
            return outcome.Succeeded ? TypedResults.NoContent() : InvitationProblem(outcome.Error);
        }).RequireAntiforgeryToken();

        group.MapGet("/applications", async (HttpContext http, IUserAccountService accounts, ApplicationService applications) =>
            TypedResults.Ok(await applications.ListForUserAsync(await CurrentUserAsync(http, accounts).ConfigureAwait(false)).ConfigureAwait(false)));
    }

    private static async Task<UserAccountInfo> CurrentUserAsync(HttpContext http, IUserAccountService accounts) =>
        await accounts.FindByIdAsync(http.GetCurrentSession()!.UserId).ConfigureAwait(false)
        ?? throw new InvalidOperationException("The session's user does not exist.");

    // ---------------------------------------------------------------- invitation acceptance

    private static void MapInvitations(RouteGroupBuilder group)
    {
        group.MapPost("/lookup", async Task<Results<Ok<InvitationView>, ProblemHttpResult>> (InvitationTokenRequest? request, InvitationService invitations) =>
        {
            var outcome = await invitations.LookupAsync(request?.Token).ConfigureAwait(false);
            return outcome.Succeeded ? TypedResults.Ok(outcome.View!) : InvitationProblem(outcome.Error);
        }).AllowAnonymous().RequireAntiforgeryToken().RequireRateLimiting(SecurityServiceCollectionExtensions.PublicFormRateLimitPolicy);

        group.MapPost("/validate-details", async Task<Results<Ok, ValidationProblem, ProblemHttpResult>> (InvitationDetailsRequest? request, InvitationService invitations) =>
        {
            var outcome = await invitations.ValidateDetailsAsync(request?.Token, new NewAccountDetails(request?.FullName, request?.UserName)).ConfigureAwait(false);
            return outcome.Error switch
            {
                InvitationError.None => TypedResults.Ok(),
                InvitationError.Validation => ApiResults.Validation(outcome.Errors!.ToDictionary(e => e.Key, e => e.Value)),
                _ => InvitationProblem(outcome.Error),
            };
        }).AllowAnonymous().RequireAntiforgeryToken().RequireRateLimiting(SecurityServiceCollectionExtensions.PublicFormRateLimitPolicy);

        group.MapPost("/accept-new", async Task<Results<Ok<SchoolRedirect>, ValidationProblem, ProblemHttpResult>> (
            InvitationAcceptNewRequest? request, HttpContext http, InvitationService invitations, IUserAccountService accounts, SchoolSelectionService selection) =>
        {
            if (request is null)
            {
                return ApiResults.EmptyBody();
            }

            if (http.GetCurrentSession() is not null)
            {
                return ApiResults.Problem(StatusCodes.Status409Conflict, "signed_in",
                    "Şu anda başka bir hesapla oturum açık. Yeni hesap oluşturmak için önce çıkış yapın.");
            }

            var outcome = await invitations.AcceptAsNewUserSafeAsync(request.Token, new NewAccountDetails(request.FullName, request.UserName),
                request.Password, request.PasswordConfirm, request.TermsAccepted).ConfigureAwait(false);
            if (outcome.Error == InvitationError.Validation)
            {
                return ApiResults.Validation(outcome.Errors!.ToDictionary(e => e.Key, e => e.Value));
            }

            if (!outcome.Succeeded)
            {
                return InvitationProblem(outcome.Error);
            }

            // The new account is signed in (a normal, non-persistent session) and lands in the school it joined.
            var userId = outcome.UserId!.Value;
            var sessionId = await accounts.SignInAsync(userId, rememberMe: false).ConfigureAwait(false);
            var selected = await selection.SelectAsync(new CurrentSession(sessionId, userId, null, false), outcome.OkulId!.Value, "invitation")
                .ConfigureAwait(false);
            return TypedResults.Ok(new SchoolRedirect(selected ? PostLoginNavigator.SchoolDashboard : PostLoginNavigator.AccountPortal));
        }).AllowAnonymous().RequireAntiforgeryToken().RequireRateLimiting(SecurityServiceCollectionExtensions.PublicFormRateLimitPolicy);

        group.MapPost("/accept", async Task<Results<Ok<SchoolRedirect>, ProblemHttpResult>> (
            InvitationTokenRequest? request, HttpContext http, InvitationService invitations, SchoolSelectionService selection) =>
        {
            var session = http.GetCurrentSession()!;
            var outcome = await invitations.AcceptAsExistingUserAsync(request?.Token, session.UserId).ConfigureAwait(false);
            if (!outcome.Succeeded)
            {
                return InvitationProblem(outcome.Error);
            }

            var selected = await selection.SelectAsync(session, outcome.OkulId!.Value, "invitation").ConfigureAwait(false);
            return TypedResults.Ok(new SchoolRedirect(selected ? PostLoginNavigator.SchoolDashboard : PostLoginNavigator.AccountPortal));
        }).RequireAuthorization().RequireAntiforgeryToken();
    }

    // ---------------------------------------------------------------- school administration (active school)

    private static void MapSchoolAdministration(RouteGroupBuilder group)
    {
        group.MapGet("/members", async (HttpContext http, MemberService members) =>
        {
            var access = http.GetSchoolAccess();
            var list = await members.ListAsync(http.GetCurrentSession()!.UserId, access.Has(SchoolPermissions.ManageMembers)).ConfigureAwait(false);
            return TypedResults.Ok(list);
        }).RequireSchoolPermission(SchoolPermissions.ViewMembers);

        group.MapPut("/members/{membershipId:guid}/roles", async (Guid membershipId, MemberRolesRequest? request, HttpContext http, MemberService members) =>
            MemberResult(await members.SetRolesAsync(http.GetSchoolAccess(), http.GetCurrentSession()!.UserId, membershipId, request?.RoleIds).ConfigureAwait(false)))
            .RequireSchoolPermission(SchoolPermissions.ManageMembers).RequireAntiforgeryToken();

        group.MapPost("/members/{membershipId:guid}/status", async (Guid membershipId, MemberStatusRequest? request, HttpContext http, MemberService members) =>
            request is null
                ? ApiResults.EmptyBody()
                : MemberResult(await members.SetActiveAsync(http.GetSchoolAccess(), http.GetCurrentSession()!.UserId, membershipId, request.Active).ConfigureAwait(false)))
            .RequireSchoolPermission(SchoolPermissions.ManageMembers).RequireAntiforgeryToken();

        group.MapGet("/permissions", async (RoleService roles) => TypedResults.Ok(await roles.PermissionsAsync().ConfigureAwait(false)))
            .RequireSchoolPermission();

        group.MapGet("/roles", async (HttpContext http, RoleService roles) => TypedResults.Ok(await roles.ListAsync(http.GetSchoolAccess()).ConfigureAwait(false)))
            .RequireSchoolPermission(); // any active member: needed to show role names

        group.MapPost("/roles", async (RoleRequest? request, HttpContext http, RoleService roles) =>
            RoleResult(await roles.CreateAsync(http.GetSchoolAccess(), request ?? new RoleRequest(null, null)).ConfigureAwait(false)))
            .RequireSchoolPermission(SchoolPermissions.ManageRoles).RequireAntiforgeryToken();

        group.MapPut("/roles/{roleId:guid}", async (Guid roleId, RoleRequest? request, HttpContext http, RoleService roles) =>
            RoleResult(await roles.UpdateAsync(http.GetSchoolAccess(), roleId, request ?? new RoleRequest(null, null)).ConfigureAwait(false)))
            .RequireSchoolPermission(SchoolPermissions.ManageRoles).RequireAntiforgeryToken();

        group.MapDelete("/roles/{roleId:guid}", async (Guid roleId, HttpContext http, RoleService roles) =>
            RoleResult(await roles.DeleteAsync(http.GetSchoolAccess(), roleId).ConfigureAwait(false)))
            .RequireSchoolPermission(SchoolPermissions.ManageRoles).RequireAntiforgeryToken();

        group.MapGet("/invitations", async (InvitationService invitations) => TypedResults.Ok(await invitations.ListAsync().ConfigureAwait(false)))
            .RequireSchoolPermission(SchoolPermissions.ManageInvitations);

        group.MapPost("/invitations", async (CreateInvitationRequest? request, HttpContext http, InvitationService invitations) =>
        {
            var outcome = await invitations.CreateAsync(http.GetSchoolAccess(), http.GetCurrentSession()!.UserId, request?.Email, request?.RoleId ?? Guid.Empty)
                .ConfigureAwait(false);
            return outcome.Error switch
            {
                InvitationError.None => Results.Ok(outcome.Created),
                InvitationError.Validation => ApiResults.Validation(outcome.Errors!.ToDictionary(e => e.Key, e => e.Value)),
                _ => InvitationProblem(outcome.Error),
            };
        }).RequireSchoolPermission(SchoolPermissions.ManageInvitations).RequireAntiforgeryToken();

        group.MapPost("/invitations/{invitationId:guid}/cancel", async (Guid invitationId, HttpContext http, InvitationService invitations) =>
        {
            var outcome = await invitations.CancelAsync(invitationId, http.GetCurrentSession()!.UserId).ConfigureAwait(false);
            return outcome.Succeeded ? Results.NoContent() : InvitationProblem(outcome.Error);
        }).RequireSchoolPermission(SchoolPermissions.ManageInvitations).RequireAntiforgeryToken();
    }

    // ---------------------------------------------------------------- platform administration (role + 2FA)

    private static void MapPlatformAdministration(RouteGroupBuilder group)
    {
        group.MapGet("/applications", async (string? status, ApplicationReviewService reviews) =>
            TypedResults.Ok(await reviews.ListAsync(status).ConfigureAwait(false)));

        group.MapGet("/applications/{id:guid}", async (Guid id, ApplicationReviewService reviews) =>
            await reviews.GetAsync(id).ConfigureAwait(false) is { } detail ? Results.Ok(detail) : ApiResults.NotFound());

        group.MapPost("/applications/{id:guid}/review", async (Guid id, HttpContext http, ApplicationReviewService reviews) =>
            ReviewResult(await reviews.StartReviewAsync(id, http.GetCurrentSession()!.UserId).ConfigureAwait(false)))
            .RequireAntiforgeryToken();

        group.MapPost("/applications/{id:guid}/approve", async (Guid id, DecisionRequest? request, HttpContext http, ApplicationReviewService reviews) =>
            NoteTooLong(request) ?? ReviewResult(await reviews.ApproveAsync(id, http.GetCurrentSession()!.UserId, request?.Note).ConfigureAwait(false)))
            .RequireAntiforgeryToken();

        group.MapPost("/applications/{id:guid}/reject", async (Guid id, DecisionRequest? request, HttpContext http, ApplicationReviewService reviews) =>
            NoteTooLong(request) ?? ReviewResult(await reviews.RejectAsync(id, http.GetCurrentSession()!.UserId, request?.Note).ConfigureAwait(false)))
            .RequireAntiforgeryToken();

        group.MapPost("/applications/{id:guid}/provision", async (Guid id, HttpContext http, ApplicationReviewService reviews) =>
            ReviewResult(await reviews.ProvisionAsync(id, http.GetCurrentSession()!.UserId).ConfigureAwait(false)))
            .RequireAntiforgeryToken();
    }

    // ---------------------------------------------------------------- result mapping (Turkish messages)

    private static ValidationProblem? NoteTooLong(DecisionRequest? request) =>
        request?.Note is { Length: > SchoolApplication.NoteMaxLength }
            ? ApiResults.Validation(new Dictionary<string, string[]> { ["note"] = [$"Açıklama en fazla {SchoolApplication.NoteMaxLength} karakter olabilir."] })
            : null;

    private static IResult ReviewResult(ReviewOutcome outcome) => outcome.Error switch
    {
        ReviewError.None => Results.Ok(new { application = outcome.Application, notificationSent = outcome.NotificationSent }),
        ReviewError.NotFound => ApiResults.NotFound(),
        ReviewError.InvalidState => ApiResults.Problem(StatusCodes.Status409Conflict, "invalid_state", "Başvurunun mevcut durumu bu işleme uygun değil."),
        ReviewError.Conflict => ApiResults.Problem(StatusCodes.Status409Conflict, "conflict", "Başvuru başka bir yönetici tarafından güncellendi. Sayfayı yenileyin."),
        _ => ApiResults.Problem(StatusCodes.Status409Conflict, "duplicate_school", "Bu kurum koduyla kayıtlı bir okul zaten var."),
    };

    private static IResult MemberResult(MemberError error) => error switch
    {
        MemberError.None => Results.NoContent(),
        MemberError.NotFound => ApiResults.NotFound(),
        MemberError.Validation => ApiResults.Validation(new Dictionary<string, string[]> { ["roleIds"] = ["En az bir geçerli rol seçin."] }),
        MemberError.LastOwner => ApiResults.Problem(StatusCodes.Status409Conflict, "last_owner", "Okulun son ana yöneticisi kaldırılamaz veya askıya alınamaz."),
        MemberError.Self => ApiResults.Problem(StatusCodes.Status409Conflict, "self", "Kendi üyeliğinizi askıya alamazsınız."),
        _ => ApiResults.Forbidden(),
    };

    private static IResult RoleResult(RoleOutcome outcome) => outcome.Error switch
    {
        RoleError.None => outcome.Role is null ? Results.NoContent() : Results.Ok(outcome.Role),
        RoleError.NotFound => ApiResults.NotFound(),
        RoleError.Validation or RoleError.DuplicateName => ApiResults.Validation(outcome.Errors!.ToDictionary(e => e.Key, e => e.Value)),
        RoleError.OwnerRoleLocked => ApiResults.Problem(StatusCodes.Status409Conflict, "owner_role_locked", "Ana yönetici rolü değiştirilemez veya silinemez."),
        RoleError.InUse => ApiResults.Problem(StatusCodes.Status409Conflict, "role_in_use", "Bu rol kullanıcılara veya bekleyen davetlere atanmış; önce onları değiştirin."),
        _ => ApiResults.Forbidden(),
    };

    internal static ProblemHttpResult InvitationProblem(InvitationError error) => error switch
    {
        InvitationError.Expired => ApiResults.Problem(StatusCodes.Status410Gone, "invitation_expired", "Bu davetin süresi dolmuş. Okul yöneticinizden yeni bir davet isteyin."),
        InvitationError.Cancelled => ApiResults.Problem(StatusCodes.Status410Gone, "invitation_cancelled", "Bu davet okul tarafından iptal edilmiş."),
        InvitationError.Declined => ApiResults.Problem(StatusCodes.Status410Gone, "invitation_declined", "Bu davet reddedilmiş. Katılmak isterseniz okul yöneticinizden yeni bir davet isteyin."),
        InvitationError.AlreadyAccepted => ApiResults.Problem(StatusCodes.Status410Gone, "invitation_used", "Bu davet daha önce kullanılmış. Hesabınızla giriş yapabilirsiniz."),
        InvitationError.EmailMismatch => ApiResults.Problem(StatusCodes.Status403Forbidden, "invitation_email_mismatch", "Bu davet başka bir e-posta adresine gönderilmiş. Davetin gönderildiği adresin hesabıyla giriş yapın."),
        InvitationError.AlreadyMember => ApiResults.Problem(StatusCodes.Status409Conflict, "already_member", "Bu kişi zaten okulun üyesi."),
        InvitationError.AccountExists => ApiResults.Problem(StatusCodes.Status409Conflict, "account_exists", "Bu e-posta adresiyle bir hesap zaten var. Mevcut hesabınızla giriş yapın."),
        InvitationError.PendingExists => ApiResults.Problem(StatusCodes.Status409Conflict, "invitation_pending", "Bu adrese gönderilmiş, henüz kabul edilmemiş bir davet zaten var."),
        InvitationError.RoleNotAllowed => ApiResults.Problem(StatusCodes.Status403Forbidden, "role_not_allowed", "Bu rolü atama yetkiniz yok."),
        InvitationError.NotFound => ApiResults.NotFound(),
        InvitationError.EmailFailed => ApiResults.Problem(StatusCodes.Status502BadGateway, "email_failed", "Davet e-postası gönderilemedi; davet oluşturulmadı. Lütfen daha sonra tekrar deneyin."),
        _ => ApiResults.Problem(StatusCodes.Status400BadRequest, "invitation_invalid", "Davet bağlantısı geçersiz. E-postadaki bağlantıyı eksiksiz açtığınızdan emin olun."),
    };
}
