using System.IO.Compression;
using CatManager.GameData;
using CatManager.GameData.CatArt;

namespace CatManager.Tests;

/// <summary>Damaged or hostile input must become a handled error, never a crash or an unbounded allocation.</summary>
public class HardeningTests
{
    [Fact]
    public void Gon_nested_too_deeply_is_a_format_error_not_a_stack_overflow()
    {
        var deep = "a " + new string('[', 100_000) + new string(']', 100_000);
        Assert.Throws<FormatException>(() => GonParser.Parse(deep));

        var ok = "a " + new string('[', 50) + new string(']', 50);
        Assert.NotNull(GonParser.Parse(ok));
    }

    [Fact]
    public void Zlib_output_over_the_limit_is_refused()
    {
        var packed = Pack(new byte[1_000_000]); // a megabyte of zeros packs to about a kilobyte
        Assert.Throws<InvalidDataException>(() => BoundedInflate.Zlib(packed, 0, packed.Length, 1000, "test"));
        Assert.Equal(1_000_000, BoundedInflate.Zlib(packed, 0, packed.Length, 1_000_000, "test").Length);
    }

    [Fact]
    public void Zlib_range_outside_the_buffer_is_refused()
    {
        Assert.Throws<InvalidDataException>(() => BoundedInflate.Zlib(new byte[10], 8, 5, 100, "test"));
    }

    [Fact]
    public void Png_chunk_longer_than_the_file_is_reported_as_damaged()
    {
        byte[] png =
        [
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
            0xFF, 0xFF, 0xFF, 0xF0, (byte)'I', (byte)'H', (byte)'D', (byte)'R', 0, 0, 0, 0,
        ];
        Assert.Throws<InvalidDataException>(() => PalettePng.ReadRows(png));
    }

    private static byte[] Pack(byte[] data)
    {
        using var ms = new MemoryStream();
        using (var z = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true))
        {
            z.Write(data);
        }

        return ms.ToArray();
    }
}
