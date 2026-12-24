using QRCoder;

namespace SchoolPlatform.Modules.Authentication.TwoFactor;

/// <summary>QR code as rows of '0'/'1' modules (quiet zone included); the page draws it, so the secret needs no image URL.</summary>
internal static class QrCodes
{
    public static IReadOnlyList<string> Rows(string text)
    {
        using var data = QRCodeGenerator.GenerateQrCode(text, QRCodeGenerator.ECCLevel.M);
        return data.ModuleMatrix
            .Select(row => string.Concat(row.Cast<bool>().Select(dark => dark ? '1' : '0')))
            .ToList();
    }
}
