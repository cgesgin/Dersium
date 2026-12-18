using Microsoft.EntityFrameworkCore;
using SchoolPlatform.Modules.Schools.Domain;
using SchoolPlatform.Modules.Schools.Persistence;
using SchoolPlatform.SharedKernel.Identity;

namespace SchoolPlatform.Modules.Schools.Tenancy;

/// <summary>
/// Resolves the active school of the request from the validated server-side session and
/// re-verifies, on every request, that the membership is still active and the school is still
/// active. A revoked membership therefore loses access immediately (the session's active school
/// is cleared). Request data (headers, query, body) is never used as the tenant source.
/// </summary>
internal sealed class TenantResolutionMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, TenantContext tenant, SchoolsDbContext db, ISessionSchoolStore store)
    {
        var session = context.GetCurrentSession();
        if (session?.ActiveOkulId is Guid okulId)
        {
            tenant.Set(okulId);
            var stillMember = await db.Memberships
                .AnyAsync(m => m.UserId == session.UserId
                               && m.Status == MembershipStatus.Active
                               && db.Schools.Any(s => s.Id == m.OkulId && s.Status == SchoolStatus.Active))
                .ConfigureAwait(false);

            if (!stillMember)
            {
                tenant.Set(null);
                await store.SetActiveSchoolAsync(session.SessionId, null).ConfigureAwait(false);
                context.SetCurrentSession(session with { ActiveOkulId = null });
            }
        }

        await next(context).ConfigureAwait(false);
    }
}
