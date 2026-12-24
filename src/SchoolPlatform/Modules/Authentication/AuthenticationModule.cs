using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using SchoolPlatform.Infrastructure.Persistence;
using SchoolPlatform.Infrastructure.Security;
using SchoolPlatform.Modules.Authentication.Accounts;
using SchoolPlatform.Modules.Authentication.Domain;
using SchoolPlatform.Modules.Authentication.Endpoints;
using SchoolPlatform.Modules.Authentication.Login;
using SchoolPlatform.Modules.Authentication.Passwords;
using SchoolPlatform.Modules.Authentication.Persistence;
using SchoolPlatform.Modules.Authentication.Security;
using SchoolPlatform.Modules.Authentication.Sessions;
using SchoolPlatform.Modules.Authentication.TwoFactor;
using SchoolPlatform.SharedKernel.Identity;
using SchoolPlatform.SharedKernel.Modules;

namespace SchoolPlatform.Modules.Authentication;

/// <summary>
/// Authentication: ASP.NET Core Identity user store (schema "auth"), encrypted cookie sign-in
/// backed by revocable server-side session records (which also hold the active school),
/// platform roles, TOTP two-factor authentication (optional; mandatory for platform administrators), password
/// reset / activation links and the security audit trail.
/// School memberships, school roles and permissions live in the Schools module.
/// </summary>
public sealed class AuthenticationModule : IModule
{
    public const string AuthCookieBaseName = "SchoolPlatform.Auth";

    public string Name => "Authentication";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AuthenticationSettings>()
            .Bind(configuration.GetSection(AuthenticationSettings.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);
        services.AddSqlServerDbContext<AuthDbContext>(configuration, AuthDbContext.Schema);

        services.AddAuthentication(IdentityConstants.ApplicationScheme)
            .AddIdentityCookies();
        services.AddAuthorization();

        services.AddIdentityCore<ApplicationUser>()
            .AddEntityFrameworkStores<AuthDbContext>()
            .AddSignInManager()
            .AddErrorDescriber<TurkishIdentityErrorDescriber>()
            .AddPasswordValidator<LetterRequiredPasswordValidator>()
            .AddUserValidator<UserNameRulesValidator>();
        services.TryAddScoped<ISecurityStampValidator, SecurityStampValidator<ApplicationUser>>();

        services.AddOptions<IdentityOptions>()
            .Configure<IOptions<AuthenticationSettings>>((options, settings) =>
            {
                options.User.RequireUniqueEmail = true;
                // No '@' in usernames: an identifier containing '@' is always treated as an email.
                options.User.AllowedUserNameCharacters =
                    "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789._-";

                // "En az 8 karakter; harf ve rakam içermeli." (letter: LetterRequiredPasswordValidator)
                options.Password.RequiredLength = PasswordRules.MinLength;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;

                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = settings.Value.MaxFailedAccessAttempts;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(settings.Value.LockoutMinutes);

                // Accounts are created by invitation / approval links that already prove the address.
                options.SignIn.RequireConfirmedEmail = false;
                options.SignIn.RequireConfirmedAccount = false;
            });

        services.AddOptions<SecurityStampValidatorOptions>()
            .Configure<IOptions<AuthenticationSettings>>((options, settings) =>
                options.ValidationInterval = TimeSpan.FromMinutes(settings.Value.SecurityStampValidationMinutes));

        services.AddOptions<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme)
            .Configure<IOptions<AuthenticationSettings>, IOptions<SecurityOptions>>(
                (options, settings, security) =>
                {
                    options.Cookie.Name = security.Value.CookieName(AuthCookieBaseName);
                    options.Cookie.HttpOnly = true;
                    options.Cookie.SameSite = SameSiteMode.Lax;
                    options.Cookie.Path = "/";
                    options.Cookie.SecurePolicy = security.Value.RequireSecureCookies
                        ? CookieSecurePolicy.Always
                        : CookieSecurePolicy.SameAsRequest;

                    options.ExpireTimeSpan = TimeSpan.FromHours(settings.Value.SessionHours);
                    options.SlidingExpiration = true;

                    // Every request: server-side session must still exist, then security stamp check.
                    options.Events.OnValidatePrincipal = SessionValidation.ValidatePrincipalAsync;

                    options.LoginPath = "/login";
                    options.AccessDeniedPath = "/login";
                    options.ReturnUrlParameter = "returnUrl";

                    // APIs get status codes instead of HTML redirects.
                    options.Events.OnRedirectToLogin = context => RedirectOrStatus(context, StatusCodes.Status401Unauthorized);
                    options.Events.OnRedirectToAccessDenied = context => RedirectOrStatus(context, StatusCodes.Status403Forbidden);
                });

        services.Configure<RateLimiterOptions>(options =>
            options.AddPolicy(AuthEndpoints.LoginRateLimitPolicy, httpContext =>
            {
                var settings = httpContext.RequestServices.GetRequiredService<IOptions<AuthenticationSettings>>().Value;
                return RateLimitPartition.GetFixedWindowLimiter(
                    httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = settings.LoginRateLimitPermits,
                        Window = TimeSpan.FromSeconds(settings.LoginRateLimitWindowSeconds),
                        QueueLimit = 0,
                    });
            }));

        services.AddHttpContextAccessor();
        services.AddTransactionParticipant<AuthDbContext>();
        services.AddScoped<SessionManager>();
        services.AddScoped<ISessionSchoolStore>(sp => sp.GetRequiredService<SessionManager>());
        services.AddScoped<SecurityEventLog>();
        services.AddScoped<ISecurityEventLog>(sp => sp.GetRequiredService<SecurityEventLog>());
        services.AddScoped<PlatformRoleService>();
        services.AddScoped<IPlatformRoleService>(sp => sp.GetRequiredService<PlatformRoleService>());
        services.AddScoped<TwoFactorService>();
        services.AddScoped<LoginService>();
        services.AddScoped<PasswordResetService>();
        services.AddScoped<UserAccountService>();
        services.AddScoped<IUserAccountService>(sp => sp.GetRequiredService<UserAccountService>());
        services.AddScoped<UserAccountAdmin>();
        services.AddScoped<AccountPortalService>();
        services.AddHostedService<ExpiredSessionCleanupService>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        AuthEndpoints.Map(endpoints);
        AccountEndpoints.Map(endpoints);
        PageEndpoints.Map(endpoints);
        AccountPageEndpoints.Map(endpoints);
    }

    private static Task RedirectOrStatus(RedirectContext<CookieAuthenticationOptions> context, int statusCode)
    {
        if (context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
        {
            context.Response.StatusCode = statusCode;
        }
        else
        {
            context.Response.Redirect(context.RedirectUri);
        }

        return Task.CompletedTask;
    }
}
