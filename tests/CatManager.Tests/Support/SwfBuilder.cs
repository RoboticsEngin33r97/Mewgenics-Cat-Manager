using System.IO.Compression;
using System.Text;

namespace CatManager.Tests.Support;

/// <summary>Writes tiny synthetic SWF movies for parser tests (no game art involved).</summary>
internal sealed class SwfBuilder
{
    private readonly List<byte> _tags = [];

    public SwfBuilder Tag(int code, byte[] body)
    {
        if (body.Length < 0x3F)
        {
            Le16(_tags, (code << 6) | body.Length);
        }
        else
        {
            Le16(_tags, (code << 6) | 0x3F);
            _tags.AddRange(BitConverter.GetBytes(body.Length));
        }

        _tags.AddRange(body);
        return this;
    }

    /// <summary>DefineShape3 (RGBA) with one solid fill and an optional line, drawn as a closed polygon.</summary>
    public SwfBuilder Shape(int id, (byte R, byte G, byte B, byte A) fill, params (int X, int Y)[] points)
    {
        var w = new BitWriter();
        w.U16(id);
        w.Rect(-2000, 2000, -2000, 2000);
        w.U8(1); // fill styles
        w.U8(0x00);
        w.U8(fill.R); w.U8(fill.G); w.U8(fill.B); w.U8(fill.A);
        w.U8(0); // line styles
        w.Ub(4, 1); // fill bits
        w.Ub(4, 0); // line bits
        // style change: move + fill1
        w.Ub(1, 0);
        w.Ub(5, 0b00101);
        w.Ub(5, 16);
        w.Sb(16, points[0].X);
        w.Sb(16, points[0].Y);
        w.Ub(1, 1);
        var cur = points[0];
        foreach (var p in points.Skip(1).Append(points[0]))
        {
            w.Ub(1, 1); // edge
            w.Ub(1, 1); // straight
            w.Ub(4, 14); // 16 bits
            w.Ub(1, 1); // general line
            w.Sb(16, p.X - cur.X);
            w.Sb(16, p.Y - cur.Y);
            cur = p;
        }

        w.Ub(1, 0);
        w.Ub(5, 0); // end
        return Tag(32, w.ToArray());
    }

    /// <summary>A sprite; each frame is a list of placements (depth, character, name, x, y). Every frame is placed anew.</summary>
    public SwfBuilder Sprite(int id, params (int Depth, int Character, string? Name, int X, int Y)[][] frames)
    {
        var body = new List<byte>();
        Le16(body, id);
        Le16(body, frames.Length);
        var sub = new SwfBuilder();
        var previous = new List<int>();
        foreach (var frame in frames)
        {
            foreach (var d in previous)
            {
                var r = new List<byte>();
                Le16(r, d);
                sub.Tag(28, [.. r]);
            }

            previous.Clear();
            foreach (var (depth, ch, name, x, y) in frame)
            {
                var w = new BitWriter();
                w.U8((byte)(0x02 | 0x04 | (name is null ? 0 : 0x20)));
                w.U16(depth);
                w.U16(ch);
                // matrix: no scale, no rotate, translate
                w.Ub(1, 0);
                w.Ub(1, 0);
                w.Ub(5, 16);
                w.Sb(16, x);
                w.Sb(16, y);
                if (name is not null)
                {
                    w.CString(name);
                }

                sub.Tag(26, w.ToArray());
                previous.Add(depth);
            }

            sub.Tag(1, []);
        }

        sub.Tag(0, []);
        body.AddRange(sub._tags);
        return Tag(39, [.. body]);
    }

    public SwfBuilder Symbols(params (int Id, string Name)[] symbols)
    {
        var b = new List<byte>();
        Le16(b, symbols.Length);
        foreach (var (id, name) in symbols)
        {
            Le16(b, id);
            b.AddRange(Encoding.UTF8.GetBytes(name));
            b.Add(0);
        }

        return Tag(76, [.. b]);
    }

    public byte[] Build(bool compress)
    {
        Tag(0, []);
        var body = new List<byte> { 0x00 }; // RECT with nbits = 0
        Le16(body, 0x1800); // frame rate 24
        Le16(body, 1);
        body.AddRange(_tags);
        var header = new List<byte> { (byte)(compress ? 'C' : 'F'), (byte)'W', (byte)'S', 10 };
        header.AddRange(BitConverter.GetBytes(body.Count + 8));
        if (!compress)
        {
            return [.. header, .. body];
        }

        using var ms = new MemoryStream();
        using (var z = new ZLibStream(ms, CompressionLevel.Fastest, leaveOpen: true))
        {
            z.Write([.. body]);
        }

        return [.. header, .. ms.ToArray()];
    }

    private static void Le16(List<byte> b, int v)
    {
        b.Add((byte)v);
        b.Add((byte)(v >> 8));
    }

    private sealed class BitWriter
    {
        private readonly List<byte> _b = [];
        private int _bit;

        public void Ub(int n, long v)
        {
            for (var i = n - 1; i >= 0; i--)
            {
                if (_bit == 0)
                {
                    _b.Add(0);
                }

                if (((v >> i) & 1) != 0)
                {
                    _b[^1] |= (byte)(1 << (7 - _bit));
                }

                _bit = (_bit + 1) & 7;
            }
        }

        public void Sb(int n, int v) => Ub(n, v & ((1L << n) - 1));

        public void Align() => _bit = 0;

        public void U8(int v)
        {
            Align();
            _b.Add((byte)v);
        }

        public void U16(int v)
        {
            Align();
            _b.Add((byte)v);
            _b.Add((byte)(v >> 8));
        }

        public void Rect(int x0, int x1, int y0, int y1)
        {
            Align();
            Ub(5, 16);
            Sb(16, x0);
            Sb(16, x1);
            Sb(16, y0);
            Sb(16, y1);
            Align();
        }

        public void CString(string s)
        {
            Align();
            _b.AddRange(Encoding.UTF8.GetBytes(s));
            _b.Add(0);
        }

        public byte[] ToArray() => [.. _b];
    }
}
