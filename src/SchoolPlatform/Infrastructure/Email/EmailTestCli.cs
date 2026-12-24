using System.Net.Mail;

namespace SchoolPlatform.Infrastructure.Email;

/// <summary>
/// Operator command that proves the email settings before the site goes live:
///   dotnet SchoolPlatform.dll email test --to someone@example.com
/// </summary>
internal static class EmailTestCli
{
    public static bool IsCommand(string[] args) =>
        args.Length > 0 && string.Equals(args[0], "email", StringComparison.OrdinalIgnoreCase);

    public static async Task<int> RunAsync(IServiceProvider services, string[] args)
    {
        if (args is not [_, "test", "--to", var to] || !MailAddress.TryCreate(to, out _))
        {
            Console.WriteLine("Kullanım: email test --to <e-posta>");
            return 2;
        }

        try
        {
            await services.GetRequiredService<IEmailSender>().SendAsync(new EmailMessage(
                to, "Dersium deneme e-postası", "Bu ileti, Dersium sunucusunun e-posta ayarlarını denemek için gönderildi.")).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is EmailDeliveryException or Microsoft.Extensions.Options.OptionsValidationException)
        {
            await Console.Error.WriteLineAsync($"Hata: {ex.Message} {ex.InnerException?.Message} {ex.InnerException?.InnerException?.Message}".TrimEnd()).ConfigureAwait(false);
            return 1;
        }

        Console.WriteLine("Deneme e-postası sunucuya teslim edildi. Gelen kutusunu ve istenmeyen klasörünü kontrol edin.");
        return 0;
    }
}
