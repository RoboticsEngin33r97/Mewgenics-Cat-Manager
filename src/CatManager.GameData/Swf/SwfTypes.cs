// SWF structures used to draw cats. Layout knowledge from the SWF file format specification and MewTree's
// src/catface.py (MIT, Copyright (c) 2026 MewTree authors); see THIRD_PARTY_NOTICES.md.
namespace CatManager.GameData.Swf;

/// <summary>2D affine matrix in SWF convention: x' = A·x + C·y + Tx, y' = B·x + D·y + Ty (units: twips).</summary>
public readonly record struct SwfMatrix(double A, double B, double C, double D, double Tx, double Ty)
{
    public static SwfMatrix Identity { get; } = new(1, 0, 0, 1, 0, 0);

    /// <summary>The matrix that applies <paramref name="inner"/> first and then <paramref name="outer"/>.</summary>
    public static SwfMatrix Multiply(SwfMatrix outer, SwfMatrix inner) => new(
        outer.A * inner.A + outer.C * inner.B,
        outer.B * inner.A + outer.D * inner.B,
        outer.A * inner.C + outer.C * inner.D,
        outer.B * inner.C + outer.D * inner.D,
        outer.A * inner.Tx + outer.C * inner.Ty + outer.Tx,
        outer.B * inner.Tx + outer.D * inner.Ty + outer.Ty);

    /// <summary>The inverse; identity when the matrix cannot be inverted.</summary>
    public SwfMatrix Invert()
    {
        var det = (A * D) - (B * C);
        if (Math.Abs(det) < 1e-12)
        {
            return Identity;
        }

        var (a, b, c, d) = (D / det, -B / det, -C / det, A / det);
        return new SwfMatrix(a, b, c, d, -((a * Tx) + (c * Ty)), -((b * Tx) + (d * Ty)));
    }
}

public readonly record struct SwfColor(byte R, byte G, byte B, byte A);

/// <summary>Colour transform: c' = c·mult + add per channel, clamped to 0–255.</summary>
public readonly record struct SwfColorTransform(double Rm, double Gm, double Bm, double Am, double Ra, double Ga, double Ba, double Aa)
{
    public static SwfColorTransform Identity { get; } = new(1, 1, 1, 1, 0, 0, 0, 0);

    public bool IsIdentity => this == Identity;

    /// <summary>Applies <paramref name="inner"/> first, then <paramref name="outer"/>.</summary>
    public static SwfColorTransform Compose(SwfColorTransform outer, SwfColorTransform inner) => new(
        inner.Rm * outer.Rm, inner.Gm * outer.Gm, inner.Bm * outer.Bm, inner.Am * outer.Am,
        inner.Ra * outer.Rm + outer.Ra, inner.Ga * outer.Gm + outer.Ga, inner.Ba * outer.Bm + outer.Ba, inner.Aa * outer.Am + outer.Aa);

    public SwfColor Apply(SwfColor c) => new(Clamp(c.R * Rm + Ra), Clamp(c.G * Gm + Ga), Clamp(c.B * Bm + Ba), Clamp(c.A * Am + Aa));

    private static byte Clamp(double v) => (byte)Math.Clamp(Math.Round(v), 0, 255);
}

public readonly record struct SwfPoint(int X, int Y);

/// <summary>A straight (<see cref="Control"/> null) or quadratic edge.</summary>
public readonly record struct SwfSegment(SwfPoint Start, SwfPoint? Control, SwfPoint End);

public readonly record struct SwfRect(int XMin, int YMin, int XMax, int YMax);

public abstract record SwfFill;

public sealed record SwfSolidFill(SwfColor Color) : SwfFill;

public sealed record SwfGradientStop(byte Ratio, SwfColor Color);

/// <summary>Gradient in the SWF gradient square (−16384…16384) mapped by <see cref="Matrix"/>.</summary>
public sealed record SwfGradientFill(bool Radial, SwfMatrix Matrix, IReadOnlyList<SwfGradientStop> Stops) : SwfFill;

public sealed record SwfBitmapFill(int BitmapId, SwfMatrix Matrix) : SwfFill;

/// <summary>A filled area: closed loops of segments; the fill is on one side of each loop (non-zero rule).</summary>
public sealed record SwfFillPath(SwfFill Fill, IReadOnlyList<SwfSegment> Segments);

/// <summary>A stroked line run.</summary>
public sealed record SwfStrokePath(int Width, SwfColor Color, IReadOnlyList<SwfSegment> Segments);

public sealed record SwfShape(int Id, SwfRect Bounds, IReadOnlyList<SwfFillPath> Fills, IReadOnlyList<SwfStrokePath> Strokes);

/// <summary>An entry of a sprite's display list at one frame.</summary>
/// <param name="PlacedAt">Frame of the parent timeline at which this character was placed (its own timeline starts there).</param>
public sealed record SwfPlacement(int Depth, int? CharacterId, SwfMatrix Matrix, SwfColorTransform? ColorTransform, string Name, int ClipDepth, int PlacedAt = 0);

/// <summary>Decoded bitmap, premultiplied BGRA, row-major.</summary>
public sealed record SwfBitmap(int Width, int Height, byte[] PremultipliedBgra);

public enum SwfCharacterKind
{
    None,
    Shape,
    Sprite,
    Bitmap,
    Text,
}

/// <summary>
/// A DefineEditText text field: its box, font, size (twips), colour, layout margins and initial text, with any HTML
/// markup removed.
/// </summary>
public sealed record SwfEditText(int Id, SwfRect Bounds, int? FontId, int Height, SwfColor Color, int LeftMargin, string Text);

/// <summary>An embedded font (DefineFont2/3): its glyph shapes in font units, with the size of an em and the ascent in the same units.</summary>
public sealed record SwfFont(int Id, double EmSize, double Ascent, IReadOnlyDictionary<char, SwfShape> Glyphs);
