using CatManager.Parser.Tests.Support;
using CatManager.SaveParser.Binary;

namespace CatManager.Parser.Tests;

public class ByteReaderTests
{
    [Fact]
    public void Reads_strings_and_numbers_in_order()
    {
        var r = new SaveByteReader(new LeWriter().U32(19).Str("Hello").WStr("Kät").F64(0.5).I64(-1).ToArray());
        Assert.Equal(19u, r.ReadUInt32("v"));
        Assert.Equal("Hello", r.ReadString("s"));
        Assert.Equal("Kät", r.ReadWideString("w"));
        Assert.Equal(0.5, r.ReadDouble("d"));
        Assert.Equal(-1, r.ReadInt64("q"));
        Assert.True(r.AtEnd);
    }

    [Fact]
    public void Reading_past_the_end_names_the_field_and_offset()
    {
        var r = new SaveByteReader([1, 2]);
        var ex = Assert.Throws<SaveFormatException>(() => r.ReadUInt32("level"));
        Assert.Equal("level", ex.Field);
        Assert.Equal(0, ex.Offset);
    }

    [Fact]
    public void Implausible_string_length_is_rejected()
    {
        var r = new SaveByteReader(new LeWriter().U64(1_000_000).ToArray());
        Assert.Throws<SaveFormatException>(() => r.ReadString("name"));
    }

    [Fact]
    public void Bool_other_than_zero_or_one_is_a_format_error()
    {
        Assert.Throws<SaveFormatException>(() => new SaveByteReader([2]).ReadBool("dead"));
    }

    [Fact]
    public void ExpectEnd_fails_when_bytes_remain()
    {
        var r = new SaveByteReader([0, 0, 0, 0, 9]);
        r.ReadUInt32("x");
        Assert.Throws<SaveFormatException>(() => r.ExpectEnd("record"));
    }
}
