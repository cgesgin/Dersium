namespace SchoolPlatform.SharedKernel.Modules;

/// <summary>
/// Contract every business module implements so the host can compose it
/// without knowing its internals. Each module lives in its own folder under
/// Modules/ (e.g. Modules/Students) and is registered explicitly in Program.cs.
/// </summary>
public interface IModule
{
    /// <summary>Unique, human-readable module name (used in logs and diagnostics).</summary>
    string Name { get; }

    /// <summary>Registers the module's services, options and persistence.</summary>
    void RegisterServices(IServiceCollection services, IConfiguration configuration);

    /// <summary>Maps the module's HTTP endpoints.</summary>
    void MapEndpoints(IEndpointRouteBuilder endpoints);
}
