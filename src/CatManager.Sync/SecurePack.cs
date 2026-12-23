using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CatManager.Sync;

/// <summary>
/// One encrypted file holding many named entries: how the phone keeps game data, the save and the notes. Nothing in it,
/// not even an entry's name, can be read without the key, and a changed or damaged file is refused.
/// <para>
/// Layout: magic (8), salt (32), index offset (8), then per entry nonce (12) + AES-256-GCM ciphertext + tag (16), and
/// last the index in the same form. The file's key is derived (HKDF-SHA256) from the caller's key and the salt, so every
/// written file has a key of its own; each entry is bound to its name.
/// </para>
/// There is deliberately no method that writes an entry out as a file.
/// </summary>
public sealed class SecurePack
{
    private static readonly byte[] Magic = "MCMPACK1"u8.ToArray();
    private const int SaltSize = 32, NonceSize = 12, TagSize = 16, HeaderSize = 8 + SaltSize + 8;
    private const string IndexName = "\0index";
    public const int KeySize = 32;

    /// <summary>Largest entry accepted; the biggest game file kept is about 10 MB.</summary>
    public const int MaxEntryBytes = 256 << 20;

    private sealed record Slot(long Offset, int Length);

    private readonly string _path;
    private readonly byte[] _fileKey;
    private readonly Dictionary<string, Slot> _index;

    private SecurePack(string path, byte[] fileKey, Dictionary<string, Slot> index)
    {
        _path = path;
        _fileKey = fileKey;
        _index = index;
    }

    public IReadOnlyCollection<string> Names => _index.Keys;

    public bool Contains(string name) => _index.ContainsKey(name);

    /// <summary>The size of an entry's data in bytes.</summary>
    public int Size(string name) => _index[name].Length;

    /// <summary>A new random key for <see cref="Write"/>.</summary>
    public static byte[] NewKey() => RandomNumberGenerator.GetBytes(KeySize);

    /// <summary>
    /// Writes a pack in place of the one at <paramref name="path"/>. The old file stays intact until the new one is
    /// complete, so an interrupted sync loses nothing. Entries are read one at a time.
    /// </summary>
    public static void Write(string path, byte[] key, IEnumerable<KeyValuePair<string, Func<byte[]>>> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        // The entries are at hand and the file is written synchronously, so this never waits.
        WriteAsync(path, key, entries.ToAsyncEnumerable().Select(e => (e.Key, e.Value()))).GetAwaiter().GetResult();
    }

    /// <summary><see cref="Write"/> for entries that arrive over the network: only one is in memory at a time.</summary>
    public static async Task WriteAsync(string path, byte[] key, IAsyncEnumerable<(string Name, byte[] Data)> entries)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(entries);
        var full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var fileKey = Derive(key, salt);
        var tmp = full + ".new";
        try
        {
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                fs.Write(new byte[HeaderSize]);
                var index = new Dictionary<string, Slot>(StringComparer.Ordinal);
                await foreach (var (name, data) in entries.ConfigureAwait(false))
                {
                    if (data.Length > MaxEntryBytes)
                    {
                        throw new InvalidDataException($"'{name}' is too large to keep.");
                    }

                    if (!index.TryAdd(name, new Slot(fs.Position, data.Length)))
                    {
                        throw new ArgumentException($"'{name}' is given twice.", nameof(entries));
                    }

                    Seal(fs, fileKey, name, data);
                }

                var indexAt = fs.Position;
                Seal(fs, fileKey, IndexName, JsonSerializer.SerializeToUtf8Bytes(
                    index.ToDictionary(i => i.Key, i => new[] { i.Value.Offset, i.Value.Length }, StringComparer.Ordinal), SyncJson.Default.DictionaryStringInt64Array));
                fs.Position = 0;
                fs.Write(Magic);
                fs.Write(salt);
                var at = new byte[8];
                BinaryPrimitives.WriteInt64LittleEndian(at, indexAt);
                fs.Write(at);
                fs.Flush(flushToDisk: true);
            }

            File.Move(tmp, full, overwrite: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(fileKey);
            File.Delete(tmp);
        }
    }

    /// <exception cref="CryptographicException">Wrong key, or the file was changed.</exception>
    /// <exception cref="InvalidDataException">Not a pack.</exception>
    public static SecurePack Open(string path, ReadOnlySpan<byte> key)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        var header = new byte[HeaderSize];
        if (fs.ReadAtLeast(header, HeaderSize, throwOnEndOfStream: false) < HeaderSize || !header.AsSpan(0, 8).SequenceEqual(Magic))
        {
            throw new InvalidDataException("Not a Cat Manager data file.");
        }

        var at = BinaryPrimitives.ReadInt64LittleEndian(header.AsSpan(8 + SaltSize));
        var length = fs.Length - at - NonceSize - TagSize;
        if (at < HeaderSize || length is < 0 or > MaxEntryBytes)
        {
            throw new InvalidDataException("The Cat Manager data file is damaged.");
        }

        var fileKey = Derive(key, header.AsSpan(8, SaltSize));
        var raw = JsonSerializer.Deserialize(Unseal(fs, fileKey, IndexName, new Slot(at, (int)length)), SyncJson.Default.DictionaryStringInt64Array)!;
        return new SecurePack(path, fileKey, raw.ToDictionary(i => i.Key, i => new Slot(i.Value[0], (int)i.Value[1]), StringComparer.Ordinal));
    }

    /// <summary>An entry's data, decrypted into memory.</summary>
    public byte[] Read(string name)
    {
        if (!_index.TryGetValue(name, out var slot))
        {
            throw new KeyNotFoundException($"No entry '{name}'.");
        }

        using var fs = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        return Unseal(fs, _fileKey, name, slot);
    }

    private static byte[] Derive(ReadOnlySpan<byte> key, ReadOnlySpan<byte> salt)
    {
        if (key.Length != KeySize)
        {
            throw new ArgumentException($"The key must be {KeySize} bytes.", nameof(key));
        }

        var derived = new byte[KeySize];
        HKDF.DeriveKey(HashAlgorithmName.SHA256, key, derived, salt, "CatManager pack"u8);
        return derived;
    }

    private static void Seal(FileStream fs, byte[] fileKey, string name, byte[] data)
    {
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var cipher = new byte[data.Length];
        var tag = new byte[TagSize];
        using var aes = new AesGcm(fileKey, TagSize);
        aes.Encrypt(nonce, data, cipher, tag, Encoding.UTF8.GetBytes(name));
        fs.Write(nonce);
        fs.Write(cipher);
        fs.Write(tag);
    }

    private static byte[] Unseal(FileStream fs, byte[] fileKey, string name, Slot slot)
    {
        var sealedData = new byte[NonceSize + slot.Length + TagSize];
        fs.Position = slot.Offset;
        fs.ReadExactly(sealedData);
        var data = new byte[slot.Length];
        using var aes = new AesGcm(fileKey, TagSize);
        aes.Decrypt(sealedData.AsSpan(0, NonceSize), sealedData.AsSpan(NonceSize, slot.Length), sealedData.AsSpan(NonceSize + slot.Length), data, Encoding.UTF8.GetBytes(name));
        return data;
    }
}
