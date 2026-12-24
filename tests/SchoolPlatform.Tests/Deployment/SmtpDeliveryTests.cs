using System.Diagnostics;
using System.Globalization;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Options;
using SchoolPlatform.Infrastructure.Email;

namespace SchoolPlatform.Tests.Deployment;

/// <summary>The real email sender against a real socket (the other tests capture mail in memory).</summary>
public sealed class SmtpDeliveryTests
{
    private static readonly EmailMessage Message = new("alici@example.test", "Şifre değişikliği", "Merhaba,\nşifreniz değişti. İyi günler.");

    [Fact]
    public async Task Message_is_delivered_with_turkish_text_intact()
    {
        using var server = new SmtpTestServer();

        await Sender(server).SendAsync(Message, TestContext.Current.CancellationToken);

        var raw = await server.Message;
        Assert.Contains("no-reply@dersium.test", raw, StringComparison.Ordinal);
        Assert.Contains("To: alici@example.test", raw, StringComparison.Ordinal);
        Assert.Contains("@dersium.test>", Assert.Single(raw.Split('\n'), l => l.StartsWith("Message-ID:", StringComparison.OrdinalIgnoreCase)), StringComparison.Ordinal);
        var body = raw.ReplaceLineEndings("\n").Split("\n\n", 2)[1];
        var text = Encoding.UTF8.GetString(Convert.FromBase64String(string.Concat(body.Where(c => !char.IsWhiteSpace(c)))));
        Assert.Contains("şifreniz değişti. İyi günler.", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Silent_server_fails_after_the_configured_time()
    {
        using var server = new SmtpTestServer { Silent = true };
        var watch = Stopwatch.StartNew();

        await Assert.ThrowsAsync<EmailDeliveryException>(() =>
            Sender(server, ("Email:Smtp:TimeoutSeconds", "1")).SendAsync(Message, TestContext.Current.CancellationToken)
                .WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken));

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"{watch.Elapsed}");
    }

    [Fact]
    public async Task Rejected_recipient_is_reported_as_a_failure()
    {
        using var server = new SmtpTestServer { RejectRecipient = true };
        await Assert.ThrowsAsync<EmailDeliveryException>(() => Sender(server).SendAsync(Message, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Untrusted_certificate_is_refused_and_reported_as_a_failure()
    {
        using var server = new SmtpTestServer { UntrustedTls = true };
        await Assert.ThrowsAsync<EmailDeliveryException>(() =>
            Sender(server, ("Email:Smtp:EnableSsl", "true")).SendAsync(Message, TestContext.Current.CancellationToken));
        Assert.False(server.Message.IsCompletedSuccessfully);
    }

    [Theory]
    [InlineData("Email:Smtp:Host", "")]
    [InlineData("Email:Smtp:Port", "465")] // implicit TLS: not supported by the client, it would only time out
    [InlineData("Email:Smtp:Port", "2465")]
    [InlineData("Email:Smtp:UserName", "resend")] // an account without its password
    [InlineData("Email:FromAddress", "adres-degil")]
    public void Unusable_smtp_settings_are_rejected(string key, string value)
    {
        using var server = new SmtpTestServer();
        Assert.Throws<OptionsValidationException>(() => Sender(server, (key, value)));
    }

    private static IEmailSender Sender(SmtpTestServer server, params (string Key, string Value)[] overrides)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Email:Provider"] = "Smtp",
            ["Email:FromAddress"] = "no-reply@dersium.test",
            ["Email:Smtp:Host"] = "127.0.0.1",
            ["Email:Smtp:Port"] = server.Port.ToString(CultureInfo.InvariantCulture),
            ["Email:Smtp:EnableSsl"] = "false",
        };
        foreach (var (key, value) in overrides)
        {
            settings[key] = value;
        }

        var services = new ServiceCollection();
        services.AddSingleton<IHostEnvironment>(new HostingEnvironment { ContentRootPath = Path.GetTempPath() });
        services.AddPlatformEmail(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        var provider = services.BuildServiceProvider();
        _ = provider.GetRequiredService<IOptions<EmailOptions>>().Value;
        return provider.GetRequiredService<IEmailSender>();
    }
}
