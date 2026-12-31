using System.Globalization;
using System.Text.RegularExpressions;
using SchoolPlatform.Modules.Schools.Domain;
using SchoolPlatform.SharedKernel.Validation;

namespace SchoolPlatform.Modules.Schools.Applications;

/// <summary>Data of the four-step school application (all fields; each step validates its own part).</summary>
public sealed record ApplicationForm(
    string? SchoolName,
    string? Level,
    string? KurumKodu,
    string? Il,
    string? Ilce,
    string? Address,
    string? ContactFullName,
    string? ContactTitle,
    string? ContactEmail,
    string? ContactPhone,
    bool KvkkAccepted = false,
    Guid? SubmissionKey = null);

public sealed record ApplicationStepRequest(int Step, ApplicationForm? Form);

/// <summary>Server-side validation of the application; messages are shown in the form (Turkish).</summary>
internal static partial class ApplicationValidator
{
    public const int SchoolStep = 1;
    public const int AddressStep = 2;
    public const int ContactStep = 3;
    public const int ReviewStep = 4;

    public static readonly IReadOnlyDictionary<string, SchoolLevel> Levels = new Dictionary<string, SchoolLevel>(StringComparer.Ordinal)
    {
        ["okul-oncesi"] = SchoolLevel.OkulOncesi,
        ["ilkokul"] = SchoolLevel.Ilkokul,
        ["ortaokul"] = SchoolLevel.Ortaokul,
        ["lise"] = SchoolLevel.Lise,
        ["birden-fazla"] = SchoolLevel.BirdenFazlaKademe,
    };

    public static string LevelLabel(SchoolLevel level) => level switch
    {
        SchoolLevel.OkulOncesi => "Okul öncesi",
        SchoolLevel.Ilkokul => "İlkokul",
        SchoolLevel.Ortaokul => "Ortaokul",
        SchoolLevel.Lise => "Lise",
        _ => "Birden fazla kademe",
    };

    public static Dictionary<string, string[]> Validate(ApplicationForm form, int step, LocationCatalog locations)
    {
        var errors = new Dictionary<string, string[]>();
        if (step >= SchoolStep)
        {
            Text(errors, "schoolName", form.SchoolName, "Okulun resmi adını girin.", 3, School.NameMaxLength);
            if (string.IsNullOrEmpty(form.Level) || !Levels.ContainsKey(form.Level))
            {
                errors["level"] = ["Kademe seçin."];
            }

            var code = form.KurumKodu?.Trim() ?? string.Empty;
            if (code.Length == 0)
            {
                errors["kurumKodu"] = ["Kurum kodunu girin."];
            }
            else if (!KurumKoduPattern().IsMatch(code))
            {
                errors["kurumKodu"] = ["Kurum kodu 6 haneli bir sayı olmalıdır."];
            }
        }

        if (step >= AddressStep)
        {
            if (!locations.IsProvince(form.Il))
            {
                errors["il"] = ["İl seçin."];
            }
            else if (!locations.IsValid(form.Il, form.Ilce))
            {
                errors["ilce"] = ["İlçe seçin."];
            }

            Text(errors, "address", form.Address, "Açık adresi girin.", 10, School.AddressMaxLength, multiline: true);
        }

        if (step >= ContactStep)
        {
            Text(errors, "contactFullName", form.ContactFullName, "Ad soyad girin.", 3, SchoolApplication.ContactNameMaxLength);
            if (!errors.ContainsKey("contactFullName") && !form.ContactFullName!.Trim().Contains(' ', StringComparison.Ordinal))
            {
                errors["contactFullName"] = ["Ad ve soyadı birlikte girin."];
            }

            Text(errors, "contactTitle", form.ContactTitle, "Unvan girin.", 2, SchoolApplication.ContactTitleMaxLength);

            var email = form.ContactEmail?.Trim() ?? string.Empty;
            if (email.Length == 0)
            {
                errors["contactEmail"] = ["E-posta adresini girin."];
            }
            else if (!ContactFormats.IsEmail(email))
            {
                errors["contactEmail"] = ["Geçerli bir e-posta adresi girin."];
            }

            if (string.IsNullOrWhiteSpace(form.ContactPhone))
            {
                errors["contactPhone"] = ["Telefon numarasını girin."];
            }
            else if (ContactFormats.NormalizePhone(form.ContactPhone) is null)
            {
                errors["contactPhone"] = ["Telefon numarasını 05XX XXX XX XX biçiminde girin."];
            }
        }

        if (step >= ReviewStep && !form.KvkkAccepted)
        {
            errors["kvkkAccepted"] = ["Devam etmek için KVKK Aydınlatma Metni’ni okuduğunuzu işaretleyin."];
        }

        return errors;
    }

    private static void Text(Dictionary<string, string[]> errors, string field, string? value, string requiredMessage,
        int min, int max, bool multiline = false)
    {
        var text = value?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            errors[field] = [requiredMessage];
        }
        else if (text.Length < min)
        {
            errors[field] = [$"En az {min} karakter girin."];
        }
        else if (text.Length > max)
        {
            errors[field] = [$"En fazla {max} karakter girebilirsiniz."];
        }
        else if (text.Any(c => char.IsControl(c) && !(multiline && c is '\n' or '\r')))
        {
            errors[field] = ["Geçersiz karakter içeriyor."];
        }
    }

    [GeneratedRegex("^[0-9]{6}$", RegexOptions.CultureInvariant)]
    private static partial Regex KurumKoduPattern();
}
