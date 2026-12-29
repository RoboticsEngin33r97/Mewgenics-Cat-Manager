// Port of the SWF reading parts of MewTree's src/catface.py (MIT, Copyright (c) 2026 MewTree authors).
using System.Collections.Concurrent;

namespace CatManager.GameData.Swf;

/// <summary>
/// A SWF movie parsed lazily: shapes, sprites (display lists per frame), lossless bitmaps and exported symbol names.
/// Only what is needed to draw the game's cat art is supported. Thread-safe for reading.
/// </summary>
public sealed class SwfDocument
{
    private readonly byte[] _b;
    private readonly Dictionary<int, (SwfCharacterKind Kind, int Pos, int Len, int Code)> _chars = [];
    private readonly ConcurrentDictionary<int, SwfShape> _shapes = new();
    private readonly ConcurrentDictionary<(int, int), IReadOnlyList<SwfPlacement>> _displayLists = new();
    private readonly ConcurrentDictionary<int, int> _frames = new();
    private readonly ConcurrentDictionary<int, SwfBitmap?> _bitmaps = new();
    private readonly Dictionary<int, (int Pos, int Len, int Code)> _fontTags = [];
    private readonly ConcurrentDictionary<int, SwfFont?> _fonts = new();

    private SwfDocument(byte[] body)
    {
        _b = body;
        var rectBits = 5 + 4 * (body[0] >> 3);
        var rectBytes = (rectBits + 7) / 8;
        FrameRate = body.Length > rectBytes + 1 ? body[rectBytes + 1] + body[rectBytes] / 256.0 : 0;
        var pos = rectBytes + 4;
        foreach (var (code, p, len) in Tags(body, pos, body.Length))
        {
            switch (code)
            {
                case 2 or 22 or 32 or 83:
                    _chars[U16(p)] = (SwfCharacterKind.Shape, p, len, code);
                    break;
                case 39:
                    _chars[U16(p)] = (SwfCharacterKind.Sprite, p + 4, len - 4, code);
                    break;
                case 20 or 36:
                    _chars[U16(p)] = (SwfCharacterKind.Bitmap, p, len, code);
                    break;
                case 37:
                    _chars[U16(p)] = (SwfCharacterKind.Text, p, len, code);
                    break;
                case 48 or 75:
                    _fontTags[U16(p)] = (p, len, code);
                    break;
                case 76:
                    var q = p + 2;
                    for (var i = 0; i < U16(p); i++)
                    {
                        var e = Array.IndexOf(body, (byte)0, q + 2);
                        Symbols[System.Text.Encoding.UTF8.GetString(body, q + 2, e - q - 2)] = U16(q);
                        q = e + 1;
                    }

                    break;
            }
        }
    }

    private SwfDocument(SwfDocument source, IEnumerable<int> characters)
    {
        using var kept = new MemoryStream();
        foreach (var id in characters)
        {
            var (kind, pos, len, code) = source._chars[id];
            _chars[id] = (kind, (int)kept.Position, len, code);
            kept.Write(source._b, pos, len);
        }

        _b = kept.ToArray();
        FrameRate = source.FrameRate;
        foreach (var (name, id) in source.Symbols.Where(s => _chars.ContainsKey(s.Value)))
        {
            Symbols[name] = id;
        }
    }

    /// <summary>
    /// A small document with only these sprites and shapes (not what they refer to), so that a clip can be kept without the
    /// whole movie: events.swf is over 100 MB.
    /// </summary>
    public SwfDocument Only(IEnumerable<int> characters) => new(this, characters);

    /// <summary>Frames per second from the header (8.8 fixed point).</summary>
    public double FrameRate { get; }

    /// <summary>Exported class name → character id (SymbolClass).</summary>
    public Dictionary<string, int> Symbols { get; } = new(StringComparer.Ordinal);

    public static SwfDocument Load(byte[] swf)
    {
        ArgumentNullException.ThrowIfNull(swf);
        if (swf.Length < 8)
        {
            throw new InvalidDataException("SWF: file too short");
        }

        var sig = System.Text.Encoding.ASCII.GetString(swf, 0, 3);
        byte[] body;
        switch (sig)
        {
            case "FWS":
                body = swf[8..];
                break;
            case "CWS":
                // Bytes 4–7 hold the uncompressed file length (header included); never inflate past it.
                var declared = BitConverter.ToUInt32(swf, 4);
                var limit = (int)Math.Min(Math.Max(declared, 8u) - 8, (uint)BoundedInflate.DefaultMaxBytes);
                body = BoundedInflate.Zlib(swf, 8, swf.Length - 8, limit, "SWF");
                break;
            default:
                throw new InvalidDataException($"SWF: unsupported container '{sig}'");
        }

        return new SwfDocument(body);
    }

    public SwfCharacterKind KindOf(int id) => _chars.TryGetValue(id, out var c) ? c.Kind : SwfCharacterKind.None;

    public int FrameCount(int spriteId) => _frames.GetOrAdd(spriteId, id =>
    {
        var (_, p, len, _) = _chars[id];
        return Math.Max(1, Tags(_b, p, p + len).Count(t => t.Code == 1));
    });

    /// <summary>Frame labels of a sprite (FrameLabel tags) as (0-based frame, label), in timeline order.</summary>
    public IReadOnlyList<(int Frame, string Label)> FrameLabels(int spriteId)
    {
        var (_, p0, len0, _) = _chars[spriteId];
        var labels = new List<(int, string)>();
        var f = 0;
        foreach (var (code, p, len) in Tags(_b, p0, p0 + len0))
        {
            if (code == 43)
            {
                var e = Array.IndexOf(_b, (byte)0, p, len);
                labels.Add((f, System.Text.Encoding.UTF8.GetString(_b, p, (e < 0 ? p + len : e) - p)));
            }
            else if (code == 1)
            {
                f++;
            }
        }

        return labels;
    }

    /// <summary>Tag codes used inside a sprite with their counts (for study of unknown content).</summary>
    public IReadOnlyDictionary<int, int> SpriteTagCounts(int spriteId)
    {
        var (_, p0, len0, _) = _chars[spriteId];
        return Tags(_b, p0, p0 + len0).GroupBy(t => t.Code).ToDictionary(g => g.Key, g => g.Count());
    }

    /// <summary>The sprite's display list at a 0-based frame, sorted by depth.</summary>
    public IReadOnlyList<SwfPlacement> DisplayList(int spriteId, int frame) => _displayLists.GetOrAdd((spriteId, frame), key =>
    {
        var (_, p0, len0, _) = _chars[key.Item1];
        var dl = new SortedDictionary<int, SwfPlacement>();
        var f = 0;
        foreach (var (code, p, _) in Tags(_b, p0, p0 + len0))
        {
            if (code is 26 or 70)
            {
                var bs = new SwfBits(_b, p);
                var fl = bs.U8();
                var fl2 = code == 70 ? bs.U8() : (byte)0;
                var depth = bs.U16();
                if ((fl2 & 0x08) != 0)
                {
                    bs.CString();
                }

                var e = (fl & 1) != 0 && dl.TryGetValue(depth, out var prev)
                    ? prev
                    : new SwfPlacement(depth, null, SwfMatrix.Identity, null, "", 0, f);
                if ((fl & 0x02) != 0)
                {
                    var character = bs.U16();
                    // A new character at this depth starts its own timeline here; a move keeps the running one.
                    e = e.CharacterId == character ? e with { CharacterId = character } : e with { CharacterId = character, PlacedAt = f };
                }

                if ((fl & 0x04) != 0)
                {
                    e = e with { Matrix = bs.Matrix() };
                }

                if ((fl & 0x08) != 0)
                {
                    e = e with { ColorTransform = bs.ColorTransform() };
                }

                if ((fl & 0x10) != 0)
                {
                    bs.U16();
                }

                if ((fl & 0x20) != 0)
                {
                    e = e with { Name = bs.CString() };
                }

                if ((fl & 0x40) != 0)
                {
                    e = e with { ClipDepth = bs.U16() };
                }

                dl[depth] = e;
            }
            else if (code == 28)
            {
                dl.Remove(U16(p));
            }
            else if (code == 5)
            {
                dl.Remove(U16(p + 2));
            }
            else if (code == 1)
            {
                if (f == key.Item2)
                {
                    break;
                }

                f++;
            }
        }

        return dl.Values.ToList();
    });

    public SwfShape Shape(int id) => _shapes.GetOrAdd(id, ParseShape);

    /// <summary>A DefineBitsLossless(2) bitmap in 32-bit format; null when absent or in another format.</summary>
    public SwfBitmap? Bitmap(int id) => _bitmaps.GetOrAdd(id, bid =>
    {
        if (!_chars.TryGetValue(bid, out var c) || c.Kind != SwfCharacterKind.Bitmap || _b[c.Pos + 2] != 5)
        {
            return null;
        }

        int w = U16(c.Pos + 3), h = U16(c.Pos + 5);
        var n = w * h;

        // Format 5 holds exactly 4 bytes per pixel; more output than that is never needed.
        var raw = BoundedInflate.Zlib(_b, c.Pos + 7, c.Len - 7, n * 4, "SWF bitmap");
        if (raw.Length < n * 4)
        {
            return null;
        }

        var px = new byte[n * 4];
        for (var i = 0; i < n; i++)
        {
            // Lossless2: premultiplied ARGB. Lossless (code 20), format 5: XRGB, opaque.
            var a = c.Code == 36 ? raw[i * 4] : (byte)255;
            px[i * 4] = raw[i * 4 + 3];
            px[i * 4 + 1] = raw[i * 4 + 2];
            px[i * 4 + 2] = raw[i * 4 + 1];
            px[i * 4 + 3] = a;
        }

        return new SwfBitmap(w, h, px);
    });

    private ushort U16(int p) => (ushort)(_b[p] | (_b[p + 1] << 8));

    private static IEnumerable<(int Code, int Pos, int Len)> Tags(byte[] b, int pos, int end)
    {
        while (pos + 2 <= end)
        {
            var h = b[pos] | (b[pos + 1] << 8);
            pos += 2;
            var code = h >> 6;
            var len = h & 0x3F;
            if (len == 0x3F)
            {
                if (pos + 4 > b.Length)
                {
                    throw new InvalidDataException("SWF: tag header runs past end of data");
                }

                len = BitConverter.ToInt32(b, pos);
                pos += 4;
            }

            // Written as a subtraction so that a huge length cannot overflow past the check.
            if (len < 0 || len > b.Length - pos)
            {
                throw new InvalidDataException("SWF: tag runs past end of data");
            }

            yield return (code, pos, len);
            pos += len;
            if (code == 0)
            {
                yield break;
            }
        }
    }

    // ------------------------------------------------------------------ shapes

    private sealed class Group
    {
        public List<SwfFill?> Fills { get; init; } = [];
        public List<(int Width, SwfColor Color)> Lines { get; init; } = [];
        public List<(int F0, int F1, int L, SwfSegment Seg)> Edges { get; } = [];
    }

    private SwfShape ParseShape(int id)
    {
        var (_, p, _, code) = _chars[id];
        var ver = code switch { 2 => 1, 22 => 2, 32 => 3, _ => 4 };
        var bs = new SwfBits(_b, p);
        bs.U16();
        var bounds = bs.Rect();
        if (ver == 4)
        {
            bs.Rect();
            bs.U8();
        }

        var groups = new List<Group> { new() { Fills = ReadFills(ref bs, ver), Lines = ReadLines(ref bs, ver) } };
        bs.Align();
        ReadRecords(ref bs, ver, groups);
        return BuildShape(id, bounds, groups);
    }

    /// <summary>Reads SHAPERECORDs up to the end record into <paramref name="groups"/> (new style sets start a new group).</summary>
    private static void ReadRecords(ref SwfBits bs, int ver, List<Group> groups)
    {
        var cur = groups[^1];
        var nf = (int)bs.Ub(4);
        var nl = (int)bs.Ub(4);
        int x = 0, y = 0, f0 = 0, f1 = 0, l = 0;
        while (true)
        {
            if (bs.Ub(1) == 0)
            {
                var fl = bs.Ub(5);
                if (fl == 0)
                {
                    break;
                }

                if ((fl & 1) != 0)
                {
                    var n = (int)bs.Ub(5);
                    x = bs.Sb(n);
                    y = bs.Sb(n);
                }

                if ((fl & 2) != 0)
                {
                    f0 = (int)bs.Ub(nf);
                }

                if ((fl & 4) != 0)
                {
                    f1 = (int)bs.Ub(nf);
                }

                if ((fl & 8) != 0)
                {
                    l = (int)bs.Ub(nl);
                }

                if ((fl & 16) != 0)
                {
                    cur = new Group { Fills = ReadFills(ref bs, ver), Lines = ReadLines(ref bs, ver) };
                    groups.Add(cur);
                    bs.Align();
                    nf = (int)bs.Ub(4);
                    nl = (int)bs.Ub(4);
                }
            }
            else if (bs.Ub(1) == 1)
            {
                var n = (int)bs.Ub(4) + 2;
                int dx, dy;
                if (bs.Ub(1) == 1)
                {
                    dx = bs.Sb(n);
                    dy = bs.Sb(n);
                }
                else if (bs.Ub(1) == 1)
                {
                    dx = 0;
                    dy = bs.Sb(n);
                }
                else
                {
                    dx = bs.Sb(n);
                    dy = 0;
                }

                cur.Edges.Add((f0, f1, l, new SwfSegment(new(x, y), null, new(x + dx, y + dy))));
                x += dx;
                y += dy;
            }
            else
            {
                var n = (int)bs.Ub(4) + 2;
                var cx = x + bs.Sb(n);
                var cy = y + bs.Sb(n);
                var ex = cx + bs.Sb(n);
                var ey = cy + bs.Sb(n);
                cur.Edges.Add((f0, f1, l, new SwfSegment(new(x, y), new(cx, cy), new(ex, ey))));
                x = ex;
                y = ey;
            }
        }
    }

    private static SwfShape BuildShape(int id, SwfRect bounds, List<Group> groups)
    {
        var fills = new List<SwfFillPath>();
        var strokes = new List<SwfStrokePath>();
        foreach (var g in groups)
        {
            foreach (var (fi, segs) in FillEdges(g).OrderBy(kv => kv.Key))
            {
                if (fi - 1 < g.Fills.Count && g.Fills[fi - 1] is { } fill)
                {
                    fills.Add(new SwfFillPath(fill, Loops(segs)));
                }
            }

            foreach (var lg in g.Edges.Where(e => e.L != 0).GroupBy(e => e.L).OrderBy(x => x.Key))
            {
                if (lg.Key - 1 < g.Lines.Count)
                {
                    var (w, col) = g.Lines[lg.Key - 1];
                    strokes.Add(new SwfStrokePath(w, col, lg.Select(e => e.Seg).ToList()));
                }
            }
        }

        return new SwfShape(id, bounds, fills, strokes);
    }

    // ------------------------------------------------------------------ text

    /// <summary>A DefineEditText field; null when <paramref name="id"/> is not one.</summary>
    public SwfEditText? EditText(int id)
    {
        if (!_chars.TryGetValue(id, out var c) || c.Kind != SwfCharacterKind.Text)
        {
            return null;
        }

        var bs = new SwfBits(_b, c.Pos);
        bs.U16();
        var bounds = bs.Rect();
        bs.Align();
        int f1 = bs.U8(), f2 = bs.U8();
        bool hasText = (f1 & 0x80) != 0, hasColor = (f1 & 0x04) != 0, hasMax = (f1 & 0x02) != 0, hasFont = (f1 & 0x01) != 0;
        bool hasFontClass = (f2 & 0x80) != 0, hasLayout = (f2 & 0x20) != 0;
        int? fontId = hasFont ? bs.U16() : null;
        if (hasFontClass)
        {
            bs.CString();
        }

        var height = hasFont || hasFontClass ? bs.U16() : 0;
        var color = hasColor ? bs.Color(alpha: true) : new SwfColor(0, 0, 0, 255);
        if (hasMax)
        {
            bs.U16();
        }

        var left = 0;
        if (hasLayout)
        {
            bs.U8();
            left = bs.U16();
            bs.U16();
            bs.U16();
            bs.U16();
        }

        bs.CString();
        var text = hasText ? System.Net.WebUtility.HtmlDecode(System.Text.RegularExpressions.Regex.Replace(bs.CString(), "<[^>]*>", "")) : "";
        return new SwfEditText(id, bounds, fontId, height, color, left, text);
    }

    /// <summary>
    /// An embedded font (DefineFont2 or DefineFont3) with its glyphs as shapes filled with <see cref="SwfSolidFill"/>
    /// black; null when absent. Glyph coordinates are font units: an em is 1024 (DefineFont2) or 20480 (DefineFont3).
    /// </summary>
    public SwfFont? Font(int id) => _fonts.GetOrAdd(id, fid =>
    {
        if (!_fontTags.TryGetValue(fid, out var t))
        {
            return null;
        }

        var p = t.Pos + 2;
        int flags = _b[p];
        bool hasLayout = (flags & 0x80) != 0, wideOffsets = (flags & 0x08) != 0, wideCodes = (flags & 0x04) != 0;
        p += 2;
        p += 1 + _b[p];
        var count = U16(p);
        p += 2;
        var table = p;
        int Offset(int i) => wideOffsets ? BitConverter.ToInt32(_b, table + (i * 4)) : U16(table + (i * 2));
        var codeTable = table + Offset(count);
        var glyphs = new Dictionary<char, SwfShape>();
        for (var i = 0; i < count; i++)
        {
            var code = wideCodes ? (char)U16(codeTable + (i * 2)) : (char)_b[codeTable + i];
            var bs = new SwfBits(_b, table + Offset(i));
            var groups = new List<Group> { new() { Fills = [new SwfSolidFill(new SwfColor(0, 0, 0, 255))] } };
            ReadRecords(ref bs, 1, groups);
            var points = groups.SelectMany(g => g.Edges).SelectMany(e => new[] { e.Seg.Start, e.Seg.End }).ToList();
            var box = points.Count == 0 ? new SwfRect(0, 0, 0, 0)
                : new SwfRect(points.Min(q => q.X), points.Min(q => q.Y), points.Max(q => q.X), points.Max(q => q.Y));
            glyphs[code] = BuildShape(-1, box, groups);
        }

        var em = t.Code == 75 ? 20480.0 : 1024.0;
        var after = codeTable + (count * (wideCodes ? 2 : 1));
        var ascent = hasLayout ? U16(after) : em * 0.8;
        return new SwfFont(fid, em, ascent, glyphs);
    });

    /// <summary>All fill edges of every fill style, for use as a clip mask.</summary>
    public IReadOnlyList<SwfSegment> MaskSegments(int shapeId) =>
        Shape(shapeId).Fills.SelectMany(f => f.Segments).ToList();

    private static Dictionary<int, List<SwfSegment>> FillEdges(Group g)
    {
        var per = new Dictionary<int, List<SwfSegment>>();
        foreach (var (f0, f1, _, s) in g.Edges)
        {
            if (f1 != 0)
            {
                Add(per, f1, s);
            }

            if (f0 != 0)
            {
                Add(per, f0, new SwfSegment(s.End, s.Control, s.Start));
            }
        }

        return per;

        static void Add(Dictionary<int, List<SwfSegment>> d, int k, SwfSegment s)
        {
            if (!d.TryGetValue(k, out var list))
            {
                d[k] = list = [];
            }

            list.Add(s);
        }
    }

    /// <summary>Chains directed edges into closed loops (winding is what matters for the non-zero rule).</summary>
    private static List<SwfSegment> Loops(List<SwfSegment> edges)
    {
        var by = new Dictionary<SwfPoint, List<int>>();
        for (var i = 0; i < edges.Count; i++)
        {
            if (!by.TryGetValue(edges[i].Start, out var l))
            {
                by[edges[i].Start] = l = [];
            }

            l.Add(i);
        }

        var used = new bool[edges.Count];
        var outList = new List<SwfSegment>(edges.Count);
        for (var i = 0; i < edges.Count; i++)
        {
            if (used[i])
            {
                continue;
            }

            used[i] = true;
            outList.Add(edges[i]);
            var start = edges[i].Start;
            var cur = edges[i].End;
            while (cur != start)
            {
                var next = -1;
                if (by.TryGetValue(cur, out var cands))
                {
                    foreach (var j in cands)
                    {
                        if (!used[j])
                        {
                            next = j;
                            break;
                        }
                    }
                }

                if (next < 0)
                {
                    break;
                }

                used[next] = true;
                outList.Add(edges[next]);
                cur = edges[next].End;
            }

            if (cur != start)
            {
                outList.Add(new SwfSegment(cur, null, start));
            }
        }

        return outList;
    }

    private static List<SwfFill?> ReadFills(ref SwfBits bs, int ver)
    {
        int n = bs.U8();
        if (n == 0xFF && ver >= 2)
        {
            n = bs.U16();
        }

        var list = new List<SwfFill?>(n);
        for (var i = 0; i < n; i++)
        {
            list.Add(ReadFill(ref bs, ver >= 3));
        }

        return list;
    }

    private static SwfFill? ReadFill(ref SwfBits bs, bool alpha)
    {
        var t = bs.U8();
        if (t == 0x00)
        {
            return new SwfSolidFill(bs.Color(alpha));
        }

        if (t is 0x10 or 0x12 or 0x13)
        {
            var m = bs.Matrix();
            bs.Ub(4);
            var ng = (int)bs.Ub(4);
            var stops = new List<SwfGradientStop>(ng);
            for (var i = 0; i < ng; i++)
            {
                var r = bs.U8();
                stops.Add(new SwfGradientStop(r, bs.Color(alpha)));
            }

            if (t == 0x13)
            {
                bs.U16();
            }

            return new SwfGradientFill(t != 0x10, m, stops);
        }

        if (t is >= 0x40 and <= 0x43)
        {
            int bid = bs.U16();
            return new SwfBitmapFill(bid, bs.Matrix());
        }

        throw new InvalidDataException($"SWF: fill type 0x{t:x2} not supported");
    }

    private static List<(int, SwfColor)> ReadLines(ref SwfBits bs, int ver)
    {
        int n = bs.U8();
        if (n == 0xFF)
        {
            n = bs.U16();
        }

        var list = new List<(int, SwfColor)>(n);
        for (var i = 0; i < n; i++)
        {
            int w = bs.U16();
            SwfColor col;
            if (ver == 4)
            {
                bs.Ub(2);
                var join = bs.Ub(2);
                var hasFill = bs.Ub(1) == 1;
                bs.Ub(11);
                if (join == 2)
                {
                    bs.U16();
                }

                if (hasFill)
                {
                    col = ReadFill(ref bs, true) switch
                    {
                        SwfSolidFill s => s.Color,
                        SwfGradientFill g when g.Stops.Count > 0 => g.Stops[0].Color,
                        _ => new SwfColor(0, 0, 0, 255),
                    };
                }
                else
                {
                    col = bs.Color(true);
                }
            }
            else
            {
                col = bs.Color(ver >= 3);
            }

            list.Add((w, col));
        }

        return list;
    }
}
