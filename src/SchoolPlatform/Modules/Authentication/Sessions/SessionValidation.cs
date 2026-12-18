using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using SchoolPlatform.SharedKernel.Identity;

namespace SchoolPlatform.Modules.Authentication.Sessions;

/// <summary>
/// Cookie OnValidatePrincipal: server-side session check (exposing the validated session to the
/// rest of the request), then Identity's security stamp check.
/// </summary>
internal static class SessionValidation
{
    public static async Task ValidatePrincipalAsync(CookieValidatePrincipalContext context)
    {
        var sessions = context.HttpContext.RequestServices.GetRequiredService<SessionManager>();
        var sessionId = SessionManager.GetSessionId(context.Properties);
        var userIdValue = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);

        var session = Guid.TryParse(userIdValue, out var userId)
            ? await sessions.ValidateAsync(sessionId, userId).ConfigureAwait(false)
            : null;

        if (session is null)
        {
            context.HttpContext.SetCurrentSession(null);
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(context.Scheme.Name).ConfigureAwait(false);
            return;
        }

        context.HttpContext.SetCurrentSession(session);

        // Re-validates the security stamp periodically (account changes, revocations).
        await SecurityStampValidator.ValidatePrincipalAsync(context).ConfigureAwait(false);
        if (context.Principal is null)
        {
            context.HttpContext.SetCurrentSession(null);
        }
    }
}
