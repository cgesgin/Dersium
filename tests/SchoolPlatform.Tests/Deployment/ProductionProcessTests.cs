using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using SchoolPlatform.Tests.Infrastructure;

namespace SchoolPlatform.Tests.Deployment;

/// <summary>Starts the built application as its own process in the Production environment.</summary>
public sealed class ProductionProcessTests(PlatformApiFactory factory) : IDisposable
{
    private readonly string keys = Directory.CreateTempSubdirectory("dersium-keys-").FullName;
    private readonly string site = Directory.CreateTempSubdirectory("dersium-site-").FullName;

    [Theory]
    [InlineData("Production")]
    [InlineData("Prod")] // a mistyped name must not switch the check off
    public async Task Unconfigured_server_does_not_start_and_says_why(string environment)
    {
        using var app = Start([], [], environment);
        await app.ExitAsync();

        Assert.Equal(1, app.ExitCode);
        Assert.Contains("ConnectionStrings:PlatformDatabase", app.Output, StringComparison.Ordinal);
        Assert.Contains("Security:DataProtectionKeysPath", app.Output, StringComparison.Ordinal);
        Assert.Contains("App:PublicBaseUrl", app.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Account_command_refuses_to_run_without_the_key_folder()
    {
        var settings = DeploymentSettings.Complete(string.Empty, factory.ConnectionString);
        using var app = Start(settings, ["users", "unlock", "--user", "yok"]);
        await app.ExitAsync();

        Assert.Equal(1, app.ExitCode);
        Assert.Contains("Security:DataProtectionKeysPath", app.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Session_survives_a_restart_behind_a_proxy()
    {
        var user = await factory.CreateUserWithIdAsync();
        var port = FreePort();
        var settings = DeploymentSettings.Complete(keys, factory.ConnectionString);
        settings["ReverseProxy:KnownProxies:0"] = "127.0.0.1";
        settings["urls"] = $"http://127.0.0.1:{port}";
        using var client = new HttpClient(new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false })
        {
            BaseAddress = new Uri($"http://127.0.0.1:{port}"),
        };
        client.DefaultRequestHeaders.Host = "dersium.test";
        client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");
        client.DefaultRequestHeaders.Add("X-Forwarded-For", "198.51.100.1");
        using var browser = new TestBrowser(client);

        var finished = FinishedSite();
        using (var first = Start(settings, [], contentRoot: finished))
        {
            await first.ReadyAsync(client);
            await browser.SignInAsync(user.UserName);
            Assert.True(browser.LastSetCookie(TestBrowser.AuthCookie)!.Secure);
            using var home = await browser.GetAsync("/hesap");
            Assert.Equal(HttpStatusCode.OK, home.StatusCode);
            Assert.True(home.Headers.Contains("Strict-Transport-Security"));
        }

        using var second = Start(settings, [], contentRoot: finished);
        await second.ReadyAsync(client);
        using var again = await browser.GetAsync("/hesap");
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);

        client.DefaultRequestHeaders.Host = "saldirgan.test";
        using var wrongHost = await browser.GetAsync("/login");
        Assert.Equal(HttpStatusCode.BadRequest, wrongHost.StatusCode);
    }

    [Fact]
    public async Task Test_email_command_sends_a_message()
    {
        using var smtp = new SmtpTestServer();
        var settings = DeploymentSettings.Complete(keys, string.Empty);
        settings["Email:Smtp:Host"] = "127.0.0.1";
        settings["Email:Smtp:Port"] = smtp.Port.ToString(CultureInfo.InvariantCulture);
        settings["Email:Smtp:EnableSsl"] = "false";
        using var app = Start(settings, ["email", "test", "--to", "alici@example.test"]);
        await app.ExitAsync();

        Assert.True(app.ExitCode == 0, app.Output);
        Assert.Contains("To: alici@example.test", await smtp.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Test_email_command_reports_a_failure()
    {
        using var smtp = new SmtpTestServer { RejectRecipient = true };
        var settings = DeploymentSettings.Complete(keys, string.Empty);
        settings["Email:Smtp:Host"] = "127.0.0.1";
        settings["Email:Smtp:Port"] = smtp.Port.ToString(CultureInfo.InvariantCulture);
        settings["Email:Smtp:EnableSsl"] = "false";
        using var app = Start(settings, ["email", "test", "--to", "alici@example.test"]);
        await app.ExitAsync();

        Assert.Equal(1, app.ExitCode);
        Assert.Contains("no such user", app.Output, StringComparison.Ordinal);
    }

    public void Dispose()
    {
        Directory.Delete(keys, recursive: true);
        Directory.Delete(site, recursive: true);
    }

    /// <summary>The application's files with the legal texts completed, as on a real server.</summary>
    private string FinishedSite()
    {
        var source = factory.Services.GetRequiredService<IWebHostEnvironment>().ContentRootPath;
        File.Copy(Path.Combine(source, "appsettings.json"), Path.Combine(site, "appsettings.json"));
        foreach (var file in Directory.EnumerateFiles(Path.Combine(source, "Pages"), "*.html", SearchOption.AllDirectories))
        {
            var target = Path.Combine(site, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllText(target, File.ReadAllText(file)
                .Replace("ds-fill", string.Empty, StringComparison.Ordinal)
                .Replace("data-draft", string.Empty, StringComparison.Ordinal));
        }

        return site;
    }

    private AppProcess Start(Dictionary<string, string?> settings, string[] arguments, string environment = "Production", string? contentRoot = null) =>
        new(contentRoot ?? factory.Services.GetRequiredService<IWebHostEnvironment>().ContentRootPath, settings, arguments, environment);

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private sealed class AppProcess : IDisposable
    {
        private readonly Process process;
        private readonly StringBuilder output = new();

        public AppProcess(string contentRoot, Dictionary<string, string?> settings, string[] arguments, string environment)
        {
            var start = new ProcessStartInfo("dotnet")
            {
                WorkingDirectory = contentRoot,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "SchoolPlatform.dll"));
            foreach (var argument in arguments)
            {
                start.ArgumentList.Add(argument);
            }

            start.Environment["ASPNETCORE_ENVIRONMENT"] = environment;
            foreach (var (key, value) in settings)
            {
                start.Environment[key == "urls" ? "ASPNETCORE_URLS" : key.Replace(":", "__", StringComparison.Ordinal)] = value;
            }

            process = Process.Start(start)!;
            process.OutputDataReceived += Collect;
            process.ErrorDataReceived += Collect;
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
        }

        public int ExitCode => process.ExitCode;

        public string Output
        {
            get
            {
                lock (output)
                {
                    return output.ToString();
                }
            }
        }

        public async Task ExitAsync()
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await process.WaitForExitAsync(limit.Token);
        }

        public async Task ReadyAsync(HttpClient client)
        {
            for (var i = 0; i < 120 && !process.HasExited; i++)
            {
                try
                {
                    using var response = await client.GetAsync("/health/ready", TestContext.Current.CancellationToken);
                    if (response.IsSuccessStatusCode)
                    {
                        return;
                    }
                }
                catch (HttpRequestException)
                {
                }

                await Task.Delay(500, TestContext.Current.CancellationToken);
            }

            Assert.Fail("The server did not become ready: " + Output);
        }

        public void Dispose()
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit();
            }

            process.Dispose();
        }

        private void Collect(object sender, DataReceivedEventArgs e)
        {
            lock (output)
            {
                output.AppendLine(e.Data);
            }
        }
    }
}
