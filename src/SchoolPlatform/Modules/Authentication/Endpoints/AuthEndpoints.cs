using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using SchoolPlatform.Infrastructure.Security;
using SchoolPlatform.Infrastructure.Web;
using SchoolPlatform.Modules.Authentication.Accounts;
using SchoolPlatform.Modules.Authentication.Domain;
using SchoolPlatform.Modules.Authentication.Login;
using SchoolPlatform.Modules.Authentication.Passwords;
using SchoolPlatform.Modules.Authentication.Sessions;
using SchoolPlatform.SharedKernel.Identity;

namespace SchoolPlatform.Modules.Authentication.Endpoints;

internal static class AuthEndpoints
{
    public const string LoginRateLimitPolicy = "auth-login";
    public const string DefaultRedirect = "/dashboard";
    public const string TwoFactorPage = "/login/verify";

    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/auth")
            .WithTags("Authentication")
            // Authentication responses must never be cached by browsers or proxies.
            .NoStore();

        group.MapPost("/login", LoginAsync)
            .AllowAnonymous()
            .RequireAntiforgeryToken()
            .RequireRateLimiting(LoginRateLimitPolicy);

        group.MapPost("/two-factor", VerifyTwoFactorAsync)
            .AllowAnonymous()
            .RequireAntiforgeryToken()
            .RequireRateLimiting(LoginRateLimitPolicy);

        group.MapPost("/logout", LogoutAsync)
            .AllowAnonymous() // Idempotent: logging out without a session is not an error.
            .RequireAntiforgeryToken();

        group.MapGet("/status", StatusAsync)
            .AllowAnonymous();

        group.MapPost("/password/forgot", ForgotPasswordAsync)
            .AllowAnonymous()
            .RequireAntiforgeryToken()
            .RequireRateLimiting(SecurityServiceCollectionExtensions.PublicFormRateLimitPolicy);

        group.MapPost("/password/check", CheckResetTokenAsync)
            .AllowAnonymous()
            .RequireAntiforgeryToken()
            .RequireRateLimiting(SecurityServiceCollectionExtensions.PublicFormRateLimitPolicy);

        group.MapPost("/password/reset", ResetPasswordAsync)
            .AllowAnonymous()
            .RequireAntiforgeryToken()
            .RequireRateLimiting(SecurityServiceCollectionExtensions.PublicFormRateLimitPolicy);
    }

    private static async Task<Results<Ok<LoginResponse>, ValidationProblem, ProblemHttpResult>> LoginAsync(
        LoginRequest? request,
        HttpContext httpContext,
        LoginService loginService,
        SessionManager sessions,
        IOptions<SecurityOptions> security,
        IOptions<AuthenticationSettings> settings)
    {
        if (request is null)
        {
            return ApiResults.EmptyBody();
        }

        var errors = request.Validate();
        if (errors.Count > 0)
        {
            return ApiResults.Validation(errors);
        }

        // Re-login: the previous session of this browser is ended, not left behind.
        // (A successful login below replaces the cookie with a new session.)
        if (httpContext.User.Identity?.IsAuthenticated == true)
        {
            await sessions.RevokeCurrentAsync(httpContext).ConfigureAwait(false);
        }

        TwoFactorCookie.Delete(httpContext, security.Value);
        var returnUrl = LocalRedirect.IsLocalUrl(request.ReturnUrl) ? request.ReturnUrl : null;
        var result = await loginService
            .LoginAsync(request.Identifier!.Trim(), request.Password!, request.RememberMe, returnUrl)
            .ConfigureAwait(false);

        switch (result.Status)
        {
            case LoginStatus.Succeeded:
                var redirect = await Navigate(httpContext, result.User!.Id, result.SessionId!, isPlatformAdmin: false, returnUrl)
                    .ConfigureAwait(false);
                return TypedResults.Ok(new LoginResponse(LoginResponseStatus.SignedIn, UserSummary.From(result.User), redirect));

            case LoginStatus.TwoFactorRequired:
                TwoFactorCookie.Set(httpContext, security.Value, result.ChallengeToken!,
                    TimeSpan.FromMinutes(settings.Value.TwoFactorChallengeMinutes));
                return TypedResults.Ok(new LoginResponse(LoginResponseStatus.TwoFactorRequired, null, TwoFactorPage));

            case LoginStatus.TwoFactorSetupRequired:
                return ApiResults.Problem(StatusCodes.Status403Forbidden, "two_factor_setup_required",
                    "Yönetici hesabınız için doğrulama uygulaması henüz kurulmamış. Lütfen platform yöneticinizle iletişime geçin.");

            case LoginStatus.AccountInactive:
                return ApiResults.Problem(StatusCodes.Status403Forbidden, "account_inactive",
                    "Hesabınız aktif değil. Lütfen okul yöneticinizle iletişime geçin.");

            case LoginStatus.LockedOut:
                return LockedOut();

            default:
                // Same response for unknown user and wrong password (no account enumeration).
                return ApiResults.Problem(StatusCodes.Status401Unauthorized, "invalid_credentials",
                    "E-posta/kullanıcı adı veya şifre hatalı.");
        }
    }

    private static async Task<Results<Ok<LoginResponse>, ValidationProblem, ProblemHttpResult>> VerifyTwoFactorAsync(
        TwoFactorRequest? request,
        HttpContext httpContext,
        LoginService loginService,
        IOptions<SecurityOptions> security)
    {
        var code = request?.Code?.Trim();
        if (string.IsNullOrEmpty(code))
        {
            return ApiResults.Validation(new Dictionary<string, string[]> { ["code"] = ["Doğrulama kodunu girin."] });
        }

        if (code.Length > 32)
        {
            return ApiResults.Validation(new Dictionary<string, string[]> { ["code"] = ["Doğrulama kodu geçersiz."] });
        }

        var result = await loginService.VerifyTwoFactorAsync(TwoFactorCookie.Read(httpContext, security.Value), code)
            .ConfigureAwait(false);

        switch (result.Status)
        {
            case TwoFactorStatus.Succeeded:
                TwoFactorCookie.Delete(httpContext, security.Value);
                var redirect = await Navigate(httpContext, result.User!.Id, result.SessionId!, result.IsPlatformAdmin, result.ReturnUrl)
                    .ConfigureAwait(false);
                return TypedResults.Ok(new LoginResponse(LoginResponseStatus.SignedIn, UserSummary.From(result.User), redirect));

            case TwoFactorStatus.InvalidCode:
                return ApiResults.Problem(StatusCodes.Status400BadRequest, "invalid_code",
                    "Kod doğrulanamadı. Uygulamanızdaki güncel kodu girip tekrar deneyin.");

            case TwoFactorStatus.LockedOut:
                TwoFactorCookie.Delete(httpContext, security.Value);
                return LockedOut();

            case TwoFactorStatus.AccountInactive:
                TwoFactorCookie.Delete(httpContext, security.Value);
                return ApiResults.Problem(StatusCodes.Status403Forbidden, "account_inactive",
                    "Hesabınız aktif değil. Lütfen okul yöneticinizle iletişime geçin.");

            default:
                TwoFactorCookie.Delete(httpContext, security.Value);
                return ApiResults.Problem(StatusCodes.Status401Unauthorized, "challenge_expired",
                    "Doğrulama süresi doldu. Lütfen yeniden giriş yapın.");
        }
    }

    private static async Task<NoContent> LogoutAsync(
        HttpContext httpContext,
        SessionManager sessions,
        SignInManager<ApplicationUser> signInManager,
        ISecurityEventLog events,
        IOptions<SecurityOptions> security)
    {
        var session = httpContext.GetCurrentSession();

        // Deletes the server-side session (copies of the cookie become useless) and expires the cookie.
        await sessions.RevokeCurrentAsync(httpContext).ConfigureAwait(false);
        await signInManager.SignOutAsync().ConfigureAwait(false);
        TwoFactorCookie.Delete(httpContext, security.Value);

        if (session is not null)
        {
            await events.RecordAsync(SecurityEventTypes.Logout, session.UserId, session.ActiveOkulId).ConfigureAwait(false);
        }

        return TypedResults.NoContent();
    }

    private static async Task<Ok<AuthStatusResponse>> StatusAsync(
        HttpContext httpContext,
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        SessionManager sessions)
    {
        if (httpContext.User.Identity?.IsAuthenticated != true)
        {
            return TypedResults.Ok(new AuthStatusResponse(false, null));
        }

        // Always confirm against the database: the account may have been removed or deactivated.
        var user = await userManager.GetUserAsync(httpContext.User).ConfigureAwait(false);
        if (user is null || !user.IsActive)
        {
            await sessions.RevokeCurrentAsync(httpContext).ConfigureAwait(false);
            await signInManager.SignOutAsync().ConfigureAwait(false);
            return TypedResults.Ok(new AuthStatusResponse(false, null));
        }

        return TypedResults.Ok(new AuthStatusResponse(true, UserSummary.From(user)));
    }

    private static async Task<Results<Ok<ForgotPasswordResponse>, ValidationProblem>> ForgotPasswordAsync(
        ForgotPasswordRequest? request,
        PasswordResetService passwordReset)
    {
        if (request is null)
        {
            return ApiResults.EmptyBody();
        }

        var errors = request.Validate();
        if (errors.Count > 0)
        {
            return ApiResults.Validation(errors);
        }

        var identifier = request.Identifier!.Trim();
        await passwordReset.RequestAsync(identifier).ConfigureAwait(false);

        // Identical answer whether or not an account exists. The masked address is derived
        // only from what the user typed, never from the account.
        return TypedResults.Ok(new ForgotPasswordResponse(MaskEmail(identifier)));
    }

    private static async Task<Results<Ok, ProblemHttpResult>> CheckResetTokenAsync(
        TokenRequest? request,
        PasswordResetService passwordReset)
    {
        var state = await passwordReset.CheckAsync(request?.Token).ConfigureAwait(false);
        return state == PasswordTokenState.Valid ? TypedResults.Ok() : TokenProblem(state);
    }

    private static async Task<Results<Ok<RedirectResponse>, ValidationProblem, ProblemHttpResult>> ResetPasswordAsync(
        ResetPasswordRequest? request,
        PasswordResetService passwordReset)
    {
        if (request is null)
        {
            return ApiResults.EmptyBody();
        }

        var errors = request.Validate();
        if (errors.Count > 0)
        {
            return ApiResults.Validation(errors);
        }

        var outcome = await passwordReset.ResetAsync(request.Token, request.Password!).ConfigureAwait(false);
        if (outcome.Errors is { Count: > 0 })
        {
            return ApiResults.Validation(outcome.Errors.ToDictionary(e => e.Key, e => e.Value));
        }

        return outcome.Succeeded
            ? TypedResults.Ok(new RedirectResponse("/login?reset=1"))
            : TokenProblem(outcome.State);
    }

    private static ProblemHttpResult TokenProblem(PasswordTokenState state) => state switch
    {
        PasswordTokenState.Expired => ApiResults.Problem(StatusCodes.Status400BadRequest, "token_expired",
            "Bu bağlantının süresi dolmuş. Lütfen yeni bir sıfırlama bağlantısı isteyin."),
        PasswordTokenState.Used => ApiResults.Problem(StatusCodes.Status400BadRequest, "token_used",
            "Bu bağlantı daha önce kullanılmış. Gerekirse yeni bir sıfırlama bağlantısı isteyin."),
        _ => ApiResults.Problem(StatusCodes.Status400BadRequest, "token_invalid",
            "Bağlantı geçersiz. Lütfen e-postanızdaki bağlantıyı eksiksiz açın veya yeni bir bağlantı isteyin."),
    };

    internal static ProblemHttpResult LockedOut() =>
        ApiResults.Problem(StatusCodes.Status403Forbidden, "account_locked",
            "Çok sayıda hatalı deneme nedeniyle hesabınız geçici olarak kilitlendi. Lütfen daha sonra tekrar deneyin.");

    private static async Task<string> Navigate(
        HttpContext httpContext, Guid userId, string sessionId, bool isPlatformAdmin, string? returnUrl)
    {
        var navigator = httpContext.RequestServices.GetService<IPostLoginNavigator>();
        return navigator is null
            ? LocalRedirect.OrDefault(returnUrl, DefaultRedirect)
            : await navigator.ResolveAsync(userId, sessionId, isPlatformAdmin, returnUrl).ConfigureAwait(false);
    }

    /// <summary>"ayse@ornek.com" → "a***e@ornek.com"; null for user names.</summary>
    internal static string? MaskEmail(string identifier)
    {
        var at = identifier.IndexOf('@', StringComparison.Ordinal);
        if (at <= 0 || at == identifier.Length - 1)
        {
            return null;
        }

        var local = identifier[..at];
        var masked = local.Length <= 2 ? $"{local[0]}***" : $"{local[0]}***{local[^1]}";
        return masked + identifier[at..];
    }
}

/// <summary>Short-lived HttpOnly cookie carrying the pending two-factor challenge token.</summary>
internal static class TwoFactorCookie
{
    private const string BaseName = "SchoolPlatform.2fa";

    public static string Name(SecurityOptions security) => security.CookieName(BaseName);

    public static void Set(HttpContext httpContext, SecurityOptions security, string token, TimeSpan lifetime) =>
        httpContext.Response.Cookies.Append(Name(security), token, Options(httpContext, security, lifetime));

    public static void Delete(HttpContext httpContext, SecurityOptions security)
    {
        if (httpContext.Request.Cookies.ContainsKey(Name(security)))
        {
            httpContext.Response.Cookies.Delete(Name(security), Options(httpContext, security, null));
        }
    }

    public static string? Read(HttpContext httpContext, SecurityOptions security) =>
        httpContext.Request.Cookies.TryGetValue(Name(security), out var value) ? value : null;

    private static CookieOptions Options(HttpContext httpContext, SecurityOptions security, TimeSpan? lifetime) => new()
    {
        HttpOnly = true,
        Secure = security.RequireSecureCookies || httpContext.Request.IsHttps,
        SameSite = SameSiteMode.Strict,
        Path = "/",
        MaxAge = lifetime,
        IsEssential = true,
    };
}
