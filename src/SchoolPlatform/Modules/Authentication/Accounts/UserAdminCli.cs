using System.Globalization;
using System.Text;

namespace SchoolPlatform.Modules.Authentication.Accounts;

/// <summary>
/// Minimal command line tool for operators/developers (no HTTP surface):
///   dotnet run --project src/SchoolPlatform -- users create --username ali --email ali@example.com [--display-name "Ali Veli"] [--active false]
///   dotnet run --project src/SchoolPlatform -- users set-active --user ali --active false
///   dotnet run --project src/SchoolPlatform -- users unlock --user ali
///   dotnet run --project src/SchoolPlatform -- users grant-platform-admin --user ali
///   dotnet run --project src/SchoolPlatform -- users totp-setup --user ali
/// Passwords are never accepted as arguments (shell history); they are read from a hidden
/// prompt or, when input is redirected, from the first line of standard input.
/// </summary>
internal static class UserAdminCli
{
    public static bool IsCommand(string[] args) =>
        args.Length > 0 && string.Equals(args[0], "users", StringComparison.OrdinalIgnoreCase);

    public static async Task<int> RunAsync(IServiceProvider services, string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var command = args.Length > 1 ? args[1].ToLowerInvariant() : "help";
        var options = ParseOptions(args.Skip(2).ToArray());

        await using var scope = services.CreateAsyncScope();
        var admin = scope.ServiceProvider.GetRequiredService<UserAccountAdmin>();

        try
        {
            return command switch
            {
                "create" => await CreateAsync(admin, options).ConfigureAwait(false),
                "set-active" => await SetActiveAsync(admin, options).ConfigureAwait(false),
                "unlock" => await UnlockAsync(admin, options).ConfigureAwait(false),
                "grant-platform-admin" => await GrantPlatformAdminAsync(admin, options).ConfigureAwait(false),
                "totp-setup" => await TotpSetupAsync(admin, options).ConfigureAwait(false),
                _ => Usage(),
            };
        }
        catch (ArgumentException ex)
        {
            await Console.Error.WriteLineAsync("Hata: " + ex.Message).ConfigureAwait(false);
            return 2;
        }
    }

    private static async Task<int> CreateAsync(UserAccountAdmin admin, Dictionary<string, string> options)
    {
        var userName = Required(options, "username");
        var email = Required(options, "email");
        options.TryGetValue("display-name", out var displayName);
        var isActive = !options.TryGetValue("active", out var active) || ParseBool(active);

        var password = ReadPassword("Parola: ");
        if (!Console.IsInputRedirected && ReadPassword("Parola (tekrar): ") != password)
        {
            await Console.Error.WriteLineAsync("Hata: Parolalar eşleşmiyor.").ConfigureAwait(false);
            return 1;
        }

        var result = await admin.CreateAsync(userName, email, password, displayName, isActive).ConfigureAwait(false);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
            {
                await Console.Error.WriteLineAsync($"Hata ({error.Code}): {error.Description}").ConfigureAwait(false);
            }

            return 1;
        }

        Console.WriteLine($"Kullanıcı oluşturuldu: {userName} (aktif: {isActive})");
        return 0;
    }

    private static async Task<int> SetActiveAsync(UserAccountAdmin admin, Dictionary<string, string> options)
    {
        var identifier = Required(options, "user");
        var isActive = ParseBool(Required(options, "active"));
        if (!await admin.SetActiveAsync(identifier, isActive).ConfigureAwait(false))
        {
            await Console.Error.WriteLineAsync("Hata: Kullanıcı bulunamadı.").ConfigureAwait(false);
            return 1;
        }

        Console.WriteLine(isActive ? "Hesap aktifleştirildi." : "Hesap pasifleştirildi; tüm oturumları sonlandırıldı.");
        return 0;
    }

    private static async Task<int> UnlockAsync(UserAccountAdmin admin, Dictionary<string, string> options)
    {
        if (!await admin.UnlockAsync(Required(options, "user")).ConfigureAwait(false))
        {
            await Console.Error.WriteLineAsync("Hata: Kullanıcı bulunamadı.").ConfigureAwait(false);
            return 1;
        }

        Console.WriteLine("Hesap kilidi kaldırıldı.");
        return 0;
    }

    private static async Task<int> GrantPlatformAdminAsync(UserAccountAdmin admin, Dictionary<string, string> options)
    {
        var granted = await admin.GrantPlatformAdminAsync(Required(options, "user")).ConfigureAwait(false);
        if (granted is null)
        {
            await Console.Error.WriteLineAsync("Hata: Kullanıcı bulunamadı.").ConfigureAwait(false);
            return 1;
        }

        Console.WriteLine(granted.Value
            ? "Platform yöneticisi rolü verildi. Girişte doğrulama kodu istenecek: users totp-setup ile kurulumu yapın."
            : "Kullanıcı zaten platform yöneticisi.");
        return 0;
    }

    /// <summary>
    /// Sets up the authenticator app of a user. The secret is shown only here, in the operator's
    /// terminal; it is never sent to the web interface. Then a code from the app confirms it and
    /// single-use recovery codes are printed once.
    /// </summary>
    private static async Task<int> TotpSetupAsync(UserAccountAdmin admin, Dictionary<string, string> options)
    {
        var setup = await admin.BeginTwoFactorSetupAsync(Required(options, "user")).ConfigureAwait(false);
        if (setup is null)
        {
            await Console.Error.WriteLineAsync("Hata: Kullanıcı bulunamadı.").ConfigureAwait(false);
            return 1;
        }

        var (user, info) = setup.Value;
        Console.WriteLine("Doğrulama uygulamanıza (Google/Microsoft Authenticator vb.) bu anahtarı ekleyin:");
        Console.WriteLine($"  Anahtar : {info.Base32Secret}");
        Console.WriteLine($"  URI     : {info.ProvisioningUri}");
        Console.Write("Uygulamada görünen 6 haneli kod: ");
        var code = Console.ReadLine() ?? string.Empty;

        var recoveryCodes = await admin.ConfirmTwoFactorSetupAsync(user.Id, code).ConfigureAwait(false);
        if (recoveryCodes is null)
        {
            await Console.Error.WriteLineAsync("Hata: Kod doğrulanamadı. Kurulum tamamlanmadı; komutu yeniden çalıştırın.").ConfigureAwait(false);
            return 1;
        }

        Console.WriteLine("İki adımlı doğrulama etkinleştirildi. Kurtarma kodları (her biri bir kez kullanılabilir, güvenli bir yerde saklayın):");
        foreach (var recoveryCode in recoveryCodes)
        {
            Console.WriteLine("  " + recoveryCode);
        }

        return 0;
    }

    private static int Usage()
    {
        Console.WriteLine("""
            Kullanım:
              users create --username <ad> --email <e-posta> [--display-name <ad soyad>] [--active true|false]
              users set-active --user <kullanıcı adı|e-posta> --active true|false
              users unlock --user <kullanıcı adı|e-posta>
              users grant-platform-admin --user <kullanıcı adı|e-posta>
              users totp-setup --user <kullanıcı adı|e-posta>
            Parola komut satırından verilmez; gizli olarak sorulur veya standart girdiden okunur.
            """);
        return 2;
    }

    private static Dictionary<string, string> ParseOptions(string[] args)
    {
        var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal) || i + 1 >= args.Length)
            {
                throw new ArgumentException($"Beklenmeyen argüman: {args[i]}");
            }

            options[args[i][2..]] = args[++i];
        }

        return options;
    }

    private static string Required(Dictionary<string, string> options, string name) =>
        options.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value.Trim()
            : throw new ArgumentException($"--{name} zorunludur.");

    private static bool ParseBool(string value) =>
        bool.TryParse(value, out var result)
            ? result
            : throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Geçersiz değer: {value} (true/false)"));

    private static string ReadPassword(string prompt)
    {
        if (Console.IsInputRedirected)
        {
            return Console.ReadLine() ?? string.Empty;
        }

        Console.Write(prompt);
        var builder = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                Console.WriteLine();
                return builder.ToString();
            }

            if (key.Key == ConsoleKey.Backspace)
            {
                if (builder.Length > 0)
                {
                    builder.Length--;
                }
            }
            else if (!char.IsControl(key.KeyChar))
            {
                builder.Append(key.KeyChar);
            }
        }
    }
}
