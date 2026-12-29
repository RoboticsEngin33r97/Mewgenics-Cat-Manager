using System.Globalization;

namespace CatManager.GameData.CatArt;

/// <summary>
/// How the game lays out a face (data/catgen.gon <c>faces</c>): where the eyes, eyebrows and mouth sit relative to the
/// markers of the head. Lengths are pixels of the game's art (20 twips), angles are degrees; a pair is left, right.
/// </summary>
/// <param name="OffsetX">How far the whole face is moved to the side the cat looks at.</param>
/// <param name="OffsetY">How far the whole face is moved down.</param>
/// <param name="BrowUp">How far each eyebrow sits above its eye.</param>
/// <param name="BrowRotation">Each eyebrow's turn; positive lowers the end at the nose (an angry look).</param>
/// <param name="Face">Closed eyes and open or smiling mouth of this expression.</param>
public sealed record FaceExpression(
    double OffsetX, double OffsetY, (double Left, double Right) BrowUp, (double Left, double Right) BrowRotation, CatFace Face)
{
    public const string DefaultName = "default";

    /// <summary>Each ear's turn in degrees; negative lets the tips droop outwards (sad, being petted).</summary>
    public (double Left, double Right) EarRotation { get; init; }

    /// <summary>
    /// This face on its way to <paramref name="other"/>, 0 to 1. Closed eyes and the mouth change half way (ESTIMATED).
    /// </summary>
    public FaceExpression Towards(FaceExpression other, double share)
    {
        ArgumentNullException.ThrowIfNull(other);
        var w = Math.Clamp(share, 0, 1);
        double Mix(double a, double b) => a + ((b - a) * w);
        (double, double) Both((double Left, double Right) a, (double Left, double Right) b) => (Mix(a.Left, b.Left), Mix(a.Right, b.Right));
        return new FaceExpression(Mix(OffsetX, other.OffsetX), Mix(OffsetY, other.OffsetY), Both(BrowUp, other.BrowUp), Both(BrowRotation, other.BrowRotation), w < 0.5 ? Face : other.Face)
        {
            EarRotation = Both(EarRotation, other.EarRotation),
        };
    }

    /// <summary>The game's <c>default</c> face, used when catgen.gon cannot be read.</summary>
    public static FaceExpression Default { get; } = new(10, 0, (15, 15), (0, 0), CatFace.Normal);

    /// <summary>
    /// The expressions of catgen.gon by name. A value an expression leaves out is that of the game's <c>default</c> face.
    /// </summary>
    public static IReadOnlyDictionary<string, FaceExpression> Read(GonObject catgen)
    {
        ArgumentNullException.ThrowIfNull(catgen);
        var result = new Dictionary<string, FaceExpression>(StringComparer.Ordinal);
        if (catgen.Obj("faces") is not { } faces)
        {
            return result;
        }

        var standard = faces.Obj(DefaultName) is { } d ? Read(d, Default) : Default;
        foreach (var (name, value) in faces.Entries)
        {
            if (value is GonObject o)
            {
                result[name] = Read(o, standard);
            }
        }

        result[DefaultName] = standard;
        return result;
    }

    private static FaceExpression Read(GonObject o, FaceExpression standard)
    {
        var offset = Pair(o["face_offset"]) ?? (standard.OffsetX, standard.OffsetY);

        // One closed eye (a wink) is not supported by CatFace: only a face with both eyes closed counts as closed.
        var eyes = Words(o["eyes"]);
        var closed = eyes.Count == 0 ? standard.Face & CatFace.EyesClosed
            : eyes.All(e => e.StartsWith("close", StringComparison.Ordinal)) ? CatFace.EyesClosed : CatFace.Normal;
        var mouth = Words(o["mouth"]);
        var open = mouth.Count == 0 ? standard.Face & (CatFace.MouthOpen | CatFace.MouthSmile)
            : mouth[0] switch { "open" => CatFace.MouthOpen, "smile" => CatFace.MouthSmile, _ => CatFace.Normal };
        return new FaceExpression(offset.Item1, offset.Item2, Pair(o["eyebrow_up"]) ?? standard.BrowUp, Pair(o["eyebrow_rotation"]) ?? standard.BrowRotation, closed | open)
        {
            EarRotation = Pair(o["ear_rotation"]) ?? standard.EarRotation,
        };
    }

    /// <summary>One number (for both sides) or two; null when missing or not numbers.</summary>
    private static (double, double)? Pair(GonValue? value)
    {
        var numbers = new List<double>();
        foreach (var w in Words(value))
        {
            if (!double.TryParse(w, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) || !double.IsFinite(n))
            {
                return null;
            }

            numbers.Add(n);
        }

        return numbers.Count switch { 1 => (numbers[0], numbers[0]), 2 => (numbers[0], numbers[1]), _ => null };
    }

    private static List<string> Words(GonValue? value) => value switch
    {
        GonScalar s => [.. s.Value.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries)],
        GonList l => [.. l.Items.SelectMany(Words)],
        _ => [],
    };
}
