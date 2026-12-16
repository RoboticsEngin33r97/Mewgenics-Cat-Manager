using System.Security.Cryptography;
using CatManager.Core.Save;

namespace CatManager.SaveParser;

/// <summary>
/// A private temporary copy of a save (plus its SQLite -wal file if present). The original is opened
/// read-only with full sharing, so the game is never blocked or modified. A copy is accepted only when the
/// file did not change while it was being read and no rollback journal exists (the game is not mid-write).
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

    private static async Task<SaveWorkingCopy?> TryCreateAsync(string full, CancellationToken ct)
    {
        if (File.Exists(full + "-journal"))
        {
            return null;
        }

        var before = new FileInfo(full);
        var main = await ReadSharedAsync(full, ct).ConfigureAwait(false);
        var walPath = full + "-wal";
        var wal = File.Exists(walPath) ? await ReadSharedAsync(walPath, ct).ConfigureAwait(false) : null;
        var after = new FileInfo(full);
        if (before.Length != after.Length || before.LastWriteTimeUtc != after.LastWriteTimeUtc || main.Length != after.Length)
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

        var info = new SaveFileInfo(full, main.Length, new DateTimeOffset(after.LastWriteTimeUtc, TimeSpan.Zero), Convert.ToHexString(SHA256.HashData(main)));
        return new SaveWorkingCopy(dir, db, wal is { Length: > 0 }, info);
    }

    private static async Task<byte[]> ReadSharedAsync(string path, CancellationToken ct)
    {
        await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 81920, useAsync: true);
        using var ms = new MemoryStream();
        await fs.CopyToAsync(ms, ct).ConfigureAwait(false);
        return ms.ToArray();
    }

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
