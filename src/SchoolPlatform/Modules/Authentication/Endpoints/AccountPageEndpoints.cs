using SchoolPlatform.Infrastructure.Web;

namespace SchoolPlatform.Modules.Authentication.Endpoints;

/// <summary>Pages of the account portal ("Hesabım"); their data comes from the /api/account and /api/schools endpoints.</summary>
internal static class AccountPageEndpoints
{
    private static readonly (string Path, string File, string Label)[] Pages =
    [
        ("/hesap", "account-home.html", "Genel bakış"),
        ("/hesap/okullar", "account-schools.html", "Okullarım"),
        ("/hesap/basvurular", "account-applications.html", "Başvurularım"),
        ("/hesap/profil", "account-profile.html", "Profil"),
        ("/hesap/guvenlik", "account-security.html", "Güvenlik"),
        ("/hesap/iletisim", "account-contact.html", "İletişim ve bildirimler"),
    ];

    public static void Map(IEndpointRouteBuilder endpoints)
    {
        foreach (var (path, file, _) in Pages)
        {
            var slots = new Dictionary<string, string> { ["account-nav"] = Navigation(path) };
            endpoints.MapGet(path, async Task<IResult> (HttpContext context) => await HtmlPages.RenderAsync(context, file, slots).ConfigureAwait(false))
                .RequireAuthorization().ExcludeFromDescription();
        }
    }

    private static string Navigation(string current) =>
        string.Concat(Pages.Select(p => $"<a href=\"{p.Path}\"{(p.Path == current ? " aria-current=\"page\"" : string.Empty)}>{p.Label}</a>"));
}
