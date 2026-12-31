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
        foreach (var (path, file) in new[]
        {
            ("/", "home.html"),
            ("/ozellikler", "features.html"),
            ("/kvkk", "legal/kvkk.html"),
            ("/kosullar", "legal/kosullar.html"),
            ("/cerez", "legal/cerez.html"),
            ("/destek", "legal/destek.html"),
        })
        {
            endpoints.MapGet(path, Task<IResult> (HttpContext context) => HtmlPages.RenderAsync(context, file))
                .AllowAnonymous().ExcludeFromDescription();
        }

        endpoints.MapGet("/iletisim", (HttpContext context, IOptions<SiteOptions> site) =>
            HtmlPages.RenderAsync(context, "contact.html", new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["contact-info"] = ContactInfo(site.Value.Contact),
            }))
            .AllowAnonymous().ExcludeFromDescription();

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
