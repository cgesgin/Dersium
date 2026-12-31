using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SchoolPlatform.Infrastructure.Email;
using SchoolPlatform.Modules.Site.Domain;
using SchoolPlatform.Modules.Site.Persistence;
using SchoolPlatform.SharedKernel.Validation;

namespace SchoolPlatform.Modules.Site.Contact;

public sealed record ContactForm(
    string? FullName,
    string? Email,
    string? SchoolName,
    string? Phone,
    string? Topic,
    string? Message,
    bool KvkkAccepted,
    Guid? SubmissionKey);

public sealed record ContactReceived(DateTimeOffset SubmittedAtUtc);

internal enum ContactResult
{
    Received,
    Invalid,
    TooMany,
}

internal sealed record ContactOutcome(ContactResult Result, ContactReceived? Received = null, Dictionary<string, string[]>? Errors = null);

/// <summary>Validates and stores contact page messages; optionally forwards them to the configured inbox.</summary>
internal sealed partial class ContactService(
    SiteDbContext db,
    IEmailSender emailSender,
    IOptions<SiteOptions> options,
    TimeProvider timeProvider,
    ILogger<ContactService> logger)
{
    /// <summary>The same message from the same address within this window is not stored twice.</summary>
    public static readonly TimeSpan DuplicateWindow = TimeSpan.FromHours(24);

    public static Dictionary<string, string[]> Validate(ContactForm form)
    {
        ArgumentNullException.ThrowIfNull(form);
        var errors = new Dictionary<string, string[]>();

        Text(errors, "fullName", form.FullName, "Adınızı ve soyadınızı girin.", 2, ContactMessage.FullNameMaxLength, required: true);

        var email = form.Email?.Trim() ?? string.Empty;
        if (email.Length == 0)
        {
            errors["email"] = ["E-posta adresini girin."];
        }
        else if (!ContactFormats.IsEmail(email))
        {
            errors["email"] = ["Geçerli bir e-posta adresi girin."];
        }

        Text(errors, "schoolName", form.SchoolName, string.Empty, 0, ContactMessage.SchoolNameMaxLength, required: false);

        if (!string.IsNullOrWhiteSpace(form.Phone) && ContactFormats.NormalizePhone(form.Phone) is null)
        {
            errors["phone"] = ["Telefon numarasını 05XX XXX XX XX biçiminde girin."];
        }

        if (string.IsNullOrEmpty(form.Topic) || !ContactTopics.All.ContainsKey(form.Topic))
        {
            errors["topic"] = ["Bir konu seçin."];
        }

        Text(errors, "message", form.Message, "Mesajınızı yazın.", ContactMessage.MessageMinLength, ContactMessage.MessageMaxLength,
            required: true, multiline: true);

        if (!form.KvkkAccepted)
        {
            errors["kvkkAccepted"] = ["Devam etmek için KVKK Aydınlatma Metni’ni okuduğunuzu işaretleyin."];
        }

        if (form.SubmissionKey is not Guid key || key == Guid.Empty)
        {
            errors["submissionKey"] = ["Sayfayı yenileyip tekrar deneyin."];
        }

        return errors;
    }

    public async Task<ContactOutcome> SubmitAsync(ContactForm form, CancellationToken cancellationToken)
    {
        var errors = Validate(form);
        if (errors.Count > 0)
        {
            return new ContactOutcome(ContactResult.Invalid, Errors: errors);
        }

        var key = form.SubmissionKey!.Value;
        var existing = await db.ContactMessages.AsNoTracking()
            .FirstOrDefaultAsync(m => m.SubmissionKey == key, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
        {
            return Received(existing);
        }

        var now = timeProvider.GetUtcNow();
        var email = form.Email!.Trim();
        var message = form.Message!.Trim();
        var fingerprint = Fingerprint(email, message);

        // The same text from the same address (e.g. sent again from another tab): already stored.
        var duplicateSince = now - DuplicateWindow;
        var duplicate = await db.ContactMessages.AsNoTracking()
            .Where(m => m.Fingerprint == fingerprint && m.SubmittedAtUtc >= duplicateSince)
            .OrderByDescending(m => m.SubmittedAtUtc)
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (duplicate is not null)
        {
            return Received(duplicate);
        }

        var hourAgo = now.AddHours(-1);
        var recent = await db.ContactMessages
            .CountAsync(m => m.Email == email && m.SubmittedAtUtc >= hourAgo, cancellationToken).ConfigureAwait(false);
        if (recent >= Math.Max(1, options.Value.Contact.MaxMessagesPerEmailPerHour))
        {
            return new ContactOutcome(ContactResult.TooMany);
        }

        var entity = new ContactMessage
        {
            Id = Guid.CreateVersion7(now),
            SubmissionKey = key,
            FullName = form.FullName!.Trim(),
            Email = email,
            SchoolName = string.IsNullOrWhiteSpace(form.SchoolName) ? null : form.SchoolName.Trim(),
            Phone = string.IsNullOrWhiteSpace(form.Phone) ? null : ContactFormats.NormalizePhone(form.Phone),
            Topic = form.Topic!,
            Message = message,
            Fingerprint = fingerprint,
            KvkkAcceptedAtUtc = now,
            SubmittedAtUtc = now,
        };
        db.ContactMessages.Add(entity);

        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            // Lost a race against the same submission (double click): return the stored one.
            db.ChangeTracker.Clear();
            var raced = await db.ContactMessages.AsNoTracking()
                .FirstAsync(m => m.SubmissionKey == key, cancellationToken).ConfigureAwait(false);
            return Received(raced);
        }

        LogStored(logger, entity.Id);
        await ForwardAsync(entity).ConfigureAwait(false);
        return Received(entity);
    }

    private static ContactOutcome Received(ContactMessage message) =>
        new(ContactResult.Received, new ContactReceived(message.SubmittedAtUtc));

    /// <summary>Best effort: the message is already stored, a failed e-mail is only logged.</summary>
    private async Task ForwardAsync(ContactMessage message)
    {
        var inbox = options.Value.Contact.InboxEmail;
        if (string.IsNullOrWhiteSpace(inbox))
        {
            return;
        }

        var body = string.Create(CultureInfo.InvariantCulture, $"""
            Dersium iletişim formundan yeni bir mesaj geldi.

            Ad soyad: {message.FullName}
            E-posta: {message.Email}
            Okul: {message.SchoolName ?? "-"}
            Telefon: {message.Phone ?? "-"}
            Konu: {ContactTopics.All[message.Topic]}
            Tarih (UTC): {message.SubmittedAtUtc:yyyy-MM-dd HH:mm}

            {message.Message}
            """);

        try
        {
            await emailSender.SendAsync(new EmailMessage(inbox.Trim(), $"İletişim formu: {ContactTopics.All[message.Topic]}", body))
                .ConfigureAwait(false);
        }
        catch (EmailDeliveryException ex)
        {
            LogForwardFailed(logger, ex, message.Id);
        }
    }

    internal static string Fingerprint(string email, string message)
    {
        var normalized = email.ToUpperInvariant() + "\n" + string.Join(' ', message.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));
    }

    private static void Text(Dictionary<string, string[]> errors, string field, string? value, string requiredMessage,
        int min, int max, bool required, bool multiline = false)
    {
        var text = value?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            if (required)
            {
                errors[field] = [requiredMessage];
            }
        }
        else if (text.Length < min)
        {
            errors[field] = [$"En az {min} karakter girin."];
        }
        else if (text.Length > max)
        {
            errors[field] = [$"En fazla {max} karakter girebilirsiniz."];
        }
        else if (text.Any(c => char.IsControl(c) && !(multiline && c is '\n' or '\r' or '\t')))
        {
            errors[field] = ["Geçersiz karakter içeriyor."];
        }
    }

    [LoggerMessage(EventId = 4000, Level = LogLevel.Information, Message = "Contact message {MessageId} stored")]
    private static partial void LogStored(ILogger logger, Guid messageId);

    [LoggerMessage(EventId = 4001, Level = LogLevel.Error, Message = "Contact message {MessageId} could not be forwarded by e-mail")]
    private static partial void LogForwardFailed(ILogger logger, Exception exception, Guid messageId);
}
