using System.Net.Sockets;
using System.Security.Cryptography;
using CatManager.GameData;
using CatManager.Infrastructure;
using CatManager.SaveParser;
using CatManager.Sync;
using Microsoft.Extensions.Logging;

namespace CatManager.WPF.Services;

/// <summary>
/// Shares the open save with the user's paired phones while "phone sync" is on in Settings (off by default). See
/// <see cref="SyncServer"/> for what a phone can and cannot do. The certificate and the list of phones are kept in the
/// app's data folder, encrypted for this Windows user.
/// </summary>
public sealed partial class PhoneSyncService : ISyncSource, IDisposable
{
    private readonly ColonyService _colony;
    private readonly SettingsService _settings;
    private readonly ILogger<PhoneSyncService> _logger;
    private readonly System.Windows.Threading.Dispatcher _ui = System.Windows.Application.Current.Dispatcher;
    private readonly SemaphoreSlim _copying = new(1, 1);
    private SyncIdentity? _identity;
    private SyncServer? _server;
    private (object Colony, SharedSave Save)? _shared;
    private (string Path, string Version, GpakArchive Package)? _game;

    public PhoneSyncService(ColonyService colony, SettingsService settings, ILogger<PhoneSyncService> logger)
    {
        _colony = colony;
        _settings = settings;
        _logger = logger;
    }

    private static string IdentityFile => Path.Combine(AppPaths.DataDirectory, "phones.dat");

    public bool IsRunning => _server?.IsRunning == true;

    /// <summary>Why sync could not be switched on; null when all is well.</summary>
    public string? Error { get; private set; }

    public IReadOnlyList<PairedPhone> Phones => _identity?.Phones ?? [];

    /// <summary>A phone was paired or removed, or sync went on or off. Raised on the UI thread.</summary>
    public event EventHandler? Changed;

    /// <summary>Starts sharing if the user has it switched on.</summary>
    public void StartIfEnabled()
    {
        if (_settings.Current.PhoneSync)
        {
            Start();
        }
    }

    public void SetEnabled(bool on)
    {
        _settings.Update(s => s with { PhoneSync = on });
        if (on)
        {
            Start();
        }
        else
        {
            _server?.Stop();
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void Start()
    {
        Error = null;
        try
        {
            if (_identity is null)
            {
                _identity = new SyncIdentity(ReadIdentity(), WriteIdentity);
                _identity.PhonesChanged += (_, _) => _ui.BeginInvoke(() => Changed?.Invoke(this, EventArgs.Empty));
                _server = new SyncServer(_identity, this, LogFailed);
            }

            _server!.Start();
        }
        catch (SocketException ex)
        {
            LogFailed(ex);
            Error = $"Another program uses port {SyncServer.DefaultPort}. Is Cat Manager open twice?";
        }
        catch (Exception ex) when (ex is CryptographicException or IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            LogFailed(ex);
            Error = $"Phone sync could not start: {ex.Message}";
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The link for a new QR code; null while sync is off.</summary>
    public PairingLink? NewPairingLink() => IsRunning ? _server!.NewPairingLink() : null;

    public void Remove(PairedPhone phone)
    {
        ArgumentNullException.ThrowIfNull(phone);
        _identity?.Remove(phone.Id);
    }

    private static byte[]? ReadIdentity() =>
        File.Exists(IdentityFile) ? ProtectedData.Unprotect(File.ReadAllBytes(IdentityFile), null, DataProtectionScope.CurrentUser) : null;

    private static void WriteIdentity(byte[] data)
    {
        Directory.CreateDirectory(AppPaths.DataDirectory);
        var tmp = IdentityFile + ".tmp";
        File.WriteAllBytes(tmp, ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser));
        File.Move(tmp, IdentityFile, overwrite: true);
    }

    string ISyncSource.Language => _settings.Current.GameTextLanguage;

    (GpakArchive Package, string Version)? ISyncSource.Game
    {
        get
        {
            if (GameCatalogService.ResolvePackagePath(_settings.Current) is not { } path || !File.Exists(path))
            {
                return null;
            }

            var info = new FileInfo(path);
            var version = $"{info.Length:x}-{info.LastWriteTimeUtc.Ticks:x}";
            if (_game is not { } g || g.Path != path || g.Version != version)
            {
                _game = g = (path, version, GpakArchive.Open(path));
            }

            return (g.Package, g.Version);
        }
    }

    async Task<SharedSave?> ISyncSource.SaveAsync(CancellationToken ct)
    {
        await _copying.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var (colony, path) = await _ui.InvokeAsync(() => (_colony.Colony, _colony.SavePath), System.Windows.Threading.DispatcherPriority.Normal, ct);
            if (colony is null || path is null)
            {
                return null;
            }

            // One copy per load of the save: the phone shows what the computer shows.
            if (_shared is not { } s || !ReferenceEquals(s.Colony, colony))
            {
                using var copy = await SaveWorkingCopy.CreateAsync(path, ct: ct).ConfigureAwait(false);
                var data = await copy.ToSingleFileAsync(ct).ConfigureAwait(false);
                var voices = colony.Snapshot.Cats.Values.Select(c => c.Appearance.Voice).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                _shared = s = (colony, new SharedSave(AppPaths.SaveKey(path), Convert.ToHexString(SHA256.HashData(data)), data, voices));
            }

            return s.Save;
        }
        finally
        {
            _copying.Release();
        }
    }

    Task<Dictionary<long, CatNotes>> ISyncSource.MergeNotesAsync(string saveKey, IReadOnlyList<NotesEdit> edits, CancellationToken ct) =>
        _ui.InvokeAsync(() => _colony.MergeFromPhoneAsync(saveKey, edits, ct)).Task.Unwrap();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Phone sync")]
    private partial void LogFailed(Exception ex);

    public void Dispose()
    {
        _server?.Dispose();
        _identity?.Dispose();
        _copying.Dispose();
    }
}
