namespace SchoolPlatform.Modules.Schools.Domain;

/// <summary>
/// The platform's catalogue of school permissions. The rows are stored in schools.Permissions
/// (seeded by migration) and assigned to school roles in the database; code only refers to the
/// keys when protecting an operation.
/// </summary>
public static class SchoolPermissions
{
    public const string ViewMembers = "okul.uyeler.goruntule";
    public const string ManageMembers = "okul.uyeler.yonet";
    public const string ManageInvitations = "okul.davetler.yonet";
    public const string ManageRoles = "okul.roller.yonet";

    public static readonly IReadOnlyList<PermissionDefinition> Catalogue =
    [
        new() { Key = ViewMembers, Name = "Üyeleri görüntüleme", Description = "Okuldaki kullanıcıları ve rollerini görür.", SortOrder = 10 },
        new() { Key = ManageMembers, Name = "Üyelikleri yönetme", Description = "Kullanıcılara rol atar, üyelikleri askıya alır veya yeniden açar.", SortOrder = 20 },
        new() { Key = ManageInvitations, Name = "Davet gönderme", Description = "Okula e-postayla davet gönderir ve davetleri iptal eder.", SortOrder = 30 },
        new() { Key = ManageRoles, Name = "Rolleri ve yetkileri yönetme", Description = "Rolleri oluşturur, düzenler ve rollerin yetkilerini belirler.", SortOrder = 40 },
    ];

    public static readonly IReadOnlySet<string> AllKeys = Catalogue.Select(p => p.Key).ToHashSet(StringComparer.Ordinal);

    /// <summary>Roles every newly approved school starts with (the school can change them later).</summary>
    public static readonly IReadOnlyList<(string Template, string Name, bool IsOwner, string[] Permissions)> DefaultRoles =
    [
        (RoleTemplates.Owner, "Ana yönetici", true, [.. AllKeys]),
        (RoleTemplates.Administrator, "Yönetici", false, [ViewMembers, ManageMembers, ManageInvitations, ManageRoles]),
        (RoleTemplates.Teacher, "Öğretmen", false, [ViewMembers]),
        (RoleTemplates.Staff, "Personel", false, [ViewMembers]),
        (RoleTemplates.Student, "Öğrenci", false, []),
    ];
}
