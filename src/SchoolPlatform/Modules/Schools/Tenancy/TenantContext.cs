using SchoolPlatform.SharedKernel.Tenancy;

namespace SchoolPlatform.Modules.Schools.Tenancy;

/// <summary>
/// Per-request tenant state. Set only by <see cref="TenantResolutionMiddleware"/> (from the
/// validated session after re-checking membership) or by an explicit system scope.
/// </summary>
internal sealed class TenantContext : ITenantContext
{
    private readonly Stack<Guid?> scopes = new();

    public Guid? OkulId { get; private set; }

    public Guid RequiredOkulId => OkulId ?? throw new InvalidOperationException("No active school (tenant) for this operation.");

    internal void Set(Guid? okulId) => OkulId = okulId;

    public IDisposable BeginSystemScope(Guid okulId)
    {
        scopes.Push(OkulId);
        OkulId = okulId;
        return new Scope(this);
    }

    private void EndScope() => OkulId = scopes.Pop();

    private sealed class Scope(TenantContext owner) : IDisposable
    {
        private bool disposed;

        public void Dispose()
        {
            if (!disposed)
            {
                disposed = true;
                owner.EndScope();
            }
        }
    }
}

/// <summary>Thrown when code tries to read or write school data outside the active school.</summary>
public sealed class TenantViolationException : Exception
{
    public TenantViolationException()
    {
    }

    public TenantViolationException(string message)
        : base(message)
    {
    }

    public TenantViolationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
