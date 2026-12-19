using System.Buffers.Binary;
using CatManager.SaveParser.Binary;
using K4os.Compression.LZ4;

namespace CatManager.SaveParser.Records;

/// <summary>
/// Unwraps a <c>cats.data</c> blob: <c>u32 uncompressed size</c> followed by one raw LZ4 block ("A").
/// A second framing with an extra <c>u32 compressed size</c> ("B") has been reported by other tools;
/// it is tried only when "A" fails, and the framing used is recorded on the cat.
/// </summary>
public static class CatBlobDecoder
{
    /// <summary>Generous cap; real records are ~1 KB.</summary>
    public const int MaxUncompressedSize = 1 << 20;

    /// <summary>Decompresses one cat blob. Sizes are checked before anything is allocated.</summary>
    public static (byte[] Data, string Framing) Decode(byte[] blob)
    {
        ArgumentNullException.ThrowIfNull(blob);
        if (blob.Length < 5)
        {
            throw new SaveFormatException("cat blob", 0, $"only {blob.Length} bytes");
        }

        var size = BinaryPrimitives.ReadInt32LittleEndian(blob);
        if (size <= 0 || size > MaxUncompressedSize)
        {
            throw new SaveFormatException("cat blob", 0, $"implausible uncompressed size {size}");
        }

        var dst = new byte[size];
        if (LZ4Codec.Decode(blob, 4, blob.Length - 4, dst, 0, size) == size)
        {
            return (dst, "A");
        }

        if (blob.Length >= 9)
        {
            var compressed = BinaryPrimitives.ReadInt32LittleEndian(blob.AsSpan(4));
            if (compressed > 0 && compressed <= blob.Length - 8
                && LZ4Codec.Decode(blob, 8, compressed, dst, 0, size) == size)
            {
                return (dst, "B");
            }
        }

        throw new SaveFormatException("cat blob", 4, "LZ4 block did not decode to the declared size");
    }
}
