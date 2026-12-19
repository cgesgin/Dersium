using System.Text;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using SchoolPlatform.Infrastructure.Security;
using SchoolPlatform.Infrastructure.Web;
using SchoolPlatform.Modules.Site.Contact;

namespace SchoolPlatform.Modules.Site.Endpoints;

internal static class SiteEndpoints
{
    /// <summary>Escapes markup characters but keeps Turkish letters and punctuation readable.</summary>
    private static readonly HtmlEncoder Encoder = HtmlEncoder.Create(UnicodeRanges.All);

    public static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/", (HttpContext context, IOptions<AppOptions> app) =>
            HtmlPages.RenderAsync(context, "home.html", CommonSlots(app.Value)))
            .AllowAnonymous().ExcludeFromDescription();

        endpoints.MapGet("/ozellikler", (HttpContext context, IOptions<AppOptions> app) =>
            HtmlPages.RenderAsync(context, "features.html", CommonSlots(app.Value)))
            .AllowAnonymous().ExcludeFromDescription();

        endpoints.MapGet("/iletisim", (HttpContext context, IOptions<AppOptions> app, IOptions<SiteOptions> site) =>
        {
            var slots = CommonSlots(app.Value);
            slots["contact-info"] = ContactInfo(site.Value.Contact);
            slots["kvkk-consent"] = HtmlPages.IsExternalLink(app.Value.KvkkUrl)
                ? "<a href=\"/kvkk\" target=\"_blank\" rel=\"noopener\">KVKK Aydınlatma Metni</a>’ni okudum ve kabul ediyorum."
                : "KVKK Aydınlatma Metni’ni okudum ve kabul ediyorum.";
            return HtmlPages.RenderAsync(context, "contact.html", slots);
        }).AllowAnonymous().ExcludeFromDescription();

        var api = endpoints.MapGroup("/api/site").NoStore();

        api.MapPost("/contact", async Task<Results<Ok<ContactReceived>, ValidationProblem, ProblemHttpResult>> (
            ContactForm? form, ContactService contact, CancellationToken cancellationToken) =>
        {
            if (form is null)
            {
                return ApiResults.EmptyBody();
            }

            var outcome = await contact.SubmitAsync(form, cancellationToken).ConfigureAwait(false);
            return outcome.Result switch
            {
                ContactResult.Received => TypedResults.Ok(outcome.Received!),
                ContactResult.TooMany => ApiResults.Problem(StatusCodes.Status429TooManyRequests, "too_many_messages",
                    "Kısa sürede çok fazla mesaj gönderildi. Lütfen bir süre sonra tekrar deneyin."),
                _ => ApiResults.Validation(outcome.Errors!),
            };
        }).AllowAnonymous().RequireAntiforgeryToken().RequireRateLimiting(SecurityServiceCollectionExtensions.PublicFormRateLimitPolicy);
    }

    /// <summary>Slots used by every public page (footer legal links).</summary>
    private static Dictionary<string, string> CommonSlots(AppOptions app)
    {
        var legal = new StringBuilder();
        AppendLink(legal, app.KvkkUrl, "/kvkk", "KVKK Aydınlatma Metni");
        AppendLink(legal, app.TermsUrl, "/kosullar", "Kullanım Koşulları");
        AppendLink(legal, app.CookiePolicyUrl, "/cerez", "Çerez Politikası");

        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["footer-legal"] = legal.Length == 0
                ? string.Empty
                : $"<div class=\"ds-footer-col\"><h2>Yasal</h2><ul>{legal}</ul></div>",
        };
    }

    private static void AppendLink(StringBuilder html, string url, string path, string label)
    {
        if (HtmlPages.IsExternalLink(url))
        {
            html.Append("<li><a href=\"").Append(path).Append("\">").Append(label).Append("</a></li>");
        }
    }

    /// <summary>The contact rows (E-posta, Telefon, Adres, Çalışma saatleri); empty values are left out.</summary>
    internal static string ContactInfo(SiteContactOptions contact)
    {
        var encoder = Encoder;
        var rows = new StringBuilder();

        void Row(string label, string valueHtml) =>
            rows.Append("<div class=\"ds-inforow\"><dt>").Append(label).Append("</dt><dd>").Append(valueHtml).Append("</dd></div>");

        var email = contact.Email.Trim();
        if (email.Length > 0)
        {
            var value = encoder.Encode(email);
            Row("E-posta", SharedKernel.Validation.ContactFormats.IsEmail(email)
                ? $"<a href=\"mailto:{value}\">{value}</a>"
                : value);
        }

        var phone = contact.Phone.Trim();
        if (phone.Length > 0)
        {
            var digits = new string(phone.Where(c => char.IsAsciiDigit(c) || c == '+').ToArray());
            var value = encoder.Encode(phone);
            Row("Telefon", digits.Length >= 7 ? $"<a href=\"tel:{encoder.Encode(digits)}\">{value}</a>" : value);
        }

        if (contact.Address.Trim().Length > 0)
        {
            Row("Adres", encoder.Encode(contact.Address.Trim()));
        }

        if (contact.Hours.Trim().Length > 0)
        {
            Row("Çalışma saatleri", "Hafta içi " + encoder.Encode(contact.Hours.Trim()));
        }

        return rows.Length == 0 ? string.Empty : $"<dl class=\"ds-infolist\">{rows}</dl>";
    }
}
