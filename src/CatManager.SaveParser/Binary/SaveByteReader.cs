using System.Buffers.Binary;
using System.Text;

namespace CatManager.SaveParser.Binary;

/// <summary>
/// Sequential little-endian reader over a byte buffer. Every read is bounds-checked and names the
/// field it reads, so a format mismatch reports exactly where it happened instead of returning garbage.
/// </summary>
public sealed class SaveByteReader
{
    /// <summary>Upper bound for length-prefixed strings; real ids and names are far shorter.</summary>
    public const int MaxStringBytes = 4096;

    private readonly byte[] _buffer;

    /// <summary>Starts reading <paramref name="buffer"/> at <paramref name="start"/>. The buffer is not copied.</summary>
    public SaveByteReader(byte[] buffer, int start = 0)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        _buffer = buffer;
        Position = start;
    }

    public int Position { get; private set; }
    public int Length => _buffer.Length;
    public int Remaining => _buffer.Length - Position;
    public bool AtEnd => Position == _buffer.Length;

    private ReadOnlySpan<byte> Take(int count, string field)
    {
        if (count < 0 || count > Remaining)
        {
            throw new SaveFormatException(field, Position, $"needs {count} bytes, {Remaining} left");
        }

        var span = _buffer.AsSpan(Position, count);
        Position += count;
        return span;
    }

    /// <summary>Reads one byte.</summary>
    public byte ReadByte(string field) => Take(1, field)[0];

    /// <summary>A C++ bool: one byte, 0 or 1. Other values are a format error.</summary>
    public bool ReadBool(string field)
    {
        var at = Position;
        var b = ReadByte(field);
        return b switch
        {
            0 => false,
            1 => true,
            _ => throw new SaveFormatException(field, at, $"bool has value {b}"),
        };
    }

    /// <summary>Reads a little-endian signed 32-bit integer.</summary>
    public int ReadInt32(string field) => BinaryPrimitives.ReadInt32LittleEndian(Take(4, field));
    /// <summary>Reads a little-endian unsigned 32-bit integer.</summary>
    public uint ReadUInt32(string field) => BinaryPrimitives.ReadUInt32LittleEndian(Take(4, field));
    /// <summary>Reads a little-endian signed 64-bit integer.</summary>
    public long ReadInt64(string field) => BinaryPrimitives.ReadInt64LittleEndian(Take(8, field));
    /// <summary>Reads a little-endian unsigned 64-bit integer.</summary>
    public ulong ReadUInt64(string field) => BinaryPrimitives.ReadUInt64LittleEndian(Take(8, field));
    /// <summary>Reads a little-endian IEEE 754 double.</summary>
    public double ReadDouble(string field) => BinaryPrimitives.ReadDoubleLittleEndian(Take(8, field));

    /// <summary>Fills <paramref name="destination"/> with consecutive 32-bit integers.</summary>
    public void ReadInt32s(string field, Span<int> destination)
    {
        for (var i = 0; i < destination.Length; i++)
        {
            destination[i] = ReadInt32(field);
        }
    }

    /// <summary>Count-prefixed length that must fit in the remaining buffer when multiplied by the element size.</summary>
    public int ReadCount64(string field, int elementSize, int max)
    {
        var at = Position;
        var n = ReadUInt64(field);
        if (n > (ulong)max || n * (ulong)elementSize > (ulong)Remaining)
        {
            throw new SaveFormatException(field, at, $"implausible count {n}");
        }

        return (int)n;
    }

    /// <summary>String as u64 byte length + UTF-8 bytes (no terminator).</summary>
    public string ReadString(string field)
    {
        var at = Position;
        var n = ReadUInt64(field);
        if (n > MaxStringBytes)
        {
            throw new SaveFormatException(field, at, $"string length {n} exceeds {MaxStringBytes}");
        }

        return Encoding.UTF8.GetString(Take((int)n, field));
    }

    /// <summary>Wide string as u64 character count + UTF-16LE characters.</summary>
    public string ReadWideString(string field)
    {
        var at = Position;
        var n = ReadUInt64(field);
        if (n > MaxStringBytes / 2)
        {
            throw new SaveFormatException(field, at, $"wide string length {n} exceeds {MaxStringBytes / 2}");
        }

        return Encoding.Unicode.GetString(Take((int)n * 2, field));
    }

    /// <summary>Skips bytes that are known to exist but are not interpreted.</summary>
    public void Skip(int count, string field) => Take(count, field);

    /// <summary>Copies the next <paramref name="count"/> bytes.</summary>
    public byte[] ReadBytes(int count, string field) => Take(count, field).ToArray();

    /// <summary>Moves to an absolute position inside the buffer.</summary>
    public void Seek(int position)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(position);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(position, _buffer.Length);
        Position = position;
    }

    /// <summary>Fails when bytes are left over, so an unknown extension of a record is reported instead of ignored.</summary>
    public void ExpectEnd(string structure)
    {
        if (!AtEnd)
        {
            throw new SaveFormatException(structure, Position, $"{Remaining} bytes left after the last known field");
        }
    }
}
