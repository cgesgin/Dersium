using System.Text.Json;

namespace SchoolPlatform.Modules.Schools.Applications;

public sealed record Province(int Kod, string Ad, IReadOnlyList<string> Ilceler);

/// <summary>
/// Turkey's 81 provinces and 973 districts (reference data, embedded resource
/// Modules/Schools/Data/turkiye-il-ilce.json). Used to fill the address step and to validate it on the server.
/// </summary>
internal sealed class LocationCatalog
{
    private const string ResourceName = "SchoolPlatform.Data.turkiye-il-ilce.json";

    public LocationCatalog()
    {
        using var stream = typeof(LocationCatalog).Assembly.GetManifestResourceStream(ResourceName)
                           ?? throw new InvalidOperationException($"Embedded resource {ResourceName} not found.");
        Provinces = JsonSerializer.Deserialize<List<Province>>(stream, JsonSerializerOptions.Web)
                    ?? throw new InvalidOperationException("Province data is empty.");
        byName = Provinces.ToDictionary(p => p.Ad, StringComparer.Ordinal);
    }

    private readonly Dictionary<string, Province> byName;

    public IReadOnlyList<Province> Provinces { get; }

    public bool IsValid(string? il, string? ilce) =>
        il is not null && ilce is not null && byName.TryGetValue(il, out var province) && province.Ilceler.Contains(ilce, StringComparer.Ordinal);

    public bool IsProvince(string? il) => il is not null && byName.ContainsKey(il);
}
