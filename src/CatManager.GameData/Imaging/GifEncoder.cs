namespace CatManager.GameData.Imaging;

/// <summary>One frame of an animated GIF: straight (not premultiplied) BGRA pixels, row by row, and how long it shows.</summary>
/// <param name="Bgra">Width × height × 4 bytes: blue, green, red, alpha.</param>
/// <param name="DelayCentiseconds">How long the frame shows, in hundredths of a second (GIF's unit), at least 2.</param>
public sealed record GifFrame(byte[] Bgra, int DelayCentiseconds);

/// <summary>
/// Writes an animated, looping GIF (GIF89a) from BGRA frames of one size. All frames share one palette of up to 256
/// colours, found by median cut over a 6-bit-per-channel histogram of every frame; a pixel more than half transparent
/// becomes the transparent colour. Each frame is a full picture that replaces the previous one (disposal "restore to
/// background"), so transparent backgrounds do not smear. No dithering: it would make the colours shimmer from frame to
/// frame. Written from the GIF89a specification; no external library.
/// </summary>
public static class GifEncoder
{
    /// <summary>GIF caps dimensions at 65 535.</summary>
    public const int MaxSide = 65535;

    /// <summary>Browsers show a delay under 2/100 s as 1/10 s, so frames are never shorter than this.</summary>
    public const int MinDelay = 2;

    private const int Bits = 6;
    private const int Levels = 1 << Bits;

    /// <summary>Encodes the frames into <paramref name="output"/>. Frames must all be <paramref name="width"/> × <paramref name="height"/>.</summary>
    public static void Write(Stream output, int width, int height, IReadOnlyList<GifFrame> frames)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(frames);
        if (width is < 1 or > MaxSide || height is < 1 or > MaxSide)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "A GIF is 1 to 65 535 pixels on each side.");
        }

        if (frames.Count == 0)
        {
            throw new ArgumentException("A GIF needs at least one frame.", nameof(frames));
        }

        var size = (long)width * height * 4;
        if (frames.Any(f => f.Bgra.LongLength != size))
        {
            throw new ArgumentException("Every frame must have width × height × 4 bytes.", nameof(frames));
        }

        var (palette, lookup, transparent) = BuildPalette(frames);
        var tableBits = 1;
        while ((1 << tableBits) < palette.Count + (transparent ? 1 : 0))
        {
            tableBits++;
        }

        var w = new BinaryWriter(output);
        w.Write("GIF89a"u8);
        w.Write((ushort)width);
        w.Write((ushort)height);
        w.Write((byte)(0x80 | ((tableBits - 1) << 4) | (tableBits - 1))); // global colour table of 2^tableBits entries
        w.Write((byte)0); // background colour index
        w.Write((byte)0); // pixel aspect ratio: not given
        var transparentIndex = palette.Count;
        for (var i = 0; i < 1 << tableBits; i++)
        {
            var (r, g, b) = i < palette.Count ? palette[i] : ((byte)0, (byte)0, (byte)0);
            w.Write(r);
            w.Write(g);
            w.Write(b);
        }

        // NETSCAPE2.0 application extension: loop forever.
        w.Write([0x21, 0xFF, 0x0B]);
        w.Write("NETSCAPE2.0"u8);
        w.Write([0x03, 0x01, 0x00, 0x00, 0x00]);

        var indices = new byte[width * height];
        foreach (var frame in frames)
        {
            // Graphic control extension: disposal 2 (restore to background), transparency, delay.
            w.Write([0x21, 0xF9, 0x04]);
            w.Write((byte)((2 << 2) | (transparent ? 1 : 0)));
            w.Write((ushort)Math.Clamp(frame.DelayCentiseconds, MinDelay, ushort.MaxValue));
            w.Write((byte)(transparent ? transparentIndex : 0));
            w.Write((byte)0);

            // Image descriptor: the whole canvas, no local colour table, not interlaced.
            w.Write((byte)0x2C);
            w.Write((ushort)0);
            w.Write((ushort)0);
            w.Write((ushort)width);
            w.Write((ushort)height);
            w.Write((byte)0);

            var px = frame.Bgra;
            for (var i = 0; i < indices.Length; i++)
            {
                var o = i * 4;
                indices[i] = transparent && px[o + 3] < 128 ? (byte)transparentIndex : lookup[Key(px[o + 2], px[o + 1], px[o])];
            }

            var minCodeSize = Math.Max(2, tableBits);
            w.Write((byte)minCodeSize);
            Lzw(w, indices, minCodeSize);
        }

        w.Write((byte)0x3B); // trailer
        w.Flush();
    }

    /// <summary>
    /// Delays in hundredths of a second for <paramref name="count"/> frames shown <paramref name="step"/> animation frames
    /// apart at <paramref name="frameRate"/> frames per second, rounded so the total matches the animation's own length.
    /// </summary>
    public static int[] Delays(int count, int step, double frameRate)
    {
        var per = 100.0 * step / (frameRate > 0 ? frameRate : 30);
        var delays = new int[count];
        var shown = 0.0;
        var written = 0;
        for (var i = 0; i < count; i++)
        {
            shown += per;
            delays[i] = Math.Max(MinDelay, (int)Math.Round(shown) - written);
            written += delays[i];
        }

        return delays;
    }

    /// <summary>The smallest step through an animation of <paramref name="frameRate"/> fps that keeps each GIF frame at least <see cref="MinDelay"/>.</summary>
    public static int StepFor(double frameRate) =>
        frameRate <= 0 ? 1 : Math.Max(1, (int)Math.Ceiling(MinDelay * frameRate / 100.0 - 1e-9));

    private static int Key(byte r, byte g, byte b) => ((r >> (8 - Bits)) << (2 * Bits)) | ((g >> (8 - Bits)) << Bits) | (b >> (8 - Bits));

    /// <summary>Median cut over the histogram of all opaque pixels; returns the palette, the palette index per histogram key, and whether a transparent colour is needed.</summary>
    private static (List<(byte R, byte G, byte B)> Palette, byte[] Lookup, bool Transparent) BuildPalette(IReadOnlyList<GifFrame> frames)
    {
        var bins = Levels * Levels * Levels;
        var count = new long[bins];
        var sumR = new long[bins];
        var sumG = new long[bins];
        var sumB = new long[bins];
        var transparent = false;
        foreach (var f in frames)
        {
            var px = f.Bgra;
            for (var o = 0; o < px.Length; o += 4)
            {
                if (px[o + 3] < 128)
                {
                    transparent = true;
                    continue;
                }

                var k = Key(px[o + 2], px[o + 1], px[o]);
                count[k]++;
                sumR[k] += px[o + 2];
                sumG[k] += px[o + 1];
                sumB[k] += px[o];
            }
        }

        var used = Enumerable.Range(0, bins).Where(k => count[k] > 0).ToArray();
        var lookup = new byte[bins];
        var palette = new List<(byte, byte, byte)>();
        if (used.Length == 0)
        {
            palette.Add((0, 0, 0));
            return (palette, lookup, true);
        }

        var maxColours = transparent ? 255 : 256;
        var boxes = new List<int[]> { used };
        while (boxes.Count < maxColours)
        {
            // Split the box with the widest channel range, weighted by how many pixels it holds.
            var best = -1;
            var bestScore = 0.0;
            var bestChannel = 0;
            for (var i = 0; i < boxes.Count; i++)
            {
                if (boxes[i].Length < 2)
                {
                    continue;
                }

                var (channel, range) = WidestChannel(boxes[i]);
                var score = range * Math.Sqrt(boxes[i].Sum(k => (double)count[k]));
                if (range > 0 && score > bestScore)
                {
                    bestScore = score;
                    best = i;
                    bestChannel = channel;
                }
            }

            if (best < 0)
            {
                break;
            }

            var box = boxes[best].OrderBy(k => Channel(k, bestChannel)).ToArray();
            var half = box.Sum(k => count[k]) / 2.0;
            var cut = 1;
            for (double acc = count[box[0]]; cut < box.Length - 1 && acc + count[box[cut]] <= half; cut++)
            {
                acc += count[box[cut]];
            }

            boxes[best] = box[..cut];
            boxes.Add(box[cut..]);
        }

        foreach (var box in boxes)
        {
            long n = 0, r = 0, g = 0, b = 0;
            foreach (var k in box)
            {
                n += count[k];
                r += sumR[k];
                g += sumG[k];
                b += sumB[k];
                lookup[k] = (byte)palette.Count;
            }

            palette.Add(((byte)(r / n), (byte)(g / n), (byte)(b / n)));
        }

        return (palette, lookup, transparent);

        static int Channel(int k, int c) => (k >> (Bits * (2 - c))) & (Levels - 1);

        static (int Channel, int Range) WidestChannel(int[] box)
        {
            var best = (Channel: 0, Range: -1);
            for (var c = 0; c < 3; c++)
            {
                int lo = Levels, hi = -1;
                foreach (var k in box)
                {
                    var v = Channel(k, c);
                    lo = Math.Min(lo, v);
                    hi = Math.Max(hi, v);
                }

                if (hi - lo > best.Range)
                {
                    best = (c, hi - lo);
                }
            }

            return best;
        }
    }

    /// <summary>GIF's variable-length LZW, written in data sub-blocks of up to 255 bytes.</summary>
    private static void Lzw(BinaryWriter w, byte[] indices, int minCodeSize)
    {
        var clear = 1 << minCodeSize;
        var end = clear + 1;
        var codeSize = minCodeSize + 1;
        var next = end + 1;
        var table = new Dictionary<int, int>(4096);
        var block = new byte[255];
        var blockLength = 0;
        var bitBuffer = 0;
        var bitCount = 0;

        void Emit(int code)
        {
            bitBuffer |= code << bitCount;
            bitCount += codeSize;
            while (bitCount >= 8)
            {
                block[blockLength++] = (byte)bitBuffer;
                bitBuffer >>= 8;
                bitCount -= 8;
                if (blockLength == 255)
                {
                    w.Write((byte)255);
                    w.Write(block);
                    blockLength = 0;
                }
            }
        }

        Emit(clear);
        var prefix = indices[0];
        var current = (int)prefix;
        for (var i = 1; i < indices.Length; i++)
        {
            var c = indices[i];
            var key = (current << 8) | c;
            if (table.TryGetValue(key, out var code))
            {
                current = code;
                continue;
            }

            Emit(current);

            // Codes widen one code after the entry that fills them (as in GIFENCOD and every decoder).
            if (next < 4096)
            {
                table[key] = next++;
                if (next > (1 << codeSize) && codeSize < 12)
                {
                    codeSize++;
                }
            }
            else
            {
                Emit(clear);
                table.Clear();
                codeSize = minCodeSize + 1;
                next = end + 1;
            }

            current = c;
        }

        Emit(current);

        // The decoder adds the entry for the last code before reading the end code, and widens its codes when that fills them.
        if (next == (1 << codeSize) && codeSize < 12)
        {
            codeSize++;
        }

        Emit(end);
        if (bitCount > 0)
        {
            block[blockLength++] = (byte)bitBuffer;
            if (blockLength == 255)
            {
                w.Write((byte)255);
                w.Write(block);
                blockLength = 0;
            }
        }

        if (blockLength > 0)
        {
            w.Write((byte)blockLength);
            w.Write(block, 0, blockLength);
        }

        w.Write((byte)0); // block terminator
    }
}
