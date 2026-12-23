using System.Security.Cryptography;
using System.Text.Json;
using CatManager.GameData;

namespace CatManager.Sync;

/// <summary>The computer a phone is paired with.</summary>
public sealed record PairedComputer(string Name, IReadOnlyList<string> Hosts, int Port, string Fingerprint, string Token);

/// <summary>A cat's notes on the phone: as both devices last had them, and as they are on the phone now.</summary>
public sealed record PhoneNotes(CatNotes Common, CatNotes Mine);

/// <summary>A campaign kept on the phone: the save's bytes, and its notes by cat id.</summary>
public sealed record PhoneSave(string Version, byte[] Data, Dictionary<long, PhoneNotes> Notes, DateTimeOffset SyncedUtc);

internal sealed record PhoneState(PairedComputer? Computer, string? OpenSave, string? GameVersion, string Language, Dictionary<string, PhoneSave> Saves, bool KeepGameData = false);

public enum SyncOutcome
{
    /// <summary>Phone and computer agree.</summary>
    Synced,

    /// <summary>The computer cannot be reached; the phone goes on with what it has.</summary>
    Offline,

    NotPaired,
}

/// <summary>Progress of the first, large sync.</summary>
public sealed record SyncProgress(int FilesDone, int FilesTotal, long BytesDone, long BytesTotal);

/// <summary>
/// Everything the phone keeps, in two encrypted files (<see cref="SecurePack"/>) in the app's private folder: the game's
/// files, which change rarely, and the saves with their notes. Works without the computer.
/// </summary>
public sealed class PhoneLibrary : IDisposable
{
    private const string StateEntry = "state";
    private readonly string _gameFile, _stateFile;
    private readonly byte[] _key;
    private readonly TimeProvider _time;
    private readonly SemaphoreSlim _syncing = new(1, 1);
    private readonly Lock _lock = new();
    private PhoneState _state;
    private SecurePack? _game;

    /// <param name="folder">The app's private folder (on Android the one left out of backups).</param>
    /// <param name="key">The 32-byte key, itself kept by the phone's key store.</param>
    /// <param name="time">The clock; the system's by default.</param>
    public PhoneLibrary(string folder, byte[] key, TimeProvider? time = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentNullException.ThrowIfNull(key);
        _gameFile = Path.Combine(folder, "g.bin");
        _stateFile = Path.Combine(folder, "s.bin");
        _key = [.. key];
        _time = time ?? TimeProvider.System;
        Directory.CreateDirectory(folder);
        File.Delete(_gameFile + ".next"); // left by an app that was closed while fetching
        _game = TryOpen(_gameFile);
        var state = TryOpen(_stateFile);
        _state = state is null ? new PhoneState(null, null, null, "en", [])
            : JsonSerializer.Deserialize(state.Read(StateEntry), SyncJson.Default.PhoneState)!;
    }

    /// <summary>Null when missing or unreadable with this key: the phone then starts empty and fetches it again.</summary>
    private SecurePack? TryOpen(string path)
    {
        try
        {
            return File.Exists(path) ? SecurePack.Open(path, _key) : null;
        }
        catch (Exception ex) when (ex is CryptographicException or InvalidDataException)
        {
            return null;
        }
    }

    public PairedComputer? Computer => State.Computer;

    public string Language => State.Language;

    /// <summary>
    /// The user lets the phone keep the game's files, so that cats move and sound away from home. Off until chosen;
    /// switching it off deletes them.
    /// </summary>
    public bool KeepGameData
    {
        get => State.KeepGameData;
        set
        {
            Change(s => s with { KeepGameData = value });
            if (!value)
            {
                DeleteGameData();
            }
        }
    }

    /// <summary>Which version of the game the phone's files are from; null without them.</summary>
    public string? GameVersion => State.GameVersion;

    /// <summary>The campaign shown, and the others kept.</summary>
    public string? OpenSave => State.OpenSave;
    public IReadOnlyCollection<string> SaveKeys => State.Saves.Keys;

    public PhoneSave? Save(string key) => State.Saves.GetValueOrDefault(key);

    private PhoneState State
    {
        get
        {
            lock (_lock)
            {
                return _state;
            }
        }
    }

    /// <summary>The game's files, decrypted into memory one at a time as they are asked for; null before the first sync.</summary>
    public GpakArchive? Game
    {
        get
        {
            lock (_lock)
            {
                return _game is { } g ? GpakArchive.Over("the phone's copy", g.Names.Select(n => KeyValuePair.Create(n, (long)g.Size(n))), ReadGameFile) : null;
            }
        }
    }

    /// <summary>Reads from the current file, so a view handed out before a sync goes on working after it.</summary>
    private byte[] ReadGameFile(string name)
    {
        lock (_lock)
        {
            return _game is { } g ? g.Read(name) : throw new KeyNotFoundException("The game's files are not on the phone.");
        }
    }

    /// <summary>The notes of a cat as the phone shows them.</summary>
    public CatNotes Notes(string saveKey, long cat) => Save(saveKey)?.Notes.GetValueOrDefault(cat)?.Mine ?? CatNotes.Empty;

    /// <summary>Edits a cat's notes. Kept at once; the computer gets it at the next sync.</summary>
    public void Edit(string saveKey, long cat, CatNotes notes)
    {
        ArgumentNullException.ThrowIfNull(notes);
        Change(s => s.Saves.TryGetValue(saveKey, out var save)
            ? s with { Saves = With(s.Saves, saveKey, save with { Notes = With(save.Notes, cat, new PhoneNotes(save.Notes.GetValueOrDefault(cat)?.Common ?? CatNotes.Empty, notes)) }) }
            : throw new KeyNotFoundException("That save is not on the phone."));
    }

    /// <summary>
    /// Saves what the user typed over notes that were shown as <paramref name="shown"/>. When a sync brought other notes in
    /// the meantime, both are kept, as between phone and computer.
    /// </summary>
    /// <returns>The notes as they are now.</returns>
    public CatNotes Edit(string saveKey, long cat, CatNotes shown, CatNotes typed)
    {
        lock (_lock)
        {
            var now = Notes(saveKey, cat);
            var next = NotesMerge.Merge(shown, now, typed);
            if (!next.SameAs(now))
            {
                Edit(saveKey, cat, next);
            }

            return next;
        }
    }

    /// <summary>Every tag used in a save, the most used first.</summary>
    public IReadOnlyList<string> Tags(string saveKey) =>
        [.. (Save(saveKey)?.Notes ?? []).Values.SelectMany(n => n.Mine.Tags).GroupBy(t => t, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase).Select(g => g.First())];

    /// <summary>Edits not yet on the computer.</summary>
    public int PendingEdits => State.Saves.Values.Sum(s => s.Notes.Values.Count(n => !n.Mine.SameAs(n.Common)));

    private void Change(Func<PhoneState, PhoneState> change)
    {
        lock (_lock)
        {
            var next = change(_state);
            SecurePack.Write(_stateFile, _key, [KeyValuePair.Create<string, Func<byte[]>>(StateEntry, () => JsonSerializer.SerializeToUtf8Bytes(next, SyncJson.Default.PhoneState))]);
            _state = next;
        }
    }

    private static Dictionary<TKey, TValue> With<TKey, TValue>(Dictionary<TKey, TValue> d, TKey key, TValue value)
        where TKey : notnull => new(d) { [key] = value };

    /// <summary>Pairs with the computer of a scanned link.</summary>
    /// <returns>False when the computer could not be reached.</returns>
    /// <exception cref="SyncRefusedException">The code was used or is too old.</exception>
    public async Task<bool> PairAsync(PairingLink link, string deviceName, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(link);
        await using var client = await SyncClient.ConnectAsync(link.Hosts, link.Port, link.Fingerprint, ct).ConfigureAwait(false);
        if (client is null)
        {
            return false;
        }

        var (r, _) = await client.AskAsync(new SyncRequest(SyncOp.Pair) { Code = link.Code, DeviceName = deviceName }, ct).ConfigureAwait(false);
        Change(s => s with { Computer = new PairedComputer(r.ComputerName ?? "Computer", [client.Host, .. link.Hosts.Where(h => h != client.Host)], link.Port, link.Fingerprint, r.Token!) });
        return true;
    }

    /// <summary>
    /// Sends the phone's edits, then fetches what changed. The phone keeps working with its old copy until each part is
    /// complete, so losing the network midway is harmless.
    /// </summary>
    public async Task<SyncOutcome> SyncAsync(IProgress<SyncProgress>? progress = null, CancellationToken ct = default)
    {
        await _syncing.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (Computer is not { } pc)
            {
                return SyncOutcome.NotPaired;
            }

            var client = await SyncClient.ConnectAsync(pc.Hosts, pc.Port, pc.Fingerprint, ct).ConfigureAwait(false);
            if (client is null && await SyncClient.FindAsync(pc.Port, pc.Fingerprint, ct: ct).ConfigureAwait(false) is { } found
                && (client = await SyncClient.ConnectAsync([found], pc.Port, pc.Fingerprint, ct).ConfigureAwait(false)) is not null)
            {
                Change(s => s with { Computer = pc with { Hosts = [found, .. pc.Hosts.Where(h => h != found).Take(3)] } });
            }

            if (client is null)
            {
                return SyncOutcome.Offline;
            }

            await using (client)
            {
                await SyncWithAsync(client, pc.Token, progress, ct).ConfigureAwait(false);
            }

            return SyncOutcome.Synced;
        }
        catch (Exception ex) when (ex is EndOfStreamException or System.Net.Sockets.SocketException || ex.GetType() == typeof(IOException))
        {
            return SyncOutcome.Offline;
        }
        catch (SyncRefusedException ex) when (ex.NotPaired)
        {
            return SyncOutcome.NotPaired;
        }
        finally
        {
            _syncing.Release();
        }
    }

    private async Task SyncWithAsync(SyncClient client, string token, IProgress<SyncProgress>? progress, CancellationToken ct)
    {
        // Edits first, also those of campaigns the computer does not have open: they are what cannot be fetched again.
        foreach (var key in State.Saves.Keys)
        {
            await SyncNotesAsync(client, token, key, ct).ConfigureAwait(false);
        }

        var status = (await client.AskAsync(new SyncRequest(SyncOp.Status) { Token = token }, ct).ConfigureAwait(false)).Response.Status!;
        if (Save(status.SaveKey)?.Version != status.SaveVersion)
        {
            var (r, data) = await client.AskAsync(new SyncRequest(SyncOp.Save) { Token = token }, ct).ConfigureAwait(false);
            status = r.Status!;
            Change(s => s with { Saves = With(s.Saves, status.SaveKey, new PhoneSave(status.SaveVersion, data, s.Saves.GetValueOrDefault(status.SaveKey)?.Notes ?? [], _time.GetUtcNow())) });
            await SyncNotesAsync(client, token, status.SaveKey, ct).ConfigureAwait(false);
        }

        if (status.GameVersion is not null && KeepGameData)
        {
            await SyncGameAsync(client, token, status.GameVersion, progress, ct).ConfigureAwait(false);
        }

        var now = _time.GetUtcNow();
        Change(s => s with
        {
            OpenSave = status.SaveKey,
            Language = status.Language,
            Saves = With(s.Saves, status.SaveKey, s.Saves[status.SaveKey] with { SyncedUtc = now }),
        });
    }

    private async Task SyncNotesAsync(SyncClient client, string token, string key, CancellationToken ct)
    {
        var sent = State.Saves[key].Notes;
        var edits = sent.Where(n => !n.Value.Mine.SameAs(n.Value.Common)).Select(n => new NotesEdit(n.Key, n.Value.Common, n.Value.Mine)).ToList();
        var theirs = (await client.AskAsync(new SyncRequest(SyncOp.Notes) { Token = token, SaveKey = key, Edits = edits }, ct).ConfigureAwait(false)).Response.Notes ?? [];
        Change(s =>
        {
            var save = s.Saves[key];
            var merged = theirs.ToDictionary(n => n.Key, n => new PhoneNotes(n.Value, n.Value));

            // A note edited on the phone while the computer was answering must survive the answer.
            foreach (var (cat, now) in save.Notes)
            {
                var before = sent.GetValueOrDefault(cat)?.Mine ?? CatNotes.Empty;
                if (!now.Mine.SameAs(before))
                {
                    var common = merged.GetValueOrDefault(cat)?.Common ?? CatNotes.Empty;
                    merged[cat] = new PhoneNotes(common, NotesMerge.Merge(before, common, now.Mine));
                }
            }

            return s with { Saves = With(s.Saves, key, save with { Notes = merged }) };
        });
    }

    private async Task SyncGameAsync(SyncClient client, string token, string version, IProgress<SyncProgress>? progress, CancellationToken ct)
    {
        var files = (await client.AskAsync(new SyncRequest(SyncOp.GameFiles) { Token = token }, ct).ConfigureAwait(false)).Response.GameFiles ?? [];
        SecurePack? old;
        lock (_lock)
        {
            old = _state.GameVersion == version ? _game : null;
        }

        var missing = files.Where(f => old?.Contains(f.Key) != true).ToDictionary(StringComparer.Ordinal);
        if (old is not null && missing.Count == 0)
        {
            return;
        }

        // Written as it arrives, one file in memory at a time. When the network goes away midway, what came is kept and
        // the next sync asks only for the rest. Sounds of another campaign's cats stay: the phone may show that one next.
        // The sounds come last, so that cats can be drawn after the first part.
        long done = 0, total = missing.Values.Sum();
        var count = 0;
        Exception? lost = null;
        async IAsyncEnumerable<(string, byte[])> Entries()
        {
            foreach (var name in old?.Names ?? [])
            {
                yield return (name, old!.Read(name));
            }

            foreach (var name in missing.Keys.OrderBy(n => n.StartsWith("audio/", StringComparison.Ordinal)).ThenBy(n => n, StringComparer.Ordinal))
            {
                byte[] body;
                try
                {
                    body = (await client.AskAsync(new SyncRequest(SyncOp.GameFile) { Token = token, Name = name }, ct).ConfigureAwait(false)).Body;
                }
                catch (Exception ex) when (ex is IOException or OperationCanceledException or SyncRefusedException)
                {
                    lost = ex; // ends the list, not the file: what came is kept
                    yield break;
                }

                done += body.LongLength;
                count++;
                progress?.Report(new SyncProgress(count, missing.Count, done, total));
                yield return (name, body);
            }
        }

        var next = _gameFile + ".next";
        await SecurePack.WriteAsync(next, _key, Entries()).ConfigureAwait(false);
        if (count > 0)
        {
            lock (_lock)
            {
                File.Move(next, _gameFile, overwrite: true);
                _game = SecurePack.Open(_gameFile, _key);
            }

            Change(s => s with { GameVersion = version });
        }

        File.Delete(next);
        if (lost is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(lost);
        }
    }

    /// <summary>Deletes the game's files from the phone; cats are then shown without pictures until the next sync.</summary>
    public void DeleteGameData()
    {
        lock (_lock)
        {
            _game = null;
            File.Delete(_gameFile);
        }

        Change(s => s with { GameVersion = null });
    }

    public void Dispose() => _syncing.Dispose();
}
