using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Text.Json;
using CatManager.GameData;

namespace CatManager.Sync;

/// <summary>A save open on the computer, ready to be sent: one self-contained copy, never the original file.</summary>
public sealed record SharedSave(string Key, string Version, byte[] Data, IReadOnlyList<string> Voices);

/// <summary>The computer's side of the data: the open save, the game's files and the notes database.</summary>
public interface ISyncSource
{
    /// <summary>The save open now; null when none is.</summary>
    Task<SharedSave?> SaveAsync(CancellationToken ct);

    /// <summary>The game's package and a text that changes when the game is updated; null when it is not installed.</summary>
    (GpakArchive Package, string Version)? Game { get; }

    string Language { get; }

    /// <summary>Merges the phone's edits (<see cref="NotesMerge"/>) into the notes of a campaign and returns all of them.</summary>
    Task<Dictionary<long, CatNotes>> MergeNotesAsync(string saveKey, IReadOnlyList<NotesEdit> edits, CancellationToken ct);
}

/// <summary>
/// Serves paired phones on the home network. Off until <see cref="Start"/>. All traffic is TLS; a phone recognises the
/// computer by its certificate's fingerprint, the computer recognises a phone by its token. It can only read what
/// <see cref="ISyncSource"/> offers and change notes; it has no way to write a save or name a file on the disk.
/// </summary>
public sealed class SyncServer(SyncIdentity identity, ISyncSource source, Action<Exception>? log = null, TimeProvider? time = null) : IDisposable
{
    public const int DefaultPort = Wire.DefaultPort;
    private const int MaxConnections = 8;
    private static readonly TimeSpan Idle = TimeSpan.FromSeconds(60);
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly SemaphoreSlim _slots = new(MaxConnections, MaxConnections);
    private CancellationTokenSource? _stop;
    private TcpListener? _listener;
    private UdpClient? _finder;

    public bool IsRunning => _stop is not null;

    /// <summary>The port listened on, while running.</summary>
    public int Port { get; private set; }

    /// <exception cref="SocketException">The port is taken.</exception>
    public void Start(int port = DefaultPort, IPAddress? address = null)
    {
        if (IsRunning)
        {
            return;
        }

        var listener = new TcpListener(address ?? IPAddress.Any, port);
        UdpClient finder;
        try
        {
            listener.Start();
            Port = ((IPEndPoint)listener.LocalEndpoint).Port;
            finder = new UdpClient(new IPEndPoint(address ?? IPAddress.Any, Port));
        }
        catch (SocketException)
        {
            listener.Dispose();
            throw;
        }

        _listener = listener;
        _finder = finder;
        _stop = new CancellationTokenSource();
        _ = AcceptAsync(listener, _stop.Token);
        _ = AnswerFindersAsync(finder, _stop.Token);
    }

    public void Stop()
    {
        _stop?.Cancel();
        _stop?.Dispose();
        _stop = null;
        _listener?.Dispose();
        _finder?.Dispose();
        _listener = null;
        _finder = null;
        identity.StopPairing();
    }

    /// <summary>The link for the QR code; starts a new pairing.</summary>
    public PairingLink NewPairingLink() => new(LocalAddresses(), Port, identity.Fingerprint, identity.StartPairing(_time.GetUtcNow()));

    /// <summary>This computer's addresses on the home network, those with a gateway (the real network) first.</summary>
    public static IReadOnlyList<string> LocalAddresses() =>
        [.. NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .Select(n => n.GetIPProperties())
            .OrderByDescending(p => p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))
            .SelectMany(p => p.UnicastAddresses)
            .Select(a => a.Address)
            .Where(a => a.AddressFamily == AddressFamily.InterNetwork && SyncIdentity.IsLocalNetwork(a))
            .Select(a => a.ToString())
            .Distinct().Take(4)];

    /// <summary>What a phone broadcasts to find a computer whose address changed: this, then the fingerprint it wants.</summary>
    internal const string FindPrefix = "MEWCATS?";

    private async Task AnswerFindersAsync(UdpClient udp, CancellationToken ct)
    {
        var question = Encoding.ASCII.GetBytes(FindPrefix + identity.Fingerprint);
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var got = await udp.ReceiveAsync(ct).ConfigureAwait(false);
                if (SyncIdentity.IsLocalNetwork(got.RemoteEndPoint.Address) && got.Buffer.AsSpan().SequenceEqual(question))
                {
                    await udp.SendAsync("MEWCATS!"u8.ToArray(), got.RemoteEndPoint, ct).ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
            catch (SocketException)
            {
                // An answer to a phone that already left; Windows reports it on the next receive.
            }
        }
    }

    private async Task AcceptAsync(TcpListener listener, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var client = await listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
                if (client.Client.RemoteEndPoint is not IPEndPoint remote || !SyncIdentity.IsLocalNetwork(remote.Address) || !_slots.Wait(0, CancellationToken.None))
                {
                    client.Dispose();
                    continue;
                }

                _ = ServeAsync(client, ct);
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
            catch (SocketException ex)
            {
                log?.Invoke(ex);
            }
        }
    }

    private async Task ServeAsync(TcpClient client, CancellationToken stop)
    {
        try
        {
            using var owned = client;
            client.NoDelay = true;
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(stop);
            cts.CancelAfter(Idle);
            await using var tls = new SslStream(client.GetStream());
            await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
            {
                ServerCertificate = identity.Certificate,
                EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
            }, cts.Token).ConfigureAwait(false);
            while (true)
            {
                cts.CancelAfter(Idle);

                if (await Wire.ReadAsync(tls, SyncJson.Default.SyncRequest, Wire.MaxRequest, cts.Token).ConfigureAwait(false) is not { } request)
                {
                    return;
                }

                var (response, body) = await AnswerSafelyAsync(request, cts.Token).ConfigureAwait(false);
                cts.CancelAfter(Idle);
                await Wire.WriteAsync(tls, response with { BodyLength = body?.Length ?? 0 }, SyncJson.Default.SyncResponse, body, cts.Token).ConfigureAwait(false);
                if (response.NotPaired)
                {
                    return;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or AuthenticationException or JsonException or InvalidDataException or ObjectDisposedException or SocketException)
        {
            // The phone went away or is not one of ours: nothing to do about it here.
        }
        finally
        {
            _slots.Release();
        }
    }

    private async Task<(SyncResponse, byte[]?)> AnswerSafelyAsync(SyncRequest request, CancellationToken ct)
    {
        try
        {
            return await AnswerAsync(request, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            log?.Invoke(ex);
            return (new SyncResponse { Error = "The computer could not answer; its log says why." }, null);
        }
    }

    private async Task<(SyncResponse, byte[]?)> AnswerAsync(SyncRequest request, CancellationToken ct)
    {
        if (request.Op == SyncOp.Pair)
        {
            return identity.Pair(request.Code, request.DeviceName, _time.GetUtcNow()) is { } token
                ? (new SyncResponse { Token = token, ComputerName = Environment.MachineName }, null)
                : (new SyncResponse { NotPaired = true, Error = "This code no longer works. Show a new one on the computer." }, null);
        }

        if (identity.Find(request.Token) is null)
        {
            return (new SyncResponse { NotPaired = true, Error = "This phone is not paired with the computer." }, null);
        }

        if (request.Op == SyncOp.Notes)
        {
            return request.SaveKey is { } key
                ? (new SyncResponse { Notes = await source.MergeNotesAsync(key, request.Edits ?? [], ct).ConfigureAwait(false) }, null)
                : (new SyncResponse { Error = "No save given." }, null);
        }

        if (await source.SaveAsync(ct).ConfigureAwait(false) is not { } save)
        {
            return (new SyncResponse { Error = "No save is open on the computer." }, null);
        }

        switch (request.Op)
        {
            case SyncOp.Status:
                return (new SyncResponse { Status = new SyncStatus(save.Key, save.Version, source.Game?.Version, source.Language) }, null);
            case SyncOp.Save:
                return (new SyncResponse { Status = new SyncStatus(save.Key, save.Version, source.Game?.Version, source.Language) }, save.Data);
            case SyncOp.GameFiles when source.Game is { } game:
                return (new SyncResponse { GameFiles = Offered(game.Package, game.Version, save.Voices).ToDictionary(StringComparer.Ordinal) }, null);
            case SyncOp.GameFile when source.Game is { } game && request.Name is { } name:
                return Offered(game.Package, game.Version, save.Voices).ContainsKey(name)
                    ? (new SyncResponse(), game.Package.Read(name))
                    : (new SyncResponse { Error = "The phone does not need that file." }, null);
            default:
                return (new SyncResponse { Error = "Mewgenics was not found on the computer." }, null);
        }
    }

    private readonly Lock _offerLock = new();
    private (string Key, IReadOnlyDictionary<string, long> Files)? _offer;

    private IReadOnlyDictionary<string, long> Offered(GpakArchive package, string version, IReadOnlyList<string> voices)
    {
        var key = version + "|" + string.Join('|', voices.Order(StringComparer.Ordinal));
        lock (_offerLock)
        {
            if (_offer is not { } o || o.Key != key)
            {
                _offer = o = (key, PhoneGameData.Select(package, voices));
            }

            return o.Files;
        }
    }

    public void Dispose()
    {
        Stop();
        _slots.Dispose();
    }
}
