using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;

namespace CatManager.Sync;

/// <summary>The computer refused a request. <see cref="NotPaired"/>: the phone must be paired again.</summary>
public sealed class SyncRefusedException(string message, bool notPaired) : Exception(message)
{
    public bool NotPaired { get; } = notPaired;
}

/// <summary>A connection from the phone to its computer. Speaks only to the machine whose certificate it was given.</summary>
public sealed class SyncClient : IAsyncDisposable
{
    // An address where nobody answers is given up soon. A computer that did answer may be busy, so its handshake gets longer.
    private static readonly TimeSpan ConnectTime = TimeSpan.FromSeconds(3), HandshakeTime = TimeSpan.FromSeconds(15), AnswerTime = TimeSpan.FromSeconds(60);
    private readonly TcpClient _tcp;
    private readonly SslStream _tls;

    private SyncClient(TcpClient tcp, SslStream tls, string host)
    {
        _tcp = tcp;
        _tls = tls;
        Host = host;
    }

    /// <summary>The address that answered.</summary>
    public string Host { get; }

    /// <summary>
    /// Connects to the first address that answers with the right certificate; null when the computer is not reachable
    /// (asleep, the app closed, another network).
    /// </summary>
    public static async Task<SyncClient?> ConnectAsync(IEnumerable<string> hosts, int port, string fingerprint, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(hosts);
        foreach (var host in hosts.Distinct(StringComparer.Ordinal))
        {
            // The phone may carry an address from a QR code: it must still be one on a home network.
            if (!IPAddress.TryParse(host, out var address) || !SyncIdentity.IsLocalNetwork(address))
            {
                continue;
            }

            var tcp = new TcpClient(address.AddressFamily) { NoDelay = true };
            SslStream? tls = null;
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(ConnectTime);
            try
            {
                await tcp.ConnectAsync(address, port, cts.Token).ConfigureAwait(false);
                cts.CancelAfter(HandshakeTime);
                tls = new SslStream(tcp.GetStream());

                // The certificate is self-signed on purpose. It is trusted for one reason only: it is the very one shown in the QR code.
                await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
                {
                    TargetHost = "catmanager.local", // only a label, but Android insists on a well-formed host name
                    EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
                    RemoteCertificateValidationCallback = (_, cert, _, _) => cert is not null && SyncIdentity.FingerprintOf(cert) == fingerprint,
                }, cts.Token).ConfigureAwait(false);
                return new SyncClient(tcp, tls, host);
            }
            catch (Exception ex) when (ex is SocketException or IOException or AuthenticationException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
            {
                tls?.Dispose();
                tcp.Dispose();
            }
        }

        return null;
    }

    /// <summary>Asks the network where the computer is now. The answer is only a hint; <see cref="ConnectAsync"/> checks who it is.</summary>
    public static async Task<string?> FindAsync(int port, string fingerprint, IPAddress? target = null, CancellationToken ct = default)
    {
        using var udp = new UdpClient(AddressFamily.InterNetwork) { EnableBroadcast = true };
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(2));
        try
        {
            await udp.SendAsync(Encoding.ASCII.GetBytes(SyncServer.FindPrefix + fingerprint), new IPEndPoint(target ?? IPAddress.Broadcast, port), cts.Token).ConfigureAwait(false);
            return (await udp.ReceiveAsync(cts.Token).ConfigureAwait(false)).RemoteEndPoint.Address.ToString();
        }
        catch (Exception ex) when (ex is SocketException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            return null;
        }
    }

    /// <exception cref="SyncRefusedException">The computer said no.</exception>
    /// <exception cref="IOException">The connection was lost.</exception>
    public async Task<(SyncResponse Response, byte[] Body)> AskAsync(SyncRequest request, CancellationToken ct = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(AnswerTime);
        try
        {
            await Wire.WriteAsync(_tls, request, SyncJson.Default.SyncRequest, null, cts.Token).ConfigureAwait(false);
            var response = await Wire.ReadAsync(_tls, SyncJson.Default.SyncResponse, Wire.MaxResponse, cts.Token).ConfigureAwait(false)
                ?? throw new EndOfStreamException("The computer closed the connection.");
            if (response.BodyLength is < 0 or > SecurePack.MaxEntryBytes)
            {
                throw new InvalidDataException("Unexpected file size.");
            }

            var body = new byte[response.BodyLength];
            await _tls.ReadExactlyAsync(body, cts.Token).ConfigureAwait(false);
            return response.Error is { } error ? throw new SyncRefusedException(error, response.NotPaired) : (response, body);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new IOException("The computer did not answer in time.");
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _tls.DisposeAsync().ConfigureAwait(false);
        _tcp.Dispose();
    }
}
