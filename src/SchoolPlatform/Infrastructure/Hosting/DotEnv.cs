using Microsoft.Extensions.Configuration.EnvironmentVariables;
using Microsoft.Extensions.Configuration.Memory;

namespace SchoolPlatform.Infrastructure.Hosting;

/// <summary>
/// Reads secrets from a git-ignored ".env" file (template: .env.example). Names are those of the environment
/// variables (Email__Smtp__Password); a real environment variable wins over the file.
/// </summary>
internal static class DotEnv
{
    private const string FileName = ".env";

    /// <summary>
    /// Development: next to the project, else the repository root. Elsewhere only the application folder.
    /// Never in the Testing environment: automated tests must not reach real services.
    /// </summary>
    public static void AddDotEnvFile(this ConfigurationManager configuration, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);
        if (environment.IsEnvironment("Testing"))
        {
            return;
        }

        var file = Path.Combine(environment.ContentRootPath, FileName);
        if (!File.Exists(file) && environment.IsDevelopment())
        {
            file = Path.GetFullPath(Path.Combine(environment.ContentRootPath, "..", "..", FileName));
        }

        if (!File.Exists(file))
        {
            return;
        }

        // Just below the environment variables without a prefix (the others only configure the host).
        IList<IConfigurationSource> sources = configuration.Sources;
        var index = sources.Count;
        for (var i = 0; i < sources.Count; i++)
        {
            if (sources[i] is EnvironmentVariablesConfigurationSource { Prefix: null or "" })
            {
                index = i;
            }
        }

        sources.Insert(index, new MemoryConfigurationSource { InitialData = Parse(File.ReadAllText(file)) });
    }

    /// <summary>
    /// NAME=value lines; "#" starts a comment only at the beginning of a line, because passwords may contain it.
    /// Names without a value are skipped, so an unfilled template line keeps the default.
    /// </summary>
    public static Dictionary<string, string?> Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            var separator = line.IndexOf('=', StringComparison.Ordinal);
            if (separator <= 0 || line[0] == '#')
            {
                continue;
            }

            var name = line[..separator].Trim();
            if (name.StartsWith("export ", StringComparison.Ordinal))
            {
                name = name["export ".Length..].TrimStart();
            }

            var value = line[(separator + 1)..].Trim();
            if (value.Length >= 2 && value[0] is ('"' or '\'') && value[^1] == value[0])
            {
                value = value[1..^1];
            }

            if (value.Length > 0)
            {
                values[name.Replace("__", ConfigurationPath.KeyDelimiter, StringComparison.Ordinal)] = value;
            }
        }

        return values;
    }
}
