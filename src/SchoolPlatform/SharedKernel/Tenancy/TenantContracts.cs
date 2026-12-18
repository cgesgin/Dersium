namespace SchoolPlatform.SharedKernel.Tenancy;

/// <summary>
/// Marks a school-owned (tenant) record. Every such record carries the owning school's id
/// in <see cref="OkulId"/>; it is assigned on the server from the trusted tenant context,
/// never from client input, and every ordinary query is filtered by it.
/// </summary>
public interface IOkulScoped
{
    Guid OkulId { get; set; }
}

/// <summary>
/// The active school of the current request. It is resolved on the server from the
/// authenticated session (the school the user selected) after re-validating the user's
/// membership; it is never taken from request data.
/// </summary>
public interface ITenantContext
{
    /// <summary>The active school, or null when no school is active (tenant queries then return nothing).</summary>
    Guid? OkulId { get; }

    /// <summary>The active school; throws when no school is active.</summary>
    Guid RequiredOkulId { get; }

    /// <summary>
    /// Temporarily switches to <paramref name="okulId"/> for a server-initiated operation
    /// (school provisioning, invitation acceptance). Callers must have authorised the
    /// operation themselves; the switch is reverted when the returned scope is disposed.
    /// </summary>
    IDisposable BeginSystemScope(Guid okulId);
}
