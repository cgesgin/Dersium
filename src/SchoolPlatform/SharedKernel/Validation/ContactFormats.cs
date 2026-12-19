using System.Globalization;
using System.Net.Mail;

namespace SchoolPlatform.SharedKernel.Validation;

/// <summary>Shared checks for contact details typed into forms (applications, invitations, contact messages, profile).</summary>
public static class ContactFormats
{
    public const int EmailMaxLength = 256;

    public static bool IsEmail(string email)
    {
        if (email.Length > EmailMaxLength || email.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
        {
            return false;
        }

        try
        {
            var address = new MailAddress(email);
            var at = address.Address.LastIndexOf('@');
            return address.Address == email && at > 0 && address.Address[(at + 1)..].Contains('.', StringComparison.Ordinal);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>Turkish phone numbers → "05XX XXX XX XX" / "0XXX XXX XX XX"; null when invalid.</summary>
    public static string? NormalizePhone(string? phone)
    {
        if (phone is null)
        {
            return null;
        }

        var digits = new string(phone.Where(char.IsAsciiDigit).ToArray());
        if (phone.Any(c => !char.IsAsciiDigit(c) && c is not (' ' or '-' or '(' or ')' or '+' or '.')))
        {
            return null;
        }

        if (digits.StartsWith("90", StringComparison.Ordinal) && digits.Length == 12)
        {
            digits = "0" + digits[2..];
        }
        else if (digits.Length == 10 && digits[0] != '0')
        {
            digits = "0" + digits;
        }

        if (digits.Length != 11 || digits[0] != '0' || digits[1] == '0')
        {
            return null;
        }

        return string.Create(CultureInfo.InvariantCulture, $"{digits[..4]} {digits[4..7]} {digits[7..9]} {digits[9..]}");
    }
}
