using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Net.Mail;
using System.Text;
using Microsoft.Extensions.Options;

namespace SchoolPlatform.Infrastructure.Email;

public sealed record EmailMessage(string To, string Subject, string TextBody);

/// <summary>Thrown when the configured provider could not deliver a message.</summary>
public sealed class EmailDeliveryException : Exception
{
    public EmailDeliveryException()
    {
    }

    public EmailDeliveryException(string message)
        : base(message)
    {
    }

    public EmailDeliveryException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Sends transactional email. Implementations throw <see cref="EmailDeliveryException"/> when
/// delivery fails, so callers never report a message as sent when it was not.
/// </summary>
public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default);
}

public enum EmailProvider
{
    /// <summary>No provider configured: every send fails (and is recorded as a delivery failure).</summary>
    None,

    /// <summary>SMTP server (credentials from user-secrets / environment variables, never from source control).</summary>
    Smtp,

    /// <summary>Development: writes each message as an .eml file into <see cref="EmailOptions.PickupDirectory"/>.</summary>
    PickupDirectory,
}

public sealed class EmailOptions
{
    public const string SectionName = "Email";

    public EmailProvider Provider { get; set; } = EmailProvider.None;

    /// <summary>Required (valid address) when a provider other than None is selected.</summary>
    public string FromAddress { get; set; } = string.Empty;

    [MaxLength(100)]
    public string FromName { get; set; } = "Dersium";

    public string PickupDirectory { get; set; } = string.Empty;

    public SmtpSettings Smtp { get; set; } = new();

    public sealed class SmtpSettings
    {
        public string Host { get; set; } = string.Empty;

        [Range(1, 65535)]
        public int Port { get; set; } = 587;

        public bool EnableSsl { get; set; } = true;

        public string UserName { get; set; } = string.Empty;

        public string Password { get; set; } = string.Empty;

        [Range(1, 300)]
        public int TimeoutSeconds { get; set; } = 30;
    }
}

/// <summary>
/// System.Net.Mail based sender (SMTP or pickup directory). No extra dependency is needed;
/// a provider SDK (or MailKit) can replace it behind <see cref="IEmailSender"/>.
/// </summary>
internal sealed class SystemNetEmailSender(IOptions<EmailOptions> options, IHostEnvironment environment) : IEmailSender
{
    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        var settings = options.Value;

        if (settings.Provider == EmailProvider.None || string.IsNullOrWhiteSpace(settings.FromAddress))
        {
            throw new EmailDeliveryException("No email provider is configured (Email:Provider / Email:FromAddress).");
        }

        using var mail = new MailMessage
        {
            From = new MailAddress(settings.FromAddress, settings.FromName, Encoding.UTF8),
            Subject = message.Subject,
            SubjectEncoding = Encoding.UTF8,
            Body = message.TextBody,
            BodyEncoding = Encoding.UTF8,
            IsBodyHtml = false,
        };
        mail.To.Add(new MailAddress(message.To));
        // SmtpClient adds none, and mail without one is more likely to be treated as spam.
        mail.Headers.Add("Message-ID", $"<{Guid.NewGuid():N}@{mail.From.Host}>");

        using var client = CreateClient(settings);
        try
        {
            await client.SendMailAsync(mail, cancellationToken).ConfigureAwait(false);
        }
        catch (SmtpException ex)
        {
            throw new EmailDeliveryException("SMTP delivery failed.", ex);
        }
        catch (IOException ex)
        {
            throw new EmailDeliveryException("Email pickup directory write failed.", ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new EmailDeliveryException("Email pickup directory is not writable.", ex);
        }
    }

    private SmtpClient CreateClient(EmailOptions settings)
    {
        if (settings.Provider == EmailProvider.PickupDirectory)
        {
            var directory = Path.GetFullPath(string.IsNullOrWhiteSpace(settings.PickupDirectory)
                ? Path.Combine(environment.ContentRootPath, "App_Data", "mail")
                : settings.PickupDirectory, environment.ContentRootPath);
            Directory.CreateDirectory(directory);
            return new SmtpClient
            {
                DeliveryMethod = SmtpDeliveryMethod.SpecifiedPickupDirectory,
                PickupDirectoryLocation = directory,
            };
        }

        if (string.IsNullOrWhiteSpace(settings.Smtp.Host))
        {
            throw new EmailDeliveryException("Email:Smtp:Host is not configured.");
        }

        var client = new SmtpClient(settings.Smtp.Host, settings.Smtp.Port)
        {
            EnableSsl = settings.Smtp.EnableSsl,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            Timeout = settings.Smtp.TimeoutSeconds * 1000,
        };

        if (!string.IsNullOrEmpty(settings.Smtp.UserName))
        {
            client.Credentials = new NetworkCredential(settings.Smtp.UserName, settings.Smtp.Password);
        }

        return client;
    }
}

public static class EmailServiceCollectionExtensions
{
    public static IServiceCollection AddPlatformEmail(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<EmailOptions>()
            .Bind(configuration.GetSection(EmailOptions.SectionName))
            .ValidateDataAnnotations()
            .Validate(o => o.Provider == EmailProvider.None || MailAddress.TryCreate(o.FromAddress, out _),
                "Email:FromAddress must be a valid address when Email:Provider is set.")
            .Validate(o => o.Provider != EmailProvider.Smtp || !string.IsNullOrWhiteSpace(o.Smtp.Host),
                "Email:Smtp:Host is required when Email:Provider is Smtp.")
            .Validate(o => o.Provider != EmailProvider.Smtp || o.Smtp.Port is not (465 or 2465),
                "Email:Smtp:Port 465 and 2465 (implicit TLS) are not supported; use the provider's STARTTLS port, usually 587.")
            .Validate(o => o.Provider != EmailProvider.Smtp || string.IsNullOrEmpty(o.Smtp.UserName) || !string.IsNullOrEmpty(o.Smtp.Password),
                "Email:Smtp:Password is required with Email:Smtp:UserName (for Resend: the API key).")
            .ValidateOnStart();
        services.AddSingleton<IEmailSender, SystemNetEmailSender>();
        return services;
    }
}
