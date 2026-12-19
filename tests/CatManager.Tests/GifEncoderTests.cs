using CatManager.GameData.Imaging;
using Xunit;

namespace CatManager.Tests;

public class GifEncoderTests
{
    /// <summary>A decoded GIF: size, loop count, and per frame the delay, the transparent index and the RGBA pixels.</summary>
    private sealed record Decoded(int Width, int Height, int? Loops, List<(int Delay, int Disposal, byte[] Rgba)> Frames);

    // A small independent GIF89a decoder (spec: header, global table, extensions, image data with LZW).
    private static Decoded Decode(byte[] gif)
    {
        Assert.Equal("GIF89a", System.Text.Encoding.ASCII.GetString(gif, 0, 6));
        var w = BitConverter.ToUInt16(gif, 6);
        var h = BitConverter.ToUInt16(gif, 8);
        var flags = gif[10];
        var pos = 13;
        var table = Array.Empty<byte>();
        if ((flags & 0x80) != 0)
        {
            var n = 3 * (1 << ((flags & 7) + 1));
            table = gif[pos..(pos + n)];
            pos += n;
        }

        int? loops = null;
        var frames = new List<(int, int, byte[])>();
        int delay = 0, disposal = 0, transparentIndex = -1;
        while (true)
        {
            var b = gif[pos++];
            if (b == 0x3B)
            {
                break;
            }

            if (b == 0x21)
            {
                var label = gif[pos++];
                var data = Blocks(gif, ref pos);
                if (label == 0xF9)
                {
                    disposal = (data[0] >> 2) & 7;
                    transparentIndex = (data[0] & 1) != 0 ? data[3] : -1;
                    delay = BitConverter.ToUInt16(data, 1);
                }
                else if (label == 0xFF && System.Text.Encoding.ASCII.GetString(data, 0, 11) == "NETSCAPE2.0")
                {
                    loops = BitConverter.ToUInt16(data, 12); // 11 bytes of id, then the sub-block [1, loops lo, loops hi]
                }

                continue;
            }

            Assert.Equal(0x2C, b);
            Assert.Equal(w, BitConverter.ToUInt16(gif, pos + 4));
            Assert.Equal(h, BitConverter.ToUInt16(gif, pos + 6));
            Assert.Equal(0, gif[pos + 8] & 0x80); // no local table
            pos += 9;
            var minCode = gif[pos++];
            var indices = Lzw(Blocks(gif, ref pos), minCode, w * h);
            var rgba = new byte[w * h * 4];
            for (var i = 0; i < indices.Length; i++)
            {
                var k = indices[i];
                if (k == transparentIndex)
                {
                    continue;
                }

                rgba[(i * 4) + 0] = table[k * 3];
                rgba[(i * 4) + 1] = table[(k * 3) + 1];
                rgba[(i * 4) + 2] = table[(k * 3) + 2];
                rgba[(i * 4) + 3] = 255;
            }

            frames.Add((delay, disposal, rgba));
        }

        return new Decoded(w, h, loops, frames);
    }

    private static byte[] Blocks(byte[] gif, ref int pos)
    {
        var all = new List<byte>();
        for (int n; (n = gif[pos++]) != 0; pos += n)
        {
            all.AddRange(gif.AsSpan(pos, n).ToArray());
        }

        return [.. all];
    }

    private static byte[] Lzw(byte[] data, int minCode, int count)
    {
        var clear = 1 << minCode;
        var end = clear + 1;
        var dict = new List<byte[]>();
        void Reset()
        {
            dict.Clear();
            for (var i = 0; i < clear; i++)
            {
                dict.Add([(byte)i]);
            }

            dict.Add([]);
            dict.Add([]);
        }

        Reset();
        var size = minCode + 1;
        var output = new List<byte>(count);
        byte[]? prev = null;
        var bit = 0;
        while (bit + size <= data.Length * 8)
        {
            var code = 0;
            for (var i = 0; i < size; i++, bit++)
            {
                code |= ((data[bit >> 3] >> (bit & 7)) & 1) << i;
            }

            if (code == clear)
            {
                Reset();
                size = minCode + 1;
                prev = null;
                continue;
            }

            if (code == end)
            {
                break;
            }

            byte[] entry;
            if (code < dict.Count)
            {
                entry = dict[code];
                if (prev is not null && dict.Count < 4096)
                {
                    dict.Add([.. prev, entry[0]]);
                }
            }
            else
            {
                Assert.Equal(dict.Count, code); // the only code allowed beyond the table: prev + prev[0]
                entry = [.. prev!, prev![0]];
                dict.Add(entry);
            }

            output.AddRange(entry);
            prev = entry;
            if (dict.Count == (1 << size) && size < 12)
            {
                size++;
            }
        }

        Assert.Equal(count, output.Count);
        return [.. output];
    }

    private static byte[] Solid(int w, int h, Func<int, int, (byte R, byte G, byte B, byte A)> color)
    {
        var px = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var (r, g, b, a) = color(x, y);
                var o = ((y * w) + x) * 4;
                (px[o], px[o + 1], px[o + 2], px[o + 3]) = (b, g, r, a);
            }
        }

        return px;
    }

    private static byte[] Encode(int w, int h, params GifFrame[] frames)
    {
        using var ms = new MemoryStream();
        GifEncoder.Write(ms, w, h, frames);
        return ms.ToArray();
    }

    [Fact]
    public void Few_colours_round_trip_exactly_with_loop_delays_and_full_frame_disposal()
    {
        var red = Solid(5, 3, (x, y) => (255, 0, 0, 255));
        var mixed = Solid(5, 3, (x, y) => x < 2 ? ((byte)0, (byte)128, (byte)255, (byte)255) : ((byte)10, (byte)20, (byte)30, (byte)255));

        var gif = Decode(Encode(5, 3, new GifFrame(red, 4), new GifFrame(mixed, 7)));

        Assert.Equal((5, 3, 0), (gif.Width, gif.Height, gif.Loops));
        Assert.Equal([4, 7], gif.Frames.Select(f => f.Delay));
        Assert.All(gif.Frames, f => Assert.Equal(2, f.Disposal));
        Assert.Equal([255, 0, 0, 255], gif.Frames[0].Rgba[..4]);
        Assert.Equal([0, 128, 255, 255], gif.Frames[1].Rgba[..4]);
        Assert.Equal([10, 20, 30, 255], gif.Frames[1].Rgba[^4..]);
    }

    [Fact]
    public void Half_transparent_pixels_become_the_transparent_colour()
    {
        var px = Solid(4, 1, (x, y) => (200, 100, 50, (byte)(x * 80))); // alpha 0, 80, 160, 240

        var rgba = Decode(Encode(4, 1, new GifFrame(px, 5))).Frames[0].Rgba;

        Assert.Equal([0, 0, 255, 255], new[] { rgba[3], rgba[7], rgba[11], rgba[15] });
        Assert.Equal([200, 100, 50], rgba[8..11]);
    }

    [Fact]
    public void Long_varied_pictures_with_up_to_256_colours_round_trip_exactly()
    {
        // 300 × 200 pixels in 240 colours, in a pattern that keeps the LZW table filling up: forces 12-bit codes and table resets.
        static (byte, byte, byte, byte) C(int x, int y)
        {
            var k = ((x * 7) + (y * 13) + (x * y % 11)) % 240;
            return ((byte)(k * 17 % 256), (byte)(k * 5), (byte)(255 - k), 255);
        }

        var px = Solid(300, 200, C);
        var rgba = Decode(Encode(300, 200, new GifFrame(px, 3), new GifFrame(px, 3))).Frames[1].Rgba;

        for (var i = 0; i < rgba.Length; i += 4)
        {
            Assert.Equal((px[i + 2], px[i + 1], px[i]), (rgba[i], rgba[i + 1], rgba[i + 2]));
        }
    }

    [Fact]
    public void Thousands_of_colours_are_reduced_with_a_small_average_error()
    {
        // A smooth two-colour gradient like the photo backgrounds, plus a hue sweep: far more than 256 colours.
        var px = Solid(256, 128, (x, y) => ((byte)x, (byte)(y * 2), (byte)(255 - x), 255));

        var rgba = Decode(Encode(256, 128, new GifFrame(px, 3))).Frames[0].Rgba;

        double total = 0;
        var worst = 0;
        for (var i = 0; i < rgba.Length; i += 4)
        {
            var e = Math.Abs(rgba[i] - px[i + 2]) + Math.Abs(rgba[i + 1] - px[i + 1]) + Math.Abs(rgba[i + 2] - px[i]);
            total += e;
            worst = Math.Max(worst, e);
        }

        var mean = total / (rgba.Length / 4);
        Assert.True(mean <= 12, $"mean colour error {mean:0.0}");
        Assert.True(worst <= 48, $"worst colour error {worst}");
    }

    [Fact]
    public void Delays_follow_the_game_speed_and_never_drop_under_two_hundredths()
    {
        Assert.Equal(1, GifEncoder.StepFor(30));
        Assert.Equal(2, GifEncoder.StepFor(60));
        Assert.Equal(1, GifEncoder.StepFor(50));

        var d = GifEncoder.Delays(30, 1, 30); // one second at 30 fps
        Assert.Equal(100, d.Sum());
        Assert.All(d, x => Assert.InRange(x, 3, 4));
        Assert.All(GifEncoder.Delays(10, 1, 200), x => Assert.True(x >= GifEncoder.MinDelay));
    }

    [Fact]
    public void Bad_input_is_refused()
    {
        Assert.Throws<ArgumentException>(() => Encode(2, 2));
        Assert.Throws<ArgumentException>(() => Encode(2, 2, new GifFrame(new byte[3], 5)));
        Assert.Throws<ArgumentOutOfRangeException>(() => Encode(0, 2, new GifFrame([], 5)));
    }
}
