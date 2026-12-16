// Port of read_png_rows from MewTree's src/catface.py (MIT, Copyright (c) 2026 MewTree authors).
using System.Buffers.Binary;
using System.IO.Compression;
using CatManager.GameData.Swf;

namespace CatManager.GameData.CatArt;

/// <summary>Reads rows of colours from an 8-bit, non-interlaced PNG (the game's textures/palette.png).</summary>
public static class PalettePng
{
    public static IReadOnlyList<IReadOnlyList<SwfColor>> ReadRows(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        ReadOnlySpan<byte> sig = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        if (data.Length < 8 || !data.AsSpan(0, 8).SequenceEqual(sig))
        {
            throw new InvalidDataException("palette.png: not a PNG");
        }

        int pos = 8, w = 0, h = 0, depth = 0, ctype = 0, interlace = 0;
        byte[]? plte = null;
        using var idat = new MemoryStream();
        while (pos + 8 <= data.Length)
        {
            var len = (int)BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(pos));
            var type = System.Text.Encoding.ASCII.GetString(data, pos + 4, 4);
            var body = data.AsSpan(pos + 8, len);
            pos += 12 + len;
            switch (type)
            {
                case "IHDR":
                    w = (int)BinaryPrimitives.ReadUInt32BigEndian(body);
                    h = (int)BinaryPrimitives.ReadUInt32BigEndian(body[4..]);
                    depth = body[8];
                    ctype = body[9];
                    interlace = body[12];
                    break;
                case "PLTE":
                    plte = body.ToArray();
                    break;
                case "IDAT":
                    idat.Write(body);
                    break;
            }

            if (type == "IEND")
            {
                break;
            }
        }

        if (depth != 8 || interlace != 0)
        {
            throw new InvalidDataException("palette.png: unsupported PNG flavour");
        }

        var bpp = ctype switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, 6 => 4, _ => throw new InvalidDataException("palette.png: colour type") };
        idat.Position = 0;
        byte[] raw;
        using (var z = new ZLibStream(idat, CompressionMode.Decompress))
        using (var ms = new MemoryStream())
        {
            z.CopyTo(ms);
            raw = ms.ToArray();
        }

        var stride = w * bpp;
        var prev = new byte[stride];
        var rows = new List<IReadOnlyList<SwfColor>>(h);
        var p = 0;
        for (var y = 0; y < h; y++)
        {
            var ft = raw[p];
            var line = raw.AsSpan(p + 1, stride).ToArray();
            p += 1 + stride;
            for (var i = 0; i < stride; i++)
            {
                int a = i >= bpp ? line[i - bpp] : 0, b = prev[i], c = i >= bpp ? prev[i - bpp] : 0;
                line[i] = ft switch
                {
                    1 => (byte)(line[i] + a),
                    2 => (byte)(line[i] + b),
                    3 => (byte)(line[i] + (a + b) / 2),
                    4 => (byte)(line[i] + Paeth(a, b, c)),
                    _ => line[i],
                };
            }

            prev = line;
            var row = new SwfColor[w];
            for (var x = 0; x < w; x++)
            {
                row[x] = ctype switch
                {
                    3 when plte is not null => new SwfColor(plte[3 * line[x]], plte[3 * line[x] + 1], plte[3 * line[x] + 2], 255),
                    2 or 6 => new SwfColor(line[x * bpp], line[x * bpp + 1], line[x * bpp + 2], 255),
                    _ => new SwfColor(line[x * bpp], line[x * bpp], line[x * bpp], 255),
                };
            }

            rows.Add(row);
        }

        return rows;
    }

    private static int Paeth(int a, int b, int c)
    {
        int pa = Math.Abs(b - c), pb = Math.Abs(a - c), pc = Math.Abs(a + b - 2 * c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }
}
