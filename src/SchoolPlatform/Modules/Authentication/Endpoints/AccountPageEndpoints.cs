using SchoolPlatform.Infrastructure.Web;

namespace SchoolPlatform.Modules.Authentication.Endpoints;

/// <summary>Pages of the account portal ("Hesabım"); their data comes from the /api/account and /api/schools endpoints.</summary>
internal static class AccountPageEndpoints
{
    private static readonly (string Path, string File, string Label, string Group)[] Pages =
    [
        ("/hesap", "account-home.html", "Genel bakış", "Hesabım"),
        ("/hesap/okullar", "account-schools.html", "Okullarım", "Hesabım"),
        ("/hesap/basvurular", "account-applications.html", "Başvurularım", "Hesabım"),
        ("/hesap/profil", "account-profile.html", "Profil", "Ayarlar"),
        ("/hesap/guvenlik", "account-security.html", "Güvenlik", "Ayarlar"),
        ("/hesap/iletisim", "account-contact.html", "İletişim ve bildirimler", "Ayarlar"),
    ];

    public static void Map(IEndpointRouteBuilder endpoints)
    {
        foreach (var (path, file, _, _) in Pages)
        {
            var slots = new Dictionary<string, string> { ["account-nav"] = Navigation(path) };
            endpoints.MapGet(path, async Task<IResult> (HttpContext context) => await HtmlPages.RenderAsync(context, file, slots).ConfigureAwait(false))
                .RequireAuthorization().ExcludeFromDescription();
        }
    }

    /// <summary>The button is shown on phones only: it names the current page and opens the list.</summary>
    private static string Navigation(string current) =>
        $"<button class=\"ds-nav-toggle\" type=\"button\" aria-expanded=\"false\" aria-controls=\"account-menu\">{Pages.First(p => p.Path == current).Label}</button>" +
        $"<div class=\"ds-nav-list\" id=\"account-menu\">{Groups(current)}</div>";

    private static string Groups(string current) =>
        string.Concat(Pages.GroupBy(p => p.Group).Select(group =>
            $"<div class=\"ds-nav-group\"><span class=\"ds-nav-label\">{group.Key}</span>{string.Concat(group.Select(p => Link(p.Path, p.Label, current)))}</div>"));

    private static string Link(string path, string label, string current) =>
        $"<a href=\"{path}\"{(path == current ? " aria-current=\"page\"" : string.Empty)}>{label}</a>";
}
