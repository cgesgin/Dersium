namespace SchoolPlatform.Modules.Site;

/// <summary>Public website settings (section "Site"). See docs/09-tanitim-sitesi.md.</summary>
public sealed class SiteOptions
{
    public const string SectionName = "Site";

    public SiteContactOptions Contact { get; set; } = new();
}

/// <summary>
/// Contact details shown on the İletişim page. A value left empty is not shown at all
/// (visitors never see a raw placeholder).
/// </summary>
public sealed class SiteContactOptions
{
    public string Email { get; set; } = string.Empty;

    public string Phone { get; set; } = string.Empty;

    public string Address { get; set; } = string.Empty;

    /// <summary>Weekday working hours, e.g. "09.00–18.00"; shown as "Hafta içi 09.00–18.00".</summary>
    public string Hours { get; set; } = string.Empty;

    /// <summary>Optional: every new contact message is also e-mailed here. Messages are always stored.</summary>
    public string InboxEmail { get; set; } = string.Empty;

    /// <summary>At most this many messages from one e-mail address per hour.</summary>
    public int MaxMessagesPerEmailPerHour { get; set; } = 5;
}
