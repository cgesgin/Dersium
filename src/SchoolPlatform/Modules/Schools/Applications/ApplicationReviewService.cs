using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SchoolPlatform.Infrastructure.Persistence;
using SchoolPlatform.Infrastructure.Web;
using SchoolPlatform.Modules.Schools.Domain;
using SchoolPlatform.Modules.Schools.Persistence;
using SchoolPlatform.SharedKernel.Identity;
using SchoolPlatform.SharedKernel.Tenancy;

namespace SchoolPlatform.Modules.Schools.Applications;

public sealed record ApplicationListItem(
    Guid Id, string Number, string SchoolName, string KurumKodu, string Il, string Ilce, string Status, DateTimeOffset SubmittedAtUtc);

public sealed record ApplicationHistoryItem(string? FromStatus, string ToStatus, DateTimeOffset ChangedAtUtc, string? ChangedBy, string? Note);

public sealed record ApplicationDetail(
    Guid Id,
    string Number,
    string Status,
    string SchoolName,
    string Level,
    string KurumKodu,
    string Il,
    string Ilce,
    string Address,
    string ContactFullName,
    string ContactTitle,
    string ContactEmail,
    string ContactPhone,
    DateTimeOffset SubmittedAtUtc,
    string? DecisionNote,
    IReadOnlyList<ApplicationHistoryItem> History);

public enum ReviewError
{
    None,
    NotFound,
    InvalidState,
    Conflict,
    DuplicateSchool,
}

public sealed record ReviewOutcome(ReviewError Error, ApplicationDetail? Application = null, bool? NotificationSent = null)
{
    public bool Succeeded => Error == ReviewError.None;
}

/// <summary>
/// Platform administrators' side of school applications:
/// Received → UnderReview → Approved → (provisioning) → Active, or Received/UnderReview → Rejected.
/// Every transition is persisted with history (time + responsible administrator) and audited.
/// The school only becomes Active after provisioning has fully succeeded in one transaction.
/// </summary>
internal sealed class ApplicationReviewService(
    SchoolsDbContext db,
    PlatformTransaction transaction,
    ITenantContext tenant,
    IUserAccountService accounts,
    ApplicationService applications,
    PublicLinkBuilder links,
    ISecurityEventLog events,
    TimeProvider timeProvider)
{
    public async Task<IReadOnlyList<ApplicationListItem>> ListAsync(string? status)
    {
        var query = db.Applications.AsNoTracking();
        if (TryParseStatus(status, out var filter))
        {
            query = query.Where(a => a.Status == filter);
        }

        var rows = await query.OrderByDescending(a => a.SubmittedAtUtc).Take(500).ToListAsync().ConfigureAwait(false);
        return rows.Select(a => new ApplicationListItem(a.Id, a.Number, a.SchoolName, a.KurumKodu, a.Il, a.Ilce,
            ApplicationService.StatusKey(a.Status), a.SubmittedAtUtc)).ToList();
    }

    public async Task<ApplicationDetail?> GetAsync(Guid id)
    {
        var application = await db.Applications.AsNoTracking().Include(a => a.History)
            .FirstOrDefaultAsync(a => a.Id == id).ConfigureAwait(false);
        if (application is null)
        {
            return null;
        }

        var names = new Dictionary<Guid, string>();
        foreach (var userId in application.History.Where(h => h.ChangedByUserId is not null).Select(h => h.ChangedByUserId!.Value).Distinct())
        {
            var user = await accounts.FindByIdAsync(userId).ConfigureAwait(false);
            names[userId] = user?.DisplayName ?? user?.UserName ?? "—";
        }

        return ToDetail(application, names);
    }

    public Task<ReviewOutcome> StartReviewAsync(Guid id, Guid adminId) =>
        TransitionAsync(id, adminId, null, ApplicationStatus.UnderReview, [ApplicationStatus.Received]);

    public async Task<ReviewOutcome> RejectAsync(Guid id, Guid adminId, string? note)
    {
        var outcome = await TransitionAsync(id, adminId, note, ApplicationStatus.Rejected,
            [ApplicationStatus.Received, ApplicationStatus.UnderReview]).ConfigureAwait(false);
        if (!outcome.Succeeded)
        {
            return outcome;
        }

        var a = outcome.Application!;
        var sent = await applications.NotifyAsync(a.ContactEmail, $"Başvurunuz hakkında ({a.Number})",
            $"""
            Merhaba {a.ContactFullName},

            {a.SchoolName} için yaptığınız {a.Number} numaralı Dersium başvurusu onaylanmadı.
            {(string.IsNullOrWhiteSpace(note) ? string.Empty : "Açıklama: " + note.Trim())}

            Sorularınız için destek ekibimizle iletişime geçebilirsiniz.
            """).ConfigureAwait(false);
        return outcome with { NotificationSent = sent };
    }

    /// <summary>Approves (persisted first) and then provisions the school.</summary>
    public async Task<ReviewOutcome> ApproveAsync(Guid id, Guid adminId, string? note)
    {
        var approved = await TransitionAsync(id, adminId, note, ApplicationStatus.Approved,
            [ApplicationStatus.Received, ApplicationStatus.UnderReview]).ConfigureAwait(false);
        return approved.Succeeded ? await ProvisionAsync(id, adminId).ConfigureAwait(false) : approved;
    }

    /// <summary>
    /// Creates the school, its settings and default roles, the authorized person's account (only if no
    /// account exists for that email) and the owner membership, and marks the application Active —
    /// all in one transaction. Can be retried for an Approved application if it failed before.
    /// </summary>
    public async Task<ReviewOutcome> ProvisionAsync(Guid id, Guid adminId)
    {
        ProvisionResult result;
        try
        {
            result = await transaction.ExecuteAsync(() => ProvisionCoreAsync(id, adminId)).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new ReviewOutcome(ReviewError.Conflict);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            return new ReviewOutcome(ReviewError.DuplicateSchool);
        }

        if (result.Error != ReviewError.None)
        {
            return new ReviewOutcome(result.Error);
        }

        await events.RecordAsync(SecurityEventTypes.SchoolProvisioned, adminId, result.SchoolId, result.Number).ConfigureAwait(false);
        var detail = await GetAsync(id).ConfigureAwait(false);
        var sent = await SendWelcomeAsync(detail!, result).ConfigureAwait(false);
        return new ReviewOutcome(ReviewError.None, detail, sent);
    }

    private sealed record ProvisionResult(ReviewError Error, Guid SchoolId = default, string? Number = null, Guid OwnerUserId = default, bool AccountCreated = false);

    private async Task<ProvisionResult> ProvisionCoreAsync(Guid id, Guid adminId)
    {
        var application = await db.Applications.FirstOrDefaultAsync(a => a.Id == id).ConfigureAwait(false);
        if (application is null)
        {
            return new ProvisionResult(ReviewError.NotFound);
        }

        if (application.Status != ApplicationStatus.Approved)
        {
            return new ProvisionResult(ReviewError.InvalidState);
        }

        if (await db.Schools.AnyAsync(s => s.KurumKodu == application.KurumKodu).ConfigureAwait(false))
        {
            return new ProvisionResult(ReviewError.DuplicateSchool);
        }

        var now = timeProvider.GetUtcNow();

        // 1) The authorized person's global account: reuse an existing account, never create a duplicate.
        var existing = await accounts.FindByEmailAsync(application.ContactEmail).ConfigureAwait(false);
        Guid ownerId;
        var created = false;
        if (existing is not null)
        {
            ownerId = existing.Id;
        }
        else
        {
            var userName = await accounts.SuggestUserNameAsync(application.ContactEmail).ConfigureAwait(false);
            var account = await accounts.CreateAsync(new NewUserAccount(application.ContactEmail, userName, application.ContactFullName, null))
                .ConfigureAwait(false);
            if (!account.Succeeded)
            {
                throw new InvalidOperationException("Owner account could not be created: " + string.Join("; ", account.Errors.SelectMany(e => e.Value)));
            }

            ownerId = account.UserId!.Value;
            created = true;
        }

        // 2) The school (tenant) and its school-owned records, written inside a system scope for that school only.
        var school = new School
        {
            Id = Guid.NewGuid(),
            Name = application.SchoolName,
            Level = application.Level,
            KurumKodu = application.KurumKodu,
            Il = application.Il,
            Ilce = application.Ilce,
            Address = application.Address,
            Status = SchoolStatus.Active,
            CreatedAtUtc = now,
            ApplicationId = application.Id,
        };
        db.Schools.Add(school);

        using (tenant.BeginSystemScope(school.Id))
        {
            db.Settings.Add(new SchoolSettings { TimeZoneId = "Europe/Istanbul", Locale = "tr-TR", CreatedAtUtc = now });

            SchoolRole? ownerRole = null;
            foreach (var (template, name, isOwner, permissions) in SchoolPermissions.DefaultRoles)
            {
                var role = new SchoolRole { Id = Guid.NewGuid(), Name = name, IsOwnerRole = isOwner, Template = template, CreatedAtUtc = now };
                role.Permissions.AddRange(permissions.Select(p => new RolePermissionGrant { PermissionKey = p }));
                db.Roles.Add(role);
                ownerRole = isOwner ? role : ownerRole;
            }

            var membership = new SchoolMembership
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                Status = MembershipStatus.Active,
                JoinedAtUtc = now,
                StatusChangedAtUtc = now,
            };
            membership.Roles.Add(new MembershipRole { RoleId = ownerRole!.Id });
            db.Memberships.Add(membership);

            // 3) Application → Active (row version guards against a concurrent second provisioning).
            application.Status = ApplicationStatus.Active;
            application.StatusChangedAtUtc = now;
            application.SchoolId = school.Id;
            db.ApplicationStatusChanges.Add(new SchoolApplicationStatusChange
            {
                ApplicationId = application.Id,
                FromStatus = ApplicationStatus.Approved,
                ToStatus = ApplicationStatus.Active,
                ChangedAtUtc = now,
                ChangedByUserId = adminId,
                Note = created ? "Okul açıldı; yetkili kişi için hesap oluşturuldu." : "Okul açıldı; yetkili kişinin mevcut hesabına üyelik eklendi.",
            });

            await db.SaveChangesAsync().ConfigureAwait(false);
        }

        await events.RecordAsync(SecurityEventTypes.MembershipChanged, ownerId, school.Id, "owner membership created").ConfigureAwait(false);
        return new ProvisionResult(ReviewError.None, school.Id, application.Number, ownerId, created);
    }

    /// <summary>
    /// New owner account: an activation link (set your password). Existing account: a notice that
    /// the school is now on their account. Failures are audited and reported, never claimed as sent.
    /// </summary>
    private async Task<bool> SendWelcomeAsync(ApplicationDetail application, ProvisionResult result)
    {
        string body;
        if (result.AccountCreated)
        {
            var token = await accounts.CreateActivationTokenAsync(result.OwnerUserId).ConfigureAwait(false);
            var user = await accounts.FindByIdAsync(result.OwnerUserId).ConfigureAwait(false);
            body = $"""
                Merhaba {application.ContactFullName},

                {application.SchoolName} için yaptığınız {application.Number} numaralı başvuru onaylandı ve okulunuz Dersium’da açıldı.
                Ana yönetici hesabınız oluşturuldu. Kullanıcı adınız: {user?.UserName}

                Şifrenizi belirlemek için aşağıdaki bağlantıyı açın (bağlantı tek kullanımlıktır ve süresi sınırlıdır):
                {links.Build("/reset-password", token)}
                """;
        }
        else
        {
            body = $"""
                Merhaba {application.ContactFullName},

                {application.SchoolName} için yaptığınız {application.Number} numaralı başvuru onaylandı ve okulunuz Dersium’da açıldı.
                Okulunuz mevcut Dersium hesabınıza ana yönetici olarak eklendi. Mevcut şifrenizle giriş yapabilirsiniz:
                {links.Build("/login")}
                """;
        }

        return await applications.NotifyAsync(application.ContactEmail, $"Başvurunuz onaylandı ({application.Number})", body).ConfigureAwait(false);
    }

    private async Task<ReviewOutcome> TransitionAsync(Guid id, Guid adminId, string? note, ApplicationStatus to, ApplicationStatus[] allowedFrom)
    {
        var application = await db.Applications.FirstOrDefaultAsync(a => a.Id == id).ConfigureAwait(false);
        if (application is null)
        {
            return new ReviewOutcome(ReviewError.NotFound);
        }

        if (!allowedFrom.Contains(application.Status))
        {
            return new ReviewOutcome(ReviewError.InvalidState);
        }

        var now = timeProvider.GetUtcNow();
        var trimmed = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        db.ApplicationStatusChanges.Add(new SchoolApplicationStatusChange
        {
            ApplicationId = application.Id,
            FromStatus = application.Status,
            ToStatus = to,
            ChangedAtUtc = now,
            ChangedByUserId = adminId,
            Note = trimmed,
        });
        application.Status = to;
        application.StatusChangedAtUtc = now;
        if (to is ApplicationStatus.Approved or ApplicationStatus.Rejected)
        {
            application.DecisionNote = trimmed;
        }

        try
        {
            await db.SaveChangesAsync().ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return new ReviewOutcome(ReviewError.Conflict);
        }

        await events.RecordAsync(SecurityEventTypes.ApplicationStatusChanged, adminId, details: $"{application.Number}: {ApplicationService.StatusKey(to)}")
            .ConfigureAwait(false);
        return new ReviewOutcome(ReviewError.None, await GetAsync(id).ConfigureAwait(false));
    }

    private static ApplicationDetail ToDetail(SchoolApplication a, Dictionary<Guid, string> names) => new(
        a.Id,
        a.Number,
        ApplicationService.StatusKey(a.Status),
        a.SchoolName,
        ApplicationValidator.LevelLabel(a.Level),
        a.KurumKodu,
        a.Il,
        a.Ilce,
        a.Address,
        a.ContactFullName,
        a.ContactTitle,
        a.ContactEmail,
        a.ContactPhone,
        a.SubmittedAtUtc,
        a.DecisionNote,
        a.History.OrderBy(h => h.ChangedAtUtc).ThenBy(h => h.Id).Select(h => new ApplicationHistoryItem(
            h.FromStatus is null ? null : ApplicationService.StatusKey(h.FromStatus.Value),
            ApplicationService.StatusKey(h.ToStatus),
            h.ChangedAtUtc,
            h.ChangedByUserId is Guid u && names.TryGetValue(u, out var n) ? n : null,
            h.Note)).ToList());

    private static bool TryParseStatus(string? value, out ApplicationStatus status)
    {
        foreach (var candidate in Enum.GetValues<ApplicationStatus>())
        {
            if (string.Equals(ApplicationService.StatusKey(candidate), value, StringComparison.Ordinal))
            {
                status = candidate;
                return true;
            }
        }

        status = default;
        return false;
    }
}
