using System.Globalization;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SchoolPlatform.Infrastructure.Email;
using SchoolPlatform.Modules.Schools.Domain;
using SchoolPlatform.Modules.Schools.Invitations;
using SchoolPlatform.Modules.Schools.Persistence;
using SchoolPlatform.SharedKernel.Identity;

using SchoolPlatform.SharedKernel.Validation;

namespace SchoolPlatform.Modules.Schools.Applications;

public sealed record SubmittedApplication(string Number, string Status, DateTimeOffset SubmittedAtUtc);

public sealed record OwnApplication(
    string Number, string SchoolName, string SchoolInitials, string Il, string Ilce, string Status, DateTimeOffset SubmittedAtUtc, DateTimeOffset StatusChangedAtUtc, string? Note);

internal sealed record SubmitOutcome(SubmittedApplication? Application, IReadOnlyDictionary<string, string[]>? Errors);

/// <summary>Public side of school applications: per-step validation and the final submission.</summary>
internal sealed partial class ApplicationService(
    SchoolsDbContext db,
    LocationCatalog locations,
    IEmailSender emailSender,
    ISecurityEventLog events,
    TimeProvider timeProvider,
    ILogger<ApplicationService> logger)
{
    public const string DuplicateCodeMessage = "Bu kurum koduyla devam eden bir başvuru ya da kayıtlı bir okul zaten var.";

    public async Task<Dictionary<string, string[]>> ValidateStepAsync(ApplicationForm form, int step)
    {
        ArgumentNullException.ThrowIfNull(form);
        var errors = ApplicationValidator.Validate(form, step, locations);
        if (!errors.ContainsKey("kurumKodu") && await IsKurumKoduTakenAsync(form.KurumKodu!.Trim()).ConfigureAwait(false))
        {
            errors["kurumKodu"] = [DuplicateCodeMessage];
        }

        return errors;
    }

    public async Task<SubmitOutcome> SubmitAsync(ApplicationForm form, Guid? submittedByUserId = null)
    {
        ArgumentNullException.ThrowIfNull(form);
        if (form.SubmissionKey is not Guid key || key == Guid.Empty)
        {
            return new SubmitOutcome(null, new Dictionary<string, string[]> { ["submissionKey"] = ["Sayfayı yenileyip tekrar deneyin."] });
        }

        // Idempotent: a repeated submit (double click, retry after a network error) returns the original application.
        var existing = await db.Applications.FirstOrDefaultAsync(a => a.SubmissionKey == key).ConfigureAwait(false);
        if (existing is not null)
        {
            return new SubmitOutcome(ToSubmitted(existing), null);
        }

        var errors = await ValidateStepAsync(form, ApplicationValidator.ReviewStep).ConfigureAwait(false);
        if (errors.Count > 0)
        {
            // The same submission may have been stored since the check above; its own code is then "taken".
            var stored = await db.Applications.FirstOrDefaultAsync(a => a.SubmissionKey == key).ConfigureAwait(false);
            return stored is not null ? new SubmitOutcome(ToSubmitted(stored), null) : new SubmitOutcome(null, errors);
        }

        var now = timeProvider.GetUtcNow();
        // Not composed (NEXT VALUE FOR is not allowed in sub-queries), hence ToList instead of Single.
        var sequence = (await db.Database
            .SqlQueryRaw<long>($"SELECT NEXT VALUE FOR [{SchoolsDbContext.Schema}].[{SchoolsDbContext.ApplicationNumberSequence}] AS [Value]")
            .ToListAsync().ConfigureAwait(false))[0];

        var application = new SchoolApplication
        {
            Number = string.Create(CultureInfo.InvariantCulture, $"BSV-{now.Year}-{sequence:D6}"),
            SchoolName = form.SchoolName!.Trim(),
            Level = ApplicationValidator.Levels[form.Level!],
            KurumKodu = form.KurumKodu!.Trim(),
            Il = form.Il!,
            Ilce = form.Ilce!,
            Address = form.Address!.Trim(),
            ContactFullName = form.ContactFullName!.Trim(),
            ContactTitle = form.ContactTitle!.Trim(),
            ContactEmail = form.ContactEmail!.Trim(),
            ContactPhone = ContactFormats.NormalizePhone(form.ContactPhone)!,
            SubmittedByUserId = submittedByUserId,
            KvkkAcceptedAtUtc = now,
            SubmissionKey = key,
            Status = ApplicationStatus.Received,
            SubmittedAtUtc = now,
            StatusChangedAtUtc = now,
        };
        application.History.Add(new SchoolApplicationStatusChange { ToStatus = ApplicationStatus.Received, ChangedAtUtc = now });
        db.Applications.Add(application);

        try
        {
            await db.SaveChangesAsync().ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            db.ChangeTracker.Clear();
            // Lost a race: either the same submission key (return it) or the institution code.
            var raced = await db.Applications.FirstOrDefaultAsync(a => a.SubmissionKey == key).ConfigureAwait(false);
            return raced is not null
                ? new SubmitOutcome(ToSubmitted(raced), null)
                : new SubmitOutcome(null, new Dictionary<string, string[]> { ["kurumKodu"] = [DuplicateCodeMessage] });
        }

        await events.RecordAsync(SecurityEventTypes.ApplicationSubmitted, null, details: application.Number).ConfigureAwait(false);
        await NotifyAsync(application.ContactEmail, $"Başvurunuz alındı ({application.Number})",
            $"""
            Merhaba {application.ContactFullName},

            {application.SchoolName} için Dersium başvurunuzu aldık.
            Başvuru numaranız: {application.Number}

            Başvurunuzu inceleyip sonucu bu adrese bildireceğiz.
            """).ConfigureAwait(false);

        return new SubmitOutcome(ToSubmitted(application), null);
    }

    public async Task<bool> IsKurumKoduTakenAsync(string kurumKodu) =>
        await db.Applications.AnyAsync(a => a.KurumKodu == kurumKodu && a.Status != ApplicationStatus.Rejected).ConfigureAwait(false)
        || await db.Schools.AnyAsync(s => s.KurumKodu == kurumKodu).ConfigureAwait(false);

    /// <summary>Best effort: a failed notification is logged and audited, never reported as sent.</summary>
    internal async Task<bool> NotifyAsync(string to, string subject, string body)
    {
        try
        {
            await emailSender.SendAsync(new EmailMessage(to, subject, body)).ConfigureAwait(false);
            return true;
        }
        catch (EmailDeliveryException ex)
        {
            LogNotificationFailed(logger, ex);
            await events.RecordAsync(SecurityEventTypes.EmailDeliveryFailed, null, details: subject).ConfigureAwait(false);
            return false;
        }
    }

    /// <summary>
    /// The user's own applications: sent while signed in, or addressed to the account's VERIFIED email
    /// (an unverified address proves nothing about who sent the application).
    /// </summary>
    public async Task<IReadOnlyList<OwnApplication>> ListForUserAsync(UserAccountInfo user)
    {
        ArgumentNullException.ThrowIfNull(user);
        var email = user.EmailConfirmed ? user.Email : null;
        var rows = await db.Applications.AsNoTracking()
            .Where(a => a.SubmittedByUserId == user.Id || (email != null && a.ContactEmail == email))
            .OrderByDescending(a => a.SubmittedAtUtc).Take(100).ToListAsync().ConfigureAwait(false);
        return rows.Select(a => new OwnApplication(
            a.Number, a.SchoolName, InvitationService.Initials(a.SchoolName), a.Il, a.Ilce, StatusKey(a.Status), a.SubmittedAtUtc, a.StatusChangedAtUtc,
            // The note is written for the applicant only when the application is rejected (it is in that email).
            a.Status == ApplicationStatus.Rejected ? a.DecisionNote : null)).ToList();
    }

    private static SubmittedApplication ToSubmitted(SchoolApplication application) =>
        new(application.Number, StatusKey(application.Status), application.SubmittedAtUtc);

    public static string StatusKey(ApplicationStatus status) => status switch
    {
        ApplicationStatus.Received => "received",
        ApplicationStatus.UnderReview => "under_review",
        ApplicationStatus.Approved => "approved",
        ApplicationStatus.Rejected => "rejected",
        _ => "active",
    };

    [LoggerMessage(EventId = 3100, Level = LogLevel.Error, Message = "Application notification email could not be delivered")]
    private static partial void LogNotificationFailed(ILogger logger, Exception exception);
}
