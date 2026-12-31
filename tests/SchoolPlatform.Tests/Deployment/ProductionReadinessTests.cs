using Microsoft.Extensions.Configuration;
using SchoolPlatform.Infrastructure.Hosting;

namespace SchoolPlatform.Tests.Deployment;

public sealed class ProductionReadinessTests : IDisposable
{
    private readonly string keys = Directory.CreateTempSubdirectory("dersium-keys-").FullName;

    [Fact]
    public void Complete_settings_are_accepted() => Assert.Empty(ProductionReadiness.FindProblems(Configuration()));

    [Theory]
    [InlineData("ConnectionStrings:PlatformDatabase", "")]
    [InlineData("AllowedHosts", "*")]
    [InlineData("AllowedHosts", "")]
    [InlineData("App:PublicBaseUrl", "")]
    [InlineData("App:PublicBaseUrl", "http://dersium.test")]
    [InlineData("Security:RequireSecureCookies", "false")]
    [InlineData("Authentication:RequirePlatformAdminTwoFactor", "false")]
    [InlineData("Security:DataProtectionKeysPath", "")]
    [InlineData("Security:DataProtectionKeysPath", "keys")] // relative: lost with the next deployment
    [InlineData("Email:Provider", "None")]
    [InlineData("Email:Provider", "PickupDirectory")]
    [InlineData("Email:Smtp:EnableSsl", "false")]
    public void Missing_or_unsafe_setting_is_named(string key, string value)
    {
        var problem = Assert.Single(ProductionReadiness.FindProblems(Configuration((key, value))));
        Assert.StartsWith(key, problem, StringComparison.Ordinal);
    }

    [Fact]
    public void Allowed_hosts_must_include_the_public_address()
    {
        var problem = Assert.Single(ProductionReadiness.FindProblems(Configuration(("AllowedHosts", "baska.test"))));
        Assert.StartsWith("AllowedHosts", problem, StringComparison.Ordinal);
        Assert.Empty(ProductionReadiness.FindProblems(Configuration(("AllowedHosts", "localhost;*.dersium.test;dersium.test"))));
    }

    [Fact]
    public void Values_are_never_repeated_in_the_message()
    {
        var problems = ProductionReadiness.FindProblems(Configuration(("App:PublicBaseUrl", "http://user:gizli@dersium.test")));
        Assert.DoesNotContain(problems, p => p.Contains("gizli", StringComparison.Ordinal));
    }

    [Fact]
    public void Account_commands_need_only_the_database_and_the_keys()
    {
        var empty = new ConfigurationBuilder().Build();
        Assert.Equal(
            ["ConnectionStrings:PlatformDatabase", "Security:DataProtectionKeysPath"],
            ProductionReadiness.FindCommandProblems(empty).Select(p => p.Split(' ')[0]));
    }

    [Theory]
    [InlineData("<mark class=\"ds-fill\">[Tarih]</mark>")]
    [InlineData("<span data-draft>Taslak</span>")]
    public void Unfinished_legal_page_is_named(string mark)
    {
        var legal = Directory.CreateDirectory(Path.Combine(keys, "Pages", "legal")).FullName;
        File.WriteAllText(Path.Combine(legal, "destek.html"), "<p>Tamam</p>");
        Assert.Empty(ProductionReadiness.FindUnfinishedPages(keys));

        File.WriteAllText(Path.Combine(legal, "kvkk.html"), mark);
        Assert.StartsWith("Pages/legal/kvkk.html", Assert.Single(ProductionReadiness.FindUnfinishedPages(keys)), StringComparison.Ordinal);
    }

    public void Dispose() => Directory.Delete(keys, recursive: true);

    private IConfiguration Configuration(params (string Key, string Value)[] overrides)
    {
        var settings = DeploymentSettings.Complete(keys, "Server=db;Database=Dersium");
        foreach (var (key, value) in overrides)
        {
            settings[key] = value;
        }

        return new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
    }
}

internal static class DeploymentSettings
{
    /// <summary>What a production server has to be given.</summary>
    public static Dictionary<string, string?> Complete(string keysPath, string connectionString) => new()
    {
        ["ConnectionStrings:PlatformDatabase"] = connectionString,
        ["AllowedHosts"] = "dersium.test",
        ["App:PublicBaseUrl"] = "https://dersium.test",
        ["Security:RequireSecureCookies"] = "true",
        ["Security:DataProtectionKeysPath"] = keysPath,
        ["Email:Provider"] = "Smtp",
        ["Email:FromAddress"] = "no-reply@dersium.test",
        ["Email:Smtp:Host"] = "smtp.dersium.test",
        ["Email:Smtp:Password"] = "test-only",
        ["Email:Smtp:EnableSsl"] = "true",
    };
}
