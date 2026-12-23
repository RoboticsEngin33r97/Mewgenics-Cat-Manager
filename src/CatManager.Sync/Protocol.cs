using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CatManager.Sync;

/// <summary>What the phone asks. Every request but <see cref="Pair"/> carries the token given when pairing.</summary>
public enum SyncOp
{
    Pair,
    Status,
    Save,
    GameFiles,
    GameFile,
    Notes,
}

public sealed record SyncRequest(SyncOp Op)
{
    public string? Token { get; init; }

    /// <summary>Pair: the one-time code from the QR code, and what to call the phone in the computer's list.</summary>
    public string? Code { get; init; }
    public string? DeviceName { get; init; }

    /// <summary>GameFile: the entry wanted.</summary>
    public string? Name { get; init; }

    /// <summary>Notes: the campaign and the cats edited on the phone.</summary>
    public string? SaveKey { get; init; }
    public IReadOnlyList<NotesEdit>? Edits { get; init; }
}

/// <summary>An edit on the phone: the version both devices had, and the phone's version now.</summary>
public sealed record NotesEdit(long Cat, CatNotes Common, CatNotes Phone);

/// <summary>What the computer has open. <paramref name="SaveVersion"/> and <paramref name="GameVersion"/> change with the content.</summary>
public sealed record SyncStatus(string SaveKey, string SaveVersion, string? GameVersion, string Language);

public sealed record SyncResponse
{
    /// <summary>Why the request failed, in words for the user; null when it worked.</summary>
    public string? Error { get; init; }

    /// <summary>The computer no longer knows this phone.</summary>
    public bool NotPaired { get; init; }
    public string? Token { get; init; }
    public string? ComputerName { get; init; }
    public SyncStatus? Status { get; init; }
    public Dictionary<string, long>? GameFiles { get; init; }
    public Dictionary<long, CatNotes>? Notes { get; init; }

    /// <summary>How many bytes of file content follow this answer.</summary>
    public int BodyLength { get; init; }
}

[JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(SyncRequest))]
[JsonSerializable(typeof(SyncResponse))]
[JsonSerializable(typeof(Dictionary<string, long[]>))]
[JsonSerializable(typeof(SyncIdentityData))]
[JsonSerializable(typeof(PhoneState))]
internal sealed partial class SyncJson : JsonSerializerContext;

/// <summary>Messages on the wire: a 4-byte little-endian length, then JSON; a response may be followed by raw bytes.</summary>
internal static class Wire
{
    public const int DefaultPort = 47821;
    public const int MaxRequest = 8 << 20;
    public const int MaxResponse = 32 << 20;

    public static async Task WriteAsync<T>(Stream stream, T message, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> type, byte[]? body, CancellationToken ct)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(message, type);
        var framed = new byte[4 + json.Length];
        BinaryPrimitives.WriteInt32LittleEndian(framed, json.Length);
        json.CopyTo(framed, 4);
        await stream.WriteAsync(framed, ct).ConfigureAwait(false);
        if (body is { Length: > 0 })
        {
            await stream.WriteAsync(body, ct).ConfigureAwait(false);
        }

        await stream.FlushAsync(ct).ConfigureAwait(false);
    }

    /// <summary>The next message; null when the other side closed the connection between messages.</summary>
    public static async Task<T?> ReadAsync<T>(Stream stream, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> type, int max, CancellationToken ct)
        where T : class
    {
        var head = new byte[4];
        var got = await stream.ReadAtLeastAsync(head, 4, throwOnEndOfStream: false, ct).ConfigureAwait(false);
        if (got == 0)
        {
            return null;
        }

        if (got < 4)
        {
            throw new EndOfStreamException();
        }

        var length = BinaryPrimitives.ReadInt32LittleEndian(head);
        if (length <= 0 || length > max)
        {
            throw new InvalidDataException("Unexpected message length.");
        }

        var json = new byte[length];
        await stream.ReadExactlyAsync(json, ct).ConfigureAwait(false);
        return JsonSerializer.Deserialize(json, type) ?? throw new InvalidDataException("Empty message.");
    }
}

/// <summary>
/// What the QR code holds: where the computer is, the fingerprint of its certificate (so no other machine can pose as
/// it) and a code that works once, for a few minutes.
/// </summary>
public sealed record PairingLink(IReadOnlyList<string> Hosts, int Port, string Fingerprint, string Code)
{
    public const string Scheme = "mewcats";

    public override string ToString() =>
        $"{Scheme}://pair?h={string.Join(',', Hosts)}&p={Port.ToString(System.Globalization.CultureInfo.InvariantCulture)}&f={Fingerprint}&c={Code}";

    /// <summary>Reads a link; null when it is not one of ours.</summary>
    public static PairingLink? Parse(string? text)
    {
        if (!Uri.TryCreate(text?.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Scheme || uri.Host != "pair")
        {
            return null;
        }

        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var part in uri.Query.TrimStart('?').Split('&'))
        {
            var eq = part.IndexOf('=', StringComparison.Ordinal);
            if (eq > 0)
            {
                values[part[..eq]] = Uri.UnescapeDataString(part[(eq + 1)..]);
            }
        }

        return values.TryGetValue("h", out var h) && values.TryGetValue("p", out var p) && values.TryGetValue("f", out var f) && values.TryGetValue("c", out var c)
            && int.TryParse(p, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var port) && port is > 0 and <= 65535
            && f.Length == 64 && c.Length > 0 && h.Split(',', StringSplitOptions.RemoveEmptyEntries) is { Length: > 0 } hosts
            ? new PairingLink(hosts, port, f, c)
            : null;
    }
}
