using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting.Internal;
using SchoolPlatform.Infrastructure.Hosting;

namespace SchoolPlatform.Tests.Deployment;

public sealed class DotEnvTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("dersium-env-").FullName;

    private string Project => Path.Combine(root, "src", "SchoolPlatform");

    [Fact]
    public void Lines_are_read_as_settings()
    {
        var values = DotEnv.Parse("""
            # comment
            Email__Smtp__Password=re_a#b=c
            export App__SupportUrl = https://destek.test

            QUOTED="with space "
            SINGLE='x'
            ConnectionStrings__PlatformDatabase=Server=db;Password=a"b;Encrypt=True
            EMPTY=
            not a setting
            """);

        Assert.Equal("re_a#b=c", values["Email:Smtp:Password"]);
        Assert.Equal("https://destek.test", values["App:SupportUrl"]);
        Assert.Equal("with space ", values["QUOTED"]);
        Assert.Equal("x", values["SINGLE"]);
        Assert.Equal("Server=db;Password=a\"b;Encrypt=True", values["ConnectionStrings:PlatformDatabase"]);
        // A line left empty in the template must not wipe the default.
        Assert.Equal(5, values.Count);
    }

    [Fact]
    public void Environment_variables_win_over_the_file_and_the_file_over_settings()
    {
        var name = "DotEnvTest" + Guid.NewGuid().ToString("N");
        Write(root, $"{name}__A=file\n{name}__B=file");
        Environment.SetEnvironmentVariable(name + "__A", "variable");
        try
        {
            var configuration = Load("Development", new() { [name + ":B"] = "settings" });
            Assert.Equal("variable", configuration[name + ":A"]);
            Assert.Equal("file", configuration[name + ":B"]);
        }
        finally
        {
            Environment.SetEnvironmentVariable(name + "__A", null);
        }
    }

    [Theory]
    [InlineData("Development", true, true)]
    [InlineData("Production", false, true)] // on a server only the file next to the application counts
    [InlineData("Testing", false, false)]   // automated tests must never pick up real keys
    public void File_is_read_only_where_it_belongs(string environment, bool fromRepository, bool fromApplication)
    {
        Write(root, "KEY=repository");
        Assert.Equal(fromRepository ? "repository" : null, Load(environment)["KEY"]);

        Write(Project, "KEY=application");
        Assert.Equal(fromApplication ? "application" : null, Load(environment)["KEY"]);
    }

    public void Dispose() => Directory.Delete(root, recursive: true);

    private static void Write(string folder, string text)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, ".env"), text);
    }

    private ConfigurationManager Load(string environment, Dictionary<string, string?>? settings = null)
    {
        Directory.CreateDirectory(Project);
        var configuration = new ConfigurationManager();
        configuration.AddInMemoryCollection(settings ?? []);
        configuration.AddEnvironmentVariables();
        configuration.AddDotEnvFile(new HostingEnvironment { EnvironmentName = environment, ContentRootPath = Project });
        return configuration;
    }
}
