using CatManager.GameData.Swf;

namespace CatManager.GameData.CatArt;

/// <summary>
/// The "z"s that float up from a sleeping cat, as the game draws them. The game's house cat (swfs/2d_catanis.swf,
/// FlatCat at "sleepingIdle") places a text field holding "z" in its own font, several times. Each one rises,
/// grows, tilts and fades in and out on the clip's timeline. Here those placements are read frame by frame, relative to
/// the cat's head, and drawn the same way over a cat of catanis.swf. The game's glyph is drawn from its embedded font.
/// Nothing is stored: everything is read from the installation when needed.
/// </summary>
public sealed class SleepZs
{
    public const string File = "swfs/2d_catanis.swf";
    public const string Root = "FlatCat";
    public const string Label = "sleepingIdle";

    private readonly ArtNode _glyph;
    private readonly IReadOnlyList<IReadOnlyList<(SwfMatrix Matrix, double Alpha)>> _frames;
    private readonly double _headScale;

    private SleepZs(ArtNode glyph, IReadOnlyList<IReadOnlyList<(SwfMatrix, double)>> frames, double headScale, double frameRate)
    {
        _glyph = glyph;
        _frames = frames;
        _headScale = headScale;
        FrameRate = frameRate;
    }

    public double FrameRate { get; }

    /// <summary>Length of the game's loop of z's, in frames.</summary>
    public int Frames => _frames.Count;

    /// <summary>The animations of catanis.swf in which a cat is asleep (where the game shows z's over a sleeping cat).</summary>
    public static bool IsAsleep(string label) => label is "sleepLoopF" or "sleepLoopB" or "sleepF" or "sleepB";

    /// <summary>The frame of the loop where the z's are most visible together, for a still picture.</summary>
    public int BestFrame => Enumerable.Range(0, Frames).MaxBy(f => _frames[f].Sum(z => z.Alpha));

    public static SleepZs? Load(GpakArchive gpak)
    {
        ArgumentNullException.ThrowIfNull(gpak);
        return gpak.Contains(File) ? From(SwfDocument.Load(gpak.Read(File))) : null;
    }

    /// <summary>Reads the z's from the game's house cat; null when the clip, its text field or the font is not as expected.</summary>
    public static SleepZs? From(SwfDocument doc)
    {
        ArgumentNullException.ThrowIfNull(doc);
        if (!doc.Symbols.TryGetValue(Root, out var root) || doc.FrameLabels(root).FirstOrDefault(l => l.Label == Label) is not { Label: not null } at)
        {
            return null;
        }

        var clip = doc.DisplayList(root, at.Frame).Select(p => p.CharacterId).OfType<int>().FirstOrDefault(c => doc.KindOf(c) == SwfCharacterKind.Sprite);
        if (clip == 0)
        {
            return null;
        }

        int? zId = null;
        var frames = new List<IReadOnlyList<(SwfMatrix, double)>>();
        double headScale = 1;
        for (var f = 0; f < doc.FrameCount(clip); f++)
        {
            var list = doc.DisplayList(clip, f);
            if (list.FirstOrDefault(p => p.Name.StartsWith("head", StringComparison.Ordinal)) is not { } head)
            {
                return null;
            }

            if (f == 0)
            {
                headScale = Scale(head.Matrix);
            }

            var zs = new List<(SwfMatrix, double)>();
            foreach (var p in list)
            {
                if (p.CharacterId is int c && doc.EditText(c) is { Text: "z" or "Z" })
                {
                    zId ??= c;
                    var m = p.Matrix;
                    zs.Add((m with { Tx = m.Tx - head.Matrix.Tx, Ty = m.Ty - head.Matrix.Ty }, Math.Clamp(p.ColorTransform?.Am ?? 1, 0, 1)));
                }
            }

            frames.Add(zs);
        }

        if (zId is not int id || doc.EditText(id) is not { FontId: int fontId } text || doc.Font(fontId) is not { } font
            || !font.Glyphs.TryGetValue(text.Text[0], out var glyph))
        {
            return null;
        }

        // The glyph sits in the text box like Flash lays it out: 2 px gutter, left margin, baseline one ascent down.
        var s = text.Height / font.EmSize;
        var place = new SwfMatrix(s, 0, 0, s, text.Bounds.XMin + 40 + text.LeftMargin, text.Bounds.YMin + 40 + (font.Ascent * s));
        var colour = new SwfColorTransform(0, 0, 0, 1, text.Color.R, text.Color.G, text.Color.B, 0);
        var node = new ArtGroup(place, [new ArtShape(doc, glyph, colour, false)]);
        return new SleepZs(node, frames, headScale, doc.FrameRate);
    }

    /// <summary>
    /// The z's at <paramref name="frame"/> of the loop, over a cat whose head is placed by <paramref name="head"/> (in
    /// the picture's coordinates). Sizes follow the head, so the z's keep the game's size relative to the cat.
    /// </summary>
    public ArtNode Draw(int frame, SwfMatrix head)
    {
        var k = Scale(head) / _headScale;
        var at = new SwfMatrix(k, 0, 0, k, head.Tx, head.Ty);
        var children = new List<ArtNode>();
        foreach (var (m, alpha) in _frames[((frame % Frames) + Frames) % Frames])
        {
            if (alpha > 0.01)
            {
                children.Add(new ArtGroup(SwfMatrix.Multiply(at, m), [Fade(_glyph, alpha)]));
            }
        }

        return new ArtGroup(SwfMatrix.Identity, children);
    }

    private static ArtNode Fade(ArtNode node, double alpha) => node switch
    {
        ArtGroup g => new ArtGroup(g.Matrix, g.Children.Select(c => Fade(c, alpha)).ToList()),
        ArtShape s => s with { ColorTransform = s.ColorTransform with { Am = s.ColorTransform.Am * alpha } },
        _ => node,
    };

    private static double Scale(SwfMatrix m) => Math.Sqrt(Math.Abs((m.A * m.D) - (m.B * m.C)));
}
