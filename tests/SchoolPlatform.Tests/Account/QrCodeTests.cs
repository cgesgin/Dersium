using SchoolPlatform.Modules.Authentication.TwoFactor;
using ZXing;
using ZXing.Common;
using ZXing.QrCode;

namespace SchoolPlatform.Tests.Account;

public sealed class QrCodeTests
{
    /// <summary>An independent decoder reads the drawn modules back to the exact otpauth:// address.</summary>
    [Fact]
    public void Drawn_code_is_read_back_exactly()
    {
        var uri = Totp.ProvisioningUri("Dersium", "ayse.yilmaz+okul@ornek.example.test", Totp.ToBase32(Totp.NewSecret()));

        var rows = QrCodes.Rows(uri);

        const int scale = 8;
        var size = rows.Count * scale;
        var pixels = new byte[size * size];
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                pixels[(y * size) + x] = rows[y / scale][x / scale] == '1' ? (byte)0 : (byte)255;
            }
        }

        var bitmap = new BinaryBitmap(new HybridBinarizer(new RGBLuminanceSource(pixels, size, size, RGBLuminanceSource.BitmapFormat.Gray8)));
        Assert.Equal(uri, new QRCodeReader().decode(bitmap)?.Text);
    }
}
