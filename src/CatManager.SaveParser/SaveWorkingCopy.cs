using System.Security.Cryptography;
using CatManager.Core.Save;

namespace CatManager.SaveParser;

/// <summary>
/// A private temporary copy of a save (plus its SQLite -wal file if present). The original is opened
/// read-only with full sharing, so the game is never blocked or modified. A copy is accepted only when neither the
/// database nor its -wal file changed while they were read and no rollback journal exists (the game is not mid-write).
/// </summary>
public sealed class SaveWorkingCopy : IDisposable
{
    private SaveWorkingCopy(string directory, string databasePath, bool hasWal, SaveFileInfo info)
    {
        Directory = directory;
        DatabasePath = databasePath;
        HasWal = hasWal;
        Info = info;
    }

    public string Directory { get; }
    public string DatabasePath { get; }
    public bool HasWal { get; }
    public SaveFileInfo Info { get; }

    /// <summary>Makes a private copy of the save that is consistent (the game was not writing it). Retries up to <paramref name="attempts"/> times, <paramref name="retryDelay"/> apart (default 0.5 s).</summary>
    public static async Task<SaveWorkingCopy> CreateAsync(string savePath, int attempts = 5, TimeSpan? retryDelay = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(savePath);
        var full = Path.GetFullPath(savePath);
        if (!File.Exists(full))
        {
            throw new FileNotFoundException("Save file not found.", full);
        }

        var delay = retryDelay ?? TimeSpan.FromMilliseconds(500);
        Exception? last = null;
        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var copy = await TryCreateAsync(full, ct).ConfigureAwait(false);
                if (copy is not null)
                {
                    return copy;
                }

                last = new SaveUnstableException($"The save changed while it was being copied: {full}");
            }
            catch (IOException ex)
            {
                last = ex;
            }

            await Task.Delay(delay, ct).ConfigureAwait(false);
        }

        throw new SaveUnstableException($"Could not get a stable copy of {full} after {attempts} attempts. Is the game writing it?", last!);
    }

    /// <summary>What a file looked like at one moment: whether it existed, its length and its last write time.</summary>
    internal readonly record struct FileState(bool Exists, long Length, DateTime LastWriteUtc)
    {
        /// <summary>The file's state now; all default values when it does not exist.</summary>
        public static FileState Of(string path)
        {
            var info = new FileInfo(path);
            info.Refresh();
            return info.Exists ? new FileState(true, info.Length, info.LastWriteTimeUtc) : default;
        }
    }

    /// <summary>The database, its write-ahead log and its rollback journal at one moment.</summary>
    internal readonly record struct SaveState(FileState Main, FileState Wal, FileState Journal)
    {
        /// <summary>The state of the database, its -wal file and its -journal file now.</summary>
        public static SaveState Of(string full) => new(FileState.Of(full), FileState.Of(full + "-wal"), FileState.Of(full + "-journal"));
    }

    /// <summary>
    /// A copy is consistent only when nothing changed while it was read: the database and its -wal file have the same
    /// existence, length and write time before and after, the bytes read match those lengths, and no rollback journal
    /// existed at either moment (the game was not mid-write). A WAL that changed while being read could pair the database
    /// with half of a transaction's frames, so it is checked exactly like the database.
    /// </summary>
    internal static bool IsStable(SaveState before, SaveState after, long mainRead, long? walRead) =>
        !before.Journal.Exists && !after.Journal.Exists
        && before.Main.Exists && before.Main == after.Main && mainRead == after.Main.Length
        && before.Wal == after.Wal
        && (after.Wal.Exists ? walRead == after.Wal.Length : walRead is null);

    private static readonly AsyncLocal<Func<string, Task>?> AfterRead = new();

    /// <summary>Test hook, per async flow: runs between reading the files and checking them again.</summary>
    internal static Func<string, Task>? AfterReadForTests { get => AfterRead.Value; set => AfterRead.Value = value; }

    /// <summary>
    /// Largest save (database or -wal file) that is copied. Real saves are a few megabytes; the cap stops a wrongly
    /// chosen or hostile file from being read into memory whole.
    /// </summary>
    public const long MaxFileBytes = 512L << 20;

    /// <summary>
    /// One attempt at a consistent copy: reads the database and its -wal file into memory, checks that nothing changed
    /// meanwhile (<see cref="IsStable"/>) and writes them to a new private folder under the user's temp folder.
    /// </summary>
    /// <returns>The copy, or <c>null</c> when the save changed while it was read (the caller retries).</returns>
    /// <exception cref="InvalidDataException">The database or its -wal file is larger than <see cref="MaxFileBytes"/>.</exception>
    private static async Task<SaveWorkingCopy?> TryCreateAsync(string full, CancellationToken ct)
    {
        var before = SaveState.Of(full);
        if (before.Journal.Exists)
        {
            return null;
        }

        if (before.Main.Length > MaxFileBytes || before.Wal.Length > MaxFileBytes)
        {
            throw new InvalidDataException($"{full} is larger than {MaxFileBytes >> 20} MB; this is not a Mewgenics save.");
        }

        var main = await ReadSharedAsync(full, ct).ConfigureAwait(false);
        var wal = before.Wal.Exists ? await ReadSharedOrNullAsync(full + "-wal", ct).ConfigureAwait(false) : null;
        if (AfterReadForTests is { } hook)
        {
            await hook(full).ConfigureAwait(false);
        }

        var after = SaveState.Of(full);
        if (!IsStable(before, after, main.Length, wal?.LongLength))
        {
            return null;
        }

        var dir = Path.Combine(Path.GetTempPath(), "CatManager", "save-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(dir);
        var db = Path.Combine(dir, "save.sqlite");
        await File.WriteAllBytesAsync(db, main, ct).ConfigureAwait(false);
        if (wal is { Length: > 0 })
        {
            await File.WriteAllBytesAsync(db + "-wal", wal, ct).ConfigureAwait(false);
        }

        var info = new SaveFileInfo(full, main.Length, new DateTimeOffset(after.Main.LastWriteUtc, TimeSpan.Zero), Convert.ToHexString(SHA256.HashData(main)));
        return new SaveWorkingCopy(dir, db, wal is { Length: > 0 }, info);
    }

    /// <summary>The file's bytes, or null when it vanished between the check and the read (the state check then fails).</summary>
    private static async Task<byte[]?> ReadSharedOrNullAsync(string path, CancellationToken ct)
    {
        try
        {
            return await ReadSharedAsync(path, ct).ConfigureAwait(false);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    private static async Task<byte[]> ReadSharedAsync(string path, CancellationToken ct)
    {
        await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 81920, useAsync: true);
        using var ms = new MemoryStream();
        await fs.CopyToAsync(ms, ct).ConfigureAwait(false);
        return ms.ToArray();
    }

    /// <summary>
    /// The save as the bytes of one database file: the write-ahead log is folded into this private copy first. For
    /// handing the save to the phone app; the original is not touched.
    /// </summary>
    public async Task<byte[]> ToSingleFileAsync(CancellationToken ct = default)
    {
        if (HasWal)
        {
            var builder = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = DatabasePath, Mode = Microsoft.Data.Sqlite.SqliteOpenMode.ReadWrite, Pooling = false };
            await using var c = new Microsoft.Data.Sqlite.SqliteConnection(builder.ToString());
            await c.OpenAsync(ct).ConfigureAwait(false);
            await using var cmd = c.CreateCommand();
            cmd.CommandText = "PRAGMA journal_mode = DELETE";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        return await File.ReadAllBytesAsync(DatabasePath, ct).ConfigureAwait(false);
    }

    /// <summary>Deletes the private copy. Failures are ignored: the OS cleans the temp folder later.</summary>
    public void Dispose()
    {
        try
        {
            System.IO.Directory.Delete(Directory, recursive: true);
        }
        catch (IOException)
        {
            // Temp files may still be held briefly by SQLite; the OS temp cleanup will take them.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

/// <summary>The save kept changing (or was mid-write) while it was being copied.</summary>
public sealed class SaveUnstableException : IOException
{
    public SaveUnstableException()
    {
    }

    public SaveUnstableException(string message)
        : base(message)
    {
    }

    public SaveUnstableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
