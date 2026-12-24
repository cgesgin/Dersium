using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SchoolPlatform.Infrastructure.Email;
using SchoolPlatform.Infrastructure.Persistence;
using SchoolPlatform.Modules.Authentication.Accounts;
using SchoolPlatform.Modules.Authentication.Domain;
using SchoolPlatform.Modules.Authentication.Persistence;
using SchoolPlatform.Modules.Authentication.TwoFactor;
using SchoolPlatform.Modules.Schools.Persistence;
using SchoolPlatform.Modules.Site.Persistence;

[assembly: AssemblyFixture(typeof(SchoolPlatform.Tests.Infrastructure.PlatformApiFactory))]

namespace SchoolPlatform.Tests.Infrastructure;

/// <summary>
/// Hosts the real application (environment "Testing" = production-like settings:
/// Secure + __Host- cookies, HTTPS) against a throw-away SQL Server database.
/// The database name is generated here (SchoolPlatform_Test_&lt;guid&gt;), migrated on start
/// and dropped on dispose; no other database is touched.
/// SQL Server: env var SCHOOLPLATFORM_TEST_SQLSERVER (connection string without database),
/// default ".\SQLEXPRESS" with Windows authentication.
/// Outgoing email is captured in memory (<see cref="Mail"/>).
/// </summary>
public sealed class PlatformApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string TestPassword = "Test-Password-123";
    public const string PublicBaseUrl = "https://dersium.test";
    public const string ContactEmail = "iletisim@dersium.test";
    public const string ContactInbox = "gelen-kutusu@dersium.test";
    private const string DatabasePrefix = "SchoolPlatform_Test_";

    private readonly string connectionString;
    private readonly bool realServer;

    public PlatformApiFactory()
        : this(realServer: false)
    {
    }

    /// <param name="realServer">
    /// True: listen on a free localhost port (Kestrel) so a real browser can open the pages
    /// (see <see cref="UiServer"/>). False: the in-memory test server.
    /// </param>
    internal PlatformApiFactory(bool realServer)
    {
        var server = Environment.GetEnvironmentVariable("SCHOOLPLATFORM_TEST_SQLSERVER")
                     ?? @"Server=.\SQLEXPRESS;Trusted_Connection=True;TrustServerCertificate=True";
        connectionString = new SqlConnectionStringBuilder(server)
        {
            InitialCatalog = DatabasePrefix + Guid.NewGuid().ToString("N"),
        }.ConnectionString;

        this.realServer = realServer;
        if (realServer)
        {
            UseKestrel(0);
        }
    }

    /// <summary>Base address of the real server (only when created with realServer: true).</summary>
    public Uri ServerAddress => realServer ? ClientOptions.BaseAddress : throw new InvalidOperationException("Not a real server.");

    /// <summary>The throw-away database, for a second process that works on the same data.</summary>
    internal string ConnectionString => connectionString;

    public CapturingEmailSender Mail { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting($"ConnectionStrings:{DatabaseOptions.ConnectionStringName}", connectionString);
        builder.UseSetting("Database:EnableRetryOnFailure", "false");
        builder.UseSetting("Logging:LogLevel:Default", "Warning");
        builder.UseSetting("Logging:LogLevel:SchoolPlatform", "Error");
        // All test requests share one client IP; the rate limiters are covered separately.
        builder.UseSetting("Authentication:LoginRateLimitPermits", "10000");
        builder.UseSetting("Security:PublicFormRateLimitPermits", "10000");
        builder.UseSetting("Authentication:PasswordResetCooldownSeconds", "0");
        builder.UseSetting("App:PublicBaseUrl", PublicBaseUrl);
        if (realServer)
        {
            // The browser tests talk to Kestrel over plain http://127.0.0.1, where Secure cookies
            // (and the antiforgery cookie with SecurePolicy=Always) cannot work. The in-memory
            // tests keep the production setting and verify the Secure/__Host- cookies.
            builder.UseSetting("Security:RequireSecureCookies", "false");
        }

        // Contact page details: the address is left empty on purpose (an empty value must not be shown).
        builder.UseSetting("Site:Contact:Email", ContactEmail);
        builder.UseSetting("Site:Contact:Phone", "0212 555 00 00");
        builder.UseSetting("Site:Contact:Hours", "09.00–18.00");
        builder.UseSetting("Site:Contact:InboxEmail", ContactInbox);
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IEmailSender>(Mail);
        });
    }

    public async ValueTask InitializeAsync()
    {
        if (realServer)
        {
            StartServer();
        }

        await using var scope = Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AuthDbContext>().Database.MigrateAsync();
        await scope.ServiceProvider.GetRequiredService<SchoolsDbContext>().Database.MigrateAsync();
        await scope.ServiceProvider.GetRequiredService<SiteDbContext>().Database.MigrateAsync();
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();

        await using var db = CreateAuthDbContext();
        if (db.Database.GetDbConnection().Database.StartsWith(DatabasePrefix, StringComparison.Ordinal))
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    /// <summary>Creates a user with a unique name/email. Returns its user name and email.</summary>
    public async Task<(string UserName, string Email)> CreateUserAsync(
        bool isActive = true, string? displayName = "Test Kullanıcı")
    {
        var user = await CreateUserWithIdAsync(isActive, displayName);
        return (user.UserName, user.Email);
    }

    public async Task<TestUser> CreateUserWithIdAsync(bool isActive = true, string? displayName = "Test Kullanıcı")
    {
        var suffix = Guid.NewGuid().ToString("N")[..12];
        var userName = $"user_{suffix}";
        var email = $"{userName}@example.test";

        await using var scope = Services.CreateAsyncScope();
        var admin = scope.ServiceProvider.GetRequiredService<UserAccountAdmin>();
        var result = await admin.CreateAsync(userName, email, TestPassword, displayName, isActive);
        Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(e => e.Description)));
        var user = await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByNameAsync(userName);
        return new TestUser(user!.Id, userName, email);
    }

    /// <summary>
    /// A platform administrator with a configured authenticator. Setup is confirmed with the code
    /// of the previous time step, so the current code is still unused for the first sign-in.
    /// </summary>
    public async Task<TestAdmin> CreatePlatformAdminAsync(bool withTwoFactor = true)
    {
        var user = await CreateUserWithIdAsync(displayName: "Platform Yöneticisi");
        await using var scope = Services.CreateAsyncScope();
        var admin = scope.ServiceProvider.GetRequiredService<UserAccountAdmin>();
        Assert.True(await admin.GrantPlatformAdminAsync(user.UserName));
        byte[]? secret = null;
        IReadOnlyList<string> recoveryCodes = [];
        if (withTwoFactor)
        {
            var setup = await admin.BeginTwoFactorSetupAsync(user.UserName);
            secret = Totp.FromBase32(setup!.Value.Setup.Base32Secret);
            var previous = Totp.Compute(secret, Totp.TimeStep(DateTimeOffset.UtcNow) - 1);
            recoveryCodes = (await admin.ConfirmTwoFactorSetupAsync(user.Id, previous))!;
        }

        return new TestAdmin(user, secret, recoveryCodes);
    }

    public async Task WithServicesAsync(Func<IServiceProvider, Task> action)
    {
        await using var scope = Services.CreateAsyncScope();
        await action(scope.ServiceProvider);
    }

    public async Task<T> WithServicesAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = Services.CreateAsyncScope();
        return await action(scope.ServiceProvider);
    }

    public TestBrowser CreateBrowser() => new(this);

    private AuthDbContext CreateAuthDbContext() =>
        new(new DbContextOptionsBuilder<AuthDbContext>()
            .UseSqlServer(connectionString, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", AuthDbContext.Schema))
            .Options);
}

public sealed record TestUser(Guid Id, string UserName, string Email);

public sealed record TestAdmin(TestUser User, byte[]? Secret, IReadOnlyList<string> RecoveryCodes)
{
    public string CurrentCode(int stepOffset = 0) =>
        Totp.Compute(Secret!, Totp.TimeStep(DateTimeOffset.UtcNow) + stepOffset);
}

/// <summary>Captures outgoing email; can be switched to fail like an unreachable mail server.</summary>
public sealed class CapturingEmailSender : IEmailSender
{
    private readonly List<EmailMessage> messages = [];
    private readonly HashSet<string> failing = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Delivery to this address fails (tests run in parallel, so failures are per address).</summary>
    public void FailFor(string address)
    {
        lock (failing)
        {
            failing.Add(address);
        }
    }

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        lock (failing)
        {
            if (failing.Contains(message.To))
            {
                throw new EmailDeliveryException("Simulated delivery failure.");
            }
        }

        lock (messages)
        {
            messages.Add(message);
        }

        return Task.CompletedTask;
    }

    public IReadOnlyList<EmailMessage> To(string address)
    {
        lock (messages)
        {
            return messages.Where(m => string.Equals(m.To, address, StringComparison.OrdinalIgnoreCase)).ToList();
        }
    }

    /// <summary>The token of the last link (…#t=TOKEN) emailed to <paramref name="address"/>.</summary>
    public string? LastToken(string address, string path)
    {
        var message = To(address).LastOrDefault(m => m.TextBody.Contains(PlatformApiFactory.PublicBaseUrl + path + "#t=", StringComparison.Ordinal));
        if (message is null)
        {
            return null;
        }

        var marker = PlatformApiFactory.PublicBaseUrl + path + "#t=";
        var start = message.TextBody.LastIndexOf(marker, StringComparison.Ordinal) + marker.Length;
        var end = start;
        while (end < message.TextBody.Length && !char.IsWhiteSpace(message.TextBody[end]))
        {
            end++;
        }

        return Uri.UnescapeDataString(message.TextBody[start..end]);
    }
}
