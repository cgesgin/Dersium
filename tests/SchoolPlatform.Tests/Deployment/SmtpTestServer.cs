using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace SchoolPlatform.Tests.Deployment;

/// <summary>A minimal SMTP server on a free local port. Handles one message per connection.</summary>
internal sealed class SmtpTestServer : IDisposable
{
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly TaskCompletionSource<string> message = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CancellationTokenSource stop = new();

    public SmtpTestServer()
    {
        listener.Start();
        _ = AcceptAsync();
    }

    /// <summary>Accepts connections but never says a word.</summary>
    public bool Silent { get; init; }

    public bool RejectRecipient { get; init; }

    /// <summary>Offers STARTTLS with a certificate nobody trusts.</summary>
    public bool UntrustedTls { get; init; }

    public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

    /// <summary>The raw message (headers and body) of the first delivery.</summary>
    public Task<string> Message => message.Task.WaitAsync(TimeSpan.FromSeconds(10));

    public void Dispose()
    {
        stop.Cancel();
        listener.Dispose();
        stop.Dispose();
    }

    private async Task AcceptAsync()
    {
        try
        {
            while (true)
            {
                var client = await listener.AcceptTcpClientAsync(stop.Token);
                _ = ServeAsync(client);
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
        {
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using var connection = client;
        try
        {
            if (Silent)
            {
                await Task.Delay(Timeout.Infinite, stop.Token);
            }

            await TalkAsync(client.GetStream());
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or System.Security.Authentication.AuthenticationException)
        {
        }
    }

    private async Task TalkAsync(Stream stream)
    {
        using var reader = new StreamReader(stream, Encoding.Latin1, leaveOpen: true);
        await SayAsync(stream, "220 test");
        while (await reader.ReadLineAsync() is { } line)
        {
            switch (line.Split(' ', ':')[0].ToUpperInvariant())
            {
                case "EHLO":
                    await SayAsync(stream, UntrustedTls ? "250-test\r\n250 STARTTLS" : "250 test");
                    break;
                case "STARTTLS":
                    await SayAsync(stream, "220 go");
                    using (var key = RSA.Create(2048))
                    using (var self = new CertificateRequest("CN=untrusted", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
                               .CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1)))
                    await using (var tls = new SslStream(stream, leaveInnerStreamOpen: true))
                    {
                        await tls.AuthenticateAsServerAsync(self);
                    }

                    return;
                case "RCPT":
                    await SayAsync(stream, RejectRecipient ? "550 no such user" : "250 ok");
                    break;
                case "DATA":
                    await SayAsync(stream, "354 go");
                    var data = new StringBuilder();
                    while (await reader.ReadLineAsync() is { } part && part != ".")
                    {
                        data.AppendLine(part);
                    }

                    await SayAsync(stream, "250 ok");
                    message.TrySetResult(data.ToString());
                    break;
                case "QUIT":
                    await SayAsync(stream, "221 bye");
                    return;
                default:
                    await SayAsync(stream, "250 ok");
                    break;
            }
        }
    }

    private static async Task SayAsync(Stream stream, string line) =>
        await stream.WriteAsync(Encoding.ASCII.GetBytes(line + "\r\n"));
}
