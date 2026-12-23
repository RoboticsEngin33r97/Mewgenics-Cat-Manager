// gpak index layout from MewTree src/build_tree.py (MIT, Copyright (c) 2026 MewTree authors).
using System.Text;

namespace CatManager.GameData;

/// <summary>
/// Read-only access to the game's resources.gpak: <c>u32 count</c>, then count × { u16 name length, UTF-8 name,
/// u32 size }, then the entry data back to back in index order. Only the requested entries are read.
/// </summary>
public sealed class GpakArchive
{
    private readonly Dictionary<string, (long Offset, uint Size)> _entries;

    private readonly Func<string, byte[]>? _read;

    private GpakArchive(string path, Dictionary<string, (long, uint)> entries, Func<string, byte[]>? read = null)
    {
        Path = path;
        _entries = entries;
        _read = read;
    }

    /// <summary>
    /// The same view over entries kept somewhere other than a resources.gpak (the phone's encrypted copy).
    /// </summary>
    /// <param name="source">What to call the source in messages.</param>
    /// <param name="sizes">Every entry and its size.</param>
    /// <param name="read">Reads an entry's bytes.</param>
    public static GpakArchive Over(string source, IEnumerable<KeyValuePair<string, long>> sizes, Func<string, byte[]> read)
    {
        ArgumentNullException.ThrowIfNull(sizes);
        ArgumentNullException.ThrowIfNull(read);
        return new GpakArchive(source, sizes.ToDictionary(s => s.Key, s => (0L, checked((uint)s.Value)), StringComparer.Ordinal), read);
    }

    public string Path { get; }
    public IReadOnlyCollection<string> EntryNames => _entries.Keys;

    /// <summary>Reads the archive's index (names and sizes only, not the data).</summary>
    /// <param name="path">Path of the game's <c>resources.gpak</c>.</param>
    /// <exception cref="InvalidDataException">The index is implausible or points past the end of the file.</exception>
    /// <exception cref="EndOfStreamException">The file ends inside the index.</exception>
    public static GpakArchive Open(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var br = new BinaryReader(fs, Encoding.UTF8);
        var count = br.ReadUInt32();
        if (count > 1_000_000)
        {
            throw new InvalidDataException($"gpak declares {count} entries; not a resources.gpak?");
        }

        var index = new List<(string Name, uint Size)>((int)count);
        for (var i = 0; i < count; i++)
        {
            var len = br.ReadUInt16();
            index.Add((Encoding.UTF8.GetString(br.ReadBytes(len)), br.ReadUInt32()));
        }

        var entries = new Dictionary<string, (long, uint)>(StringComparer.Ordinal);
        var offset = fs.Position;
        foreach (var (name, size) in index)
        {
            entries[name] = (offset, size);
            offset += size;
        }

        if (offset > fs.Length)
        {
            throw new InvalidDataException("gpak index points past the end of the file");
        }

        return new GpakArchive(path, entries);
    }

    /// <summary>True when the archive has an entry with exactly this name.</summary>
    public bool Contains(string name) => _entries.ContainsKey(name);

    /// <summary>The size of an entry in bytes.</summary>
    public long Size(string name) => _entries.TryGetValue(name, out var e) ? e.Size : throw new KeyNotFoundException($"gpak has no entry '{name}'");

    /// <summary>Largest single entry read into memory; the biggest real entry is far smaller.</summary>
    public const uint MaxEntryBytes = 1u << 30;

    /// <summary>Reads one entry's bytes. The file is reopened for each read, with full sharing, so the game is never blocked.</summary>
    /// <param name="name">Entry name as stored in the index, e.g. <c>data/classes/classes.gon</c>.</param>
    /// <exception cref="KeyNotFoundException">The archive has no such entry.</exception>
    /// <exception cref="InvalidDataException">The entry is larger than <see cref="MaxEntryBytes"/>.</exception>
    public byte[] Read(string name)
    {
        if (!_entries.TryGetValue(name, out var e))
        {
            throw new KeyNotFoundException($"gpak has no entry '{name}'");
        }

        if (_read is not null)
        {
            return _read(name);
        }

        if (e.Size > MaxEntryBytes)
        {
            throw new InvalidDataException($"gpak entry '{name}' declares {e.Size} bytes");
        }

        using var fs = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        fs.Seek(e.Offset, SeekOrigin.Begin);
        var buffer = new byte[e.Size];
        fs.ReadExactly(buffer);
        return buffer;
    }

    /// <summary>Reads an entry as UTF-8 text without a leading byte-order mark.</summary>
    public string ReadText(string name) => Encoding.UTF8.GetString(Read(name)).TrimStart('\uFEFF');
}
