namespace CatManager.GameData.Swf;

/// <summary>Big-endian bit reader over a SWF tag body, with the byte-aligned little-endian reads SWF mixes in.</summary>
internal struct SwfBits(byte[] data, int bytePosition)
{
    private readonly byte[] _b = data;
    private long _bit = (long)bytePosition * 8;

    public readonly int BytePosition => (int)(_bit >> 3);

    public uint Ub(int n)
    {
        uint v = 0;
        for (var i = 0; i < n; i++)
        {
            var byteIndex = (int)(_bit >> 3);
            if (byteIndex >= _b.Length)
            {
                throw new InvalidDataException("SWF: read past end of data");
            }

            v = (v << 1) | (uint)((_b[byteIndex] >> (7 - (int)(_bit & 7))) & 1);
            _bit++;
        }

        return v;
    }

    public int Sb(int n)
    {
        if (n == 0)
        {
            return 0;
        }

        var v = Ub(n);
        return (v & (1u << (n - 1))) != 0 ? (int)(v | ~((1u << n) - 1)) : (int)v;
    }

    public void Align() => _bit = (_bit + 7) & ~7L;

    public byte U8()
    {
        Align();
        var v = _b[BytePosition];
        _bit += 8;
        return v;
    }

    public ushort U16()
    {
        Align();
        var p = BytePosition;
        _bit += 16;
        return (ushort)(_b[p] | (_b[p + 1] << 8));
    }

    public SwfRect Rect()
    {
        var n = (int)Ub(5);
        var x0 = Sb(n);
        var x1 = Sb(n);
        var y0 = Sb(n);
        var y1 = Sb(n);
        Align();
        return new SwfRect(x0, y0, x1, y1);
    }

    public SwfMatrix Matrix()
    {
        Align();
        double a = 1, d = 1, b = 0, c = 0;
        if (Ub(1) == 1)
        {
            var n = (int)Ub(5);
            a = Sb(n) / 65536.0;
            d = Sb(n) / 65536.0;
        }

        if (Ub(1) == 1)
        {
            var n = (int)Ub(5);
            b = Sb(n) / 65536.0;
            c = Sb(n) / 65536.0;
        }

        var nt = (int)Ub(5);
        var tx = Sb(nt);
        var ty = Sb(nt);
        Align();
        return new SwfMatrix(a, b, c, d, tx, ty);
    }

    /// <summary>CXFORMWITHALPHA.</summary>
    public SwfColorTransform ColorTransform()
    {
        Align();
        var hasAdd = Ub(1) == 1;
        var hasMult = Ub(1) == 1;
        var n = (int)Ub(4);
        double rm = 1, gm = 1, bm = 1, am = 1, ra = 0, ga = 0, ba = 0, aa = 0;
        if (hasMult)
        {
            rm = Sb(n) / 256.0;
            gm = Sb(n) / 256.0;
            bm = Sb(n) / 256.0;
            am = Sb(n) / 256.0;
        }

        if (hasAdd)
        {
            ra = Sb(n);
            ga = Sb(n);
            ba = Sb(n);
            aa = Sb(n);
        }

        Align();
        return new SwfColorTransform(rm, gm, bm, am, ra, ga, ba, aa);
    }

    public SwfColor Color(bool alpha)
    {
        Align();
        var p = BytePosition;
        _bit += alpha ? 32 : 24;
        return new SwfColor(_b[p], _b[p + 1], _b[p + 2], alpha ? _b[p + 3] : (byte)255);
    }

    public string CString()
    {
        Align();
        var p = BytePosition;
        var e = Array.IndexOf(_b, (byte)0, p);
        if (e < 0)
        {
            throw new InvalidDataException("SWF: unterminated string");
        }

        _bit = (long)(e + 1) * 8;
        return System.Text.Encoding.UTF8.GetString(_b, p, e - p);
    }
}
