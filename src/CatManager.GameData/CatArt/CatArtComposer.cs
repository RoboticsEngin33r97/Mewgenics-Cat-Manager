// Port of the cat composition in MewTree's src/catface.py (Faces.face / Faces.body and Swf.draw),
// MIT, Copyright (c) 2026 MewTree authors. Output is a neutral tree instead of SVG markup.
using CatManager.Core.Models;
using CatManager.GameData.Swf;

namespace CatManager.GameData.CatArt;

/// <summary>Part indices as stored in the save (1-based frame numbers; ≤ 0 means the part is missing).</summary>
public sealed record CatLook(
    int Head, int LeftEar, int RightEar, int LeftEye, int RightEye, int LeftEyebrow, int RightEyebrow, int Mouth,
    int Body, int Tail, int Leg1, int Leg2, int Arm1, int Arm2, int Texture, int Palette)
{
    public static CatLook From(CatAppearance a)
    {
        ArgumentNullException.ThrowIfNull(a);
        int P(BodyPartSlot s) => a[s].PartIndex;
        return new CatLook(P(BodyPartSlot.Head), P(BodyPartSlot.LeftEar), P(BodyPartSlot.RightEar), P(BodyPartSlot.LeftEye),
            P(BodyPartSlot.RightEye), P(BodyPartSlot.LeftEyebrow), P(BodyPartSlot.RightEyebrow), P(BodyPartSlot.Mouth),
            P(BodyPartSlot.Body), P(BodyPartSlot.Tail), P(BodyPartSlot.Leg1), P(BodyPartSlot.Leg2), P(BodyPartSlot.Arm1),
            P(BodyPartSlot.Arm2), a.FurTextureIndex, a.PaletteIndex);
    }
}

/// <summary>Node of a composed picture. Coordinates are twips; the y axis points down.</summary>
public abstract record ArtNode;

/// <summary>Children drawn under a transform.</summary>
public sealed record ArtGroup(SwfMatrix Matrix, IReadOnlyList<ArtNode> Children) : ArtNode;

/// <summary>Children clipped by the union of the mask shapes (given in the same space as the children).</summary>
public sealed record ArtClip(IReadOnlyList<ArtMask> Mask, IReadOnlyList<ArtNode> Children) : ArtNode;

public sealed record ArtMask(SwfShape Shape, SwfMatrix Matrix);

/// <summary>
/// A shape to draw. <paramref name="Paletted"/>: grey colours are palette slots (the game's palette shader for cat parts);
/// <paramref name="ColorTransform"/> is applied after the palette.
/// </summary>
public sealed record ArtShape(SwfDocument Document, SwfShape Shape, SwfColorTransform ColorTransform, bool Paletted) : ArtNode;

/// <summary>A composed cat: the drawing tree and the cat's 16-colour palette row.</summary>
public sealed record CatPicture(ArtNode Root, IReadOnlyList<SwfColor> Palette);

/// <summary>
/// Builds pictures of cats the way the game composes them at run time from swfs/catparts.swf
/// (CatHeadPlacements with markers for ears, eyes, eyebrows, mouth and the fur texture) and, for the whole cat,
/// the pose of the game's family tree card (swfs/familytree.swf, clip familytree_fla.cat_6).
/// Confidence: the composition rules are MewTree's reverse engineering; the art itself is the game's.
/// </summary>
public sealed class CatArtComposer
{
    public const string Placements = "CatHeadPlacements";
    public const string TreeRig = "familytree_fla.cat_6";

    private readonly SwfDocument _parts;
    private readonly SwfDocument? _tree;
    private readonly IReadOnlyList<IReadOnlyList<SwfColor>> _palette;

    public CatArtComposer(SwfDocument parts, SwfDocument? familyTree, IReadOnlyList<IReadOnlyList<SwfColor>> paletteRows)
    {
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentNullException.ThrowIfNull(paletteRows);
        if (!parts.Symbols.ContainsKey(Placements))
        {
            throw new InvalidDataException($"catparts.swf has no {Placements}");
        }

        _parts = parts;
        _tree = familyTree is not null && familyTree.Symbols.ContainsKey(TreeRig) ? familyTree : null;
        _palette = paletteRows;
    }

    public bool CanDrawBody => _tree is not null;

    public static CatArtComposer Load(GpakArchive gpak)
    {
        ArgumentNullException.ThrowIfNull(gpak);
        var parts = SwfDocument.Load(gpak.Read("swfs/catparts.swf"));
        var tree = gpak.Contains("swfs/familytree.swf") ? SwfDocument.Load(gpak.Read("swfs/familytree.swf")) : null;
        return new CatArtComposer(parts, tree, PalettePng.ReadRows(gpak.Read("textures/palette.png")));
    }

    private IReadOnlyList<SwfColor> PaletteRow(int index) =>
        _palette.Count == 0 ? [] : _palette[index >= 0 && index < _palette.Count ? index : 0];

    /// <summary>The head with its face parts; null if nothing could be drawn.</summary>
    public CatPicture? Face(CatLook look)
    {
        ArgumentNullException.ThrowIfNull(look);
        var root = Draw(_parts, _parts.Symbols[Placements], Math.Max(0, look.Head - 1), FaceOverrides(look), 0, SwfColorTransform.Identity);
        return root is null ? null : new CatPicture(root, PaletteRow(look.Palette));
    }

    /// <summary>The whole cat in the family tree pose; falls back to null when familytree.swf is unavailable.</summary>
    public CatPicture? Body(CatLook look)
    {
        ArgumentNullException.ThrowIfNull(look);
        if (_tree is null)
        {
            return null;
        }

        var ov = FaceOverrides(look);
        ov["tail"] = Part("CatTail", look.Tail);
        ov["body"] = Part("CatBody", look.Body);
        ov["leg1"] = Part("CatLeg", look.Leg1);
        ov["leg2"] = Part("CatLeg", look.Leg2);
        ov["arm1"] = Part("CatLeg", look.Arm1);
        ov["arm2"] = Part("CatLeg", look.Arm2);
        ov["head"] = Part(Placements, look.Head);
        ov["aux"] = Override.Hidden;
        var root = Draw(_tree, _tree.Symbols[TreeRig], 0, ov, 0, SwfColorTransform.Identity);
        return root is null ? null : new CatPicture(root, PaletteRow(look.Palette));
    }

    private sealed record Override(bool Hide = false, string? Symbol = null, int Frame = 0, bool PositionOnly = false, (int Id, int Frame)? Extra = null)
    {
        public static Override Hidden { get; } = new(Hide: true);
    }

    private Dictionary<string, Override> FaceOverrides(CatLook look) => new(StringComparer.Ordinal)
    {
        ["tex"] = new Override(Frame: Math.Max(0, look.Texture - 1)),
        ["scars"] = Override.Hidden,
        ["greyhair"] = Override.Hidden,
        ["wrinkles"] = Override.Hidden,
        ["lear"] = Part("CatEar", look.LeftEar),
        ["rear"] = Part("CatEar", look.RightEar),
        ["leye"] = Part("CatEye", look.LeftEye, positionOnly: true, brow: look.LeftEyebrow),
        ["reye"] = Part("CatEye", look.RightEye, positionOnly: true, brow: look.RightEyebrow),
        ["mouth"] = Part("CatMouth", look.Mouth, positionOnly: true),
        ["ahead"] = Override.Hidden,
        ["aface"] = Override.Hidden,
        ["aneck"] = Override.Hidden,
    };

    private Override Part(string symbol, int index, bool positionOnly = false, int brow = 0)
    {
        if (index <= 0 || !_parts.Symbols.TryGetValue(symbol, out var id) || index > _parts.FrameCount(id))
        {
            return Override.Hidden;
        }

        (int, int)? extra = brow > 0 && _parts.Symbols.TryGetValue("CatEyebrow", out var browId) ? (browId, brow - 1) : null;
        return new Override(Symbol: symbol, Frame: index - 1, PositionOnly: positionOnly, Extra: extra);
    }

    private ArtNode? Draw(SwfDocument doc, int id, int frame, Dictionary<string, Override> ov, int depth, SwfColorTransform cx)
    {
        switch (doc.KindOf(id))
        {
            case SwfCharacterKind.Shape:
                return new ArtShape(doc, doc.Shape(id), cx, ReferenceEquals(doc, _parts));
            case SwfCharacterKind.Sprite when depth <= 12:
                break;
            default:
                return null;
        }

        frame = Math.Clamp(frame, 0, doc.FrameCount(id) - 1);
        var children = new List<ArtNode>();
        var clips = new Stack<(int ClipDepth, List<ArtNode> Outer, List<ArtMask> Mask)>();
        foreach (var e in doc.DisplayList(id, frame))
        {
            while (clips.Count > 0 && e.Depth > clips.Peek().ClipDepth)
            {
                children = CloseClip(clips.Pop(), children);
            }

            if (e.CharacterId is not int cid)
            {
                continue;
            }

            var child = cid;
            var childFrame = 0;
            var m = e.Matrix;
            (int Id, int Frame)? extra = null;
            var d = doc;
            if (ov.TryGetValue(e.Name.Length > 0 ? e.Name : "#" + cid, out var o))
            {
                if (o.Hide)
                {
                    continue;
                }

                if (o.Symbol is not null)
                {
                    d = _parts;
                    if (!d.Symbols.TryGetValue(o.Symbol, out child))
                    {
                        continue;
                    }
                }

                childFrame = o.Frame;
                extra = o.Extra;
                if (o.PositionOnly)
                {
                    m = new SwfMatrix(m.A < 0 ? -1 : 1, 0, 0, 1, m.Tx, m.Ty);
                }
            }

            if (e.ClipDepth > 0)
            {
                var mask = new List<ArtMask>();
                CollectMask(d, child, childFrame, m, 0, mask);
                clips.Push((e.ClipDepth, children, mask));
                children = [];
                continue;
            }

            var childCx = e.ColorTransform is { } t ? SwfColorTransform.Compose(cx, t) : cx;
            var drawn = new List<ArtNode>(2);
            if (Draw(d, child, childFrame, ov, depth + 1, childCx) is { } n1)
            {
                drawn.Add(n1);
            }

            if (extra is { } x && Draw(d, x.Id, x.Frame, ov, depth + 1, childCx) is { } n2)
            {
                drawn.Add(n2);
            }

            if (drawn.Count > 0)
            {
                children.Add(new ArtGroup(m, drawn));
            }
        }

        while (clips.Count > 0)
        {
            children = CloseClip(clips.Pop(), children);
        }

        return children.Count == 0 ? null : new ArtGroup(SwfMatrix.Identity, children);
    }

    private static List<ArtNode> CloseClip((int ClipDepth, List<ArtNode> Outer, List<ArtMask> Mask) clip, List<ArtNode> clipped)
    {
        if (clipped.Count > 0 && clip.Mask.Count > 0)
        {
            clip.Outer.Add(new ArtClip(clip.Mask, clipped));
        }

        return clip.Outer;
    }

    /// <summary>A mask layer flattened to shapes (fills only, like Flash) in the parent's space.</summary>
    private static void CollectMask(SwfDocument doc, int id, int frame, SwfMatrix m, int depth, List<ArtMask> into)
    {
        switch (doc.KindOf(id))
        {
            case SwfCharacterKind.Shape:
                into.Add(new ArtMask(doc.Shape(id), m));
                break;
            case SwfCharacterKind.Sprite when depth < 8:
                foreach (var e in doc.DisplayList(id, Math.Min(frame, doc.FrameCount(id) - 1)))
                {
                    if (e.CharacterId is int c && e.ClipDepth == 0)
                    {
                        CollectMask(doc, c, 0, SwfMatrix.Multiply(m, e.Matrix), depth + 1, into);
                    }
                }

                break;
        }
    }

    /// <summary>The game's palette shader: a grey colour picks entry round(r·15/255) of the cat's palette row.</summary>
    public static SwfColor ResolvePalette(SwfColor c, IReadOnlyList<SwfColor> row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.Count < 16 || Math.Abs(c.R - c.G) > 1 || Math.Abs(c.R - c.B) > 1)
        {
            return c;
        }

        var p = row[(int)(c.R / 255.0 * 15 + 0.5)];
        return new SwfColor(p.R, p.G, p.B, c.A);
    }
}
