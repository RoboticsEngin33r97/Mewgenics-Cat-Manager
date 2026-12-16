using System.Buffers.Binary;
using System.Text;

namespace CatManager.Parser.Tests.Support;

/// <summary>Little-endian writer for building synthetic save structures in tests.</summary>
internal sealed class LeWriter
{
    private readonly List<byte> _bytes = [];

    private LeWriter Put(int size, Action<byte[]> write)
    {
        var b = new byte[size];
        write(b);
        _bytes.AddRange(b);
        return this;
    }

    public LeWriter U8(byte v) { _bytes.Add(v); return this; }
    public LeWriter Bool(bool v) => U8((byte)(v ? 1 : 0));
    public LeWriter I32(int v) => Put(4, b => BinaryPrimitives.WriteInt32LittleEndian(b, v));
    public LeWriter U32(uint v) => Put(4, b => BinaryPrimitives.WriteUInt32LittleEndian(b, v));
    public LeWriter I64(long v) => Put(8, b => BinaryPrimitives.WriteInt64LittleEndian(b, v));
    public LeWriter U64(ulong v) => Put(8, b => BinaryPrimitives.WriteUInt64LittleEndian(b, v));
    public LeWriter F64(double v) => Put(8, b => BinaryPrimitives.WriteDoubleLittleEndian(b, v));
    public LeWriter Bytes(byte[] b) { _bytes.AddRange(b); return this; }

    public LeWriter Str(string s)
    {
        var b = Encoding.UTF8.GetBytes(s);
        return U64((ulong)b.Length).Bytes(b);
    }

    public LeWriter WStr(string s) => U64((ulong)s.Length).Bytes(Encoding.Unicode.GetBytes(s));

    public byte[] ToArray() => [.. _bytes];
}
