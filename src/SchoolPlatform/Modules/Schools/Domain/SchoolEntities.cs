using SchoolPlatform.SharedKernel.Tenancy;

namespace SchoolPlatform.Modules.Schools.Domain;

public enum SchoolLevel
{
    OkulOncesi = 0,
    Ilkokul = 1,
    Ortaokul = 2,
    Lise = 3,
    BirdenFazlaKademe = 4,
}

public enum SchoolStatus
{
    Active = 0,
    Suspended = 1,
}

/// <summary>
/// A school = a tenant. This is a platform-level record (it does not belong to another school);
/// all school-owned data references it through <c>OkulId</c>.
/// </summary>
public sealed class School
{
    public const int NameMaxLength = 200;
    public const int KurumKoduLength = 6;
    public const int AddressMaxLength = 500;
    public const int PlaceMaxLength = 50;

    public Guid Id { get; init; }

    public required string Name { get; set; }

    public SchoolLevel Level { get; set; }

    /// <summary>MEB institution code (6 digits), unique across the platform.</summary>
    public required string KurumKodu { get; init; }

    public required string Il { get; set; }

    public required string Ilce { get; set; }

    public required string Address { get; set; }

    public SchoolStatus Status { get; set; }

    public DateTimeOffset CreatedAtUtc { get; init; }

    public Guid? ApplicationId { get; init; }
}

/// <summary>School-level configuration created when a school is provisioned.</summary>
public sealed class SchoolSettings : IOkulScoped
{
    public Guid OkulId { get; set; }

    public required string TimeZoneId { get; set; }

    public required string Locale { get; set; }

    public DateTimeOffset CreatedAtUtc { get; init; }
}

public enum MembershipStatus
{
    Active = 0,
    Disabled = 1,
    Revoked = 2,
}

/// <summary>
/// OkulÜyeliği: the relationship between ONE global user account and ONE school.
/// A user has at most one membership per school; roles hang off the membership.
/// </summary>
public sealed class SchoolMembership : IOkulScoped
{
    public Guid Id { get; init; }

    public Guid OkulId { get; set; }

    public Guid UserId { get; init; }

    public MembershipStatus Status { get; set; }

    public DateTimeOffset JoinedAtUtc { get; init; }

    public DateTimeOffset StatusChangedAtUtc { get; set; }

    public List<MembershipRole> Roles { get; init; } = [];
}

/// <summary>Role held through a membership (school-scoped).</summary>
public sealed class MembershipRole : IOkulScoped
{
    public Guid OkulId { get; set; }

    public Guid MembershipId { get; init; }

    public Guid RoleId { get; init; }

    public SchoolRole? Role { get; init; }
}

/// <summary>Well-known templates of the default roles every new school starts with.</summary>
public static class RoleTemplates
{
    public const string Owner = "owner";
    public const string Administrator = "admin";
    public const string Teacher = "teacher";
    public const string Staff = "staff";
    public const string Student = "student";
}

/// <summary>
/// A role defined by one school. Different schools can define different roles; a school role
/// never grants platform privileges.
/// </summary>
public sealed class SchoolRole : IOkulScoped
{
    public const int NameMaxLength = 60;

    public Guid Id { get; init; }

    public Guid OkulId { get; set; }

    public required string Name { get; set; }

    /// <summary>The school's owner / main administrator role: holds every PermissionDefinition and cannot be edited or deleted.</summary>
    public bool IsOwnerRole { get; init; }

    /// <summary>Template the role was created from (null for roles created by the school).</summary>
    public string? Template { get; init; }

    public DateTimeOffset CreatedAtUtc { get; init; }

    public List<RolePermissionGrant> Permissions { get; init; } = [];
}

public sealed class RolePermissionGrant : IOkulScoped
{
    public Guid OkulId { get; set; }

    public Guid RoleId { get; init; }

    public required string PermissionKey { get; init; }
}

/// <summary>Platform-defined catalogue of school permissions (rows seeded by migration).</summary>
public sealed class PermissionDefinition
{
    public required string Key { get; init; }

    public required string Name { get; init; }

    public required string Description { get; init; }

    public int SortOrder { get; init; }
}

public enum InvitationStatus
{
    Sent = 0,
    Accepted = 1,
    Expired = 2,
    Cancelled = 3,

    /// <summary>Refused by the invited person from their account.</summary>
    Declined = 4,
}

/// <summary>
/// Invitation to join a school with a specific role. Bound to one email address; the token
/// (sent by email) is stored only as a hash and can be used once before it expires.
/// </summary>
public sealed class Invitation : IOkulScoped
{
    public const int EmailMaxLength = 256;

    public Guid Id { get; init; }

    public Guid OkulId { get; set; }

    public required string Email { get; init; }

    public required string NormalizedEmail { get; init; }

    public Guid RoleId { get; init; }

    public required string TokenHash { get; init; }

    public InvitationStatus Status { get; set; }

    public Guid InvitedByUserId { get; init; }

    public DateTimeOffset CreatedAtUtc { get; init; }

    public DateTimeOffset ExpiresAtUtc { get; init; }

    public DateTimeOffset? AcceptedAtUtc { get; set; }

    public Guid? AcceptedByUserId { get; set; }

    public DateTimeOffset? CancelledAtUtc { get; set; }

    public Guid? CancelledByUserId { get; set; }

    public SchoolRole? Role { get; init; }
}

public sealed class InvitationStatusChange : IOkulScoped
{
    public long Id { get; init; }

    public Guid OkulId { get; set; }

    public Guid InvitationId { get; init; }

    public InvitationStatus ToStatus { get; init; }

    public DateTimeOffset ChangedAtUtc { get; init; }

    public Guid? ChangedByUserId { get; init; }
}

public enum ApplicationStatus
{
    Received = 0,
    UnderReview = 1,
    Approved = 2,
    Rejected = 3,
    Active = 4,
}

/// <summary>
/// A school's application to join the platform (platform-level record; there is no school yet).
/// Platform administrators review it; approval provisions the school.
/// </summary>
public sealed class SchoolApplication
{
    public const int ContactNameMaxLength = 100;
    public const int ContactTitleMaxLength = 100;
    public const int PhoneMaxLength = 20;
    public const int NoteMaxLength = 1000;

    public Guid Id { get; init; }

    /// <summary>Human-friendly application number, e.g. BSV-2026-000123.</summary>
    public required string Number { get; init; }

    public required string SchoolName { get; init; }

    public SchoolLevel Level { get; init; }

    public required string KurumKodu { get; init; }

    public required string Il { get; init; }

    public required string Ilce { get; init; }

    public required string Address { get; init; }

    public required string ContactFullName { get; init; }

    public required string ContactTitle { get; init; }

    public required string ContactEmail { get; init; }

    public required string ContactPhone { get; init; }

    /// <summary>The signed-in user who sent the application (null when it was sent without signing in).</summary>
    public Guid? SubmittedByUserId { get; init; }

    public DateTimeOffset KvkkAcceptedAtUtc { get; init; }

    /// <summary>Client-generated idempotency key: a repeated submit returns the same application.</summary>
    public Guid SubmissionKey { get; init; }

    public ApplicationStatus Status { get; set; }

    public DateTimeOffset SubmittedAtUtc { get; init; }

    public DateTimeOffset StatusChangedAtUtc { get; set; }

    public string? DecisionNote { get; set; }

    public Guid? SchoolId { get; set; }

    public byte[] RowVersion { get; set; } = [];

    public List<SchoolApplicationStatusChange> History { get; init; } = [];
}

public sealed class SchoolApplicationStatusChange
{
    public long Id { get; init; }

    public Guid ApplicationId { get; init; }

    public ApplicationStatus? FromStatus { get; init; }

    public ApplicationStatus ToStatus { get; init; }

    public DateTimeOffset ChangedAtUtc { get; init; }

    /// <summary>The platform administrator who made the change (null for the public submission).</summary>
    public Guid? ChangedByUserId { get; init; }

    public string? Note { get; init; }
}
