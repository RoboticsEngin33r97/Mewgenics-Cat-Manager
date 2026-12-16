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

    private GpakArchive(string path, Dictionary<string, (long, uint)> entries)
    {
        Path = path;
        _entries = entries;
    }

    public string Path { get; }
    public IReadOnlyCollection<string> EntryNames => _entries.Keys;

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

    public bool Contains(string name) => _entries.ContainsKey(name);

    public byte[] Read(string name)
    {
        if (!_entries.TryGetValue(name, out var e))
        {
            throw new KeyNotFoundException($"gpak has no entry '{name}'");
        }

        using var fs = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        fs.Seek(e.Offset, SeekOrigin.Begin);
        var buffer = new byte[e.Size];
        fs.ReadExactly(buffer);
        return buffer;
    }

    public string ReadText(string name) => Encoding.UTF8.GetString(Read(name)).TrimStart('\uFEFF');
}
