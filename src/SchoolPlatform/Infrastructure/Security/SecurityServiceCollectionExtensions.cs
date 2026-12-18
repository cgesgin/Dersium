using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace SchoolPlatform.Infrastructure.Security;

public static class SecurityServiceCollectionExtensions
{
    /// <summary>
    /// Registers cross-cutting security services: Data Protection (cookie encryption keys),
    /// antiforgery (CSRF) and the rate limiter. Modules add their own rate-limit policies.
    /// </summary>
    public static IServiceCollection AddPlatformSecurity(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddOptions<SecurityOptions>()
            .Bind(configuration.GetSection(SecurityOptions.SectionName));

        var dataProtection = services.AddDataProtection().SetApplicationName("SchoolPlatform");
        var keysPath = configuration[$"{SecurityOptions.SectionName}:{nameof(SecurityOptions.DataProtectionKeysPath)}"];
        if (!string.IsNullOrWhiteSpace(keysPath))
        {
            dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));
        }

        services.AddAntiforgery();
        services.AddOptions<AntiforgeryOptions>()
            .Configure<IOptions<SecurityOptions>>((options, security) =>
            {
                options.HeaderName = CsrfProtection.HeaderName;
                options.Cookie.Name = security.Value.CookieName("SchoolPlatform.Csrf");
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Strict;
                options.Cookie.Path = "/";
                options.Cookie.SecurePolicy = security.Value.RequireSecureCookies
                    ? CookieSecurePolicy.Always
                    : CookieSecurePolicy.SameAsRequest;
                // X-Frame-Options is set globally by the security headers middleware.
                options.SuppressXFrameOptionsHeader = true;
            });

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = static (context, cancellationToken) =>
            {
                var response = context.HttpContext.Response;
                response.ContentType = "application/problem+json; charset=utf-8";
                var problem = new
                {
                    status = StatusCodes.Status429TooManyRequests,
                    title = "Too many requests.",
                    detail = "Çok fazla deneme yapıldı. Lütfen biraz bekleyip tekrar deneyin.",
                    code = "too_many_requests",
                };
                return new ValueTask(response.WriteAsync(
                    JsonSerializer.Serialize(problem, JsonSerializerOptions.Web), cancellationToken));
            };

            options.AddPolicy(PublicFormRateLimitPolicy, httpContext =>
            {
                var security = httpContext.RequestServices.GetRequiredService<IOptions<SecurityOptions>>().Value;
                return RateLimitPartition.GetFixedWindowLimiter(
                    httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = Math.Max(1, security.PublicFormRateLimitPermits),
                        Window = TimeSpan.FromSeconds(Math.Max(1, security.PublicFormRateLimitWindowSeconds)),
                        QueueLimit = 0,
                    });
            });
        });

        return services;
    }

    /// <summary>Per-IP limit for unauthenticated forms that send email or check secrets.</summary>
    public const string PublicFormRateLimitPolicy = "public-forms";
}
