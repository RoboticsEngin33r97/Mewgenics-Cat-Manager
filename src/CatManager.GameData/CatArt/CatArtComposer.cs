// Port of the cat composition in MewTree's src/catface.py (Faces.face / Faces.body and Swf.draw),
// MIT, Copyright (c) 2026 MewTree authors. Output is a neutral tree instead of SVG markup.
using CatManager.Core.Models;
using CatManager.GameData.Swf;

namespace CatManager.GameData.CatArt;

/// <summary>Part indices as stored in the save (1-based frame numbers; ≤ 0 means the part is missing).</summary>
public sealed record CatLook(
    int Head, int LeftEar, int RightEar, int LeftEye, int RightEye, int LeftEyebrow, int RightEyebrow, int Mouth,
    int Body, int Tail, int Leg1, int Leg2, int Arm1, int Arm2, int Texture, int Palette, WornItems? Worn = null)
{
    public static CatLook From(CatAppearance a)
    {
        ArgumentNullException.ThrowIfNull(a);
        int P(BodyPartSlot s) => a[s].PartIndex;
        return new CatLook(P(BodyPartSlot.Head), P(BodyPartSlot.LeftEar), P(BodyPartSlot.RightEar), P(BodyPartSlot.LeftEye),
            P(BodyPartSlot.RightEye), P(BodyPartSlot.LeftEyebrow), P(BodyPartSlot.RightEyebrow), P(BodyPartSlot.Mouth),
            P(BodyPartSlot.Body), P(BodyPartSlot.Tail), P(BodyPartSlot.Leg1), P(BodyPartSlot.Leg2), P(BodyPartSlot.Arm1),
            P(BodyPartSlot.Arm2), a.FurTextureIndex, a.PaletteIndex, a.Worn is { IsEmpty: false } w ? w : null);
    }
}

/// <summary>Node of a composed picture. Coordinates are twips; the y axis points down.</summary>
public abstract record ArtNode;

/// <summary>Children drawn under a transform.</summary>
public sealed record ArtGroup(SwfMatrix Matrix, IReadOnlyList<ArtNode> Children) : ArtNode;

/// <summary>Children clipped by the union of the mask shapes (given in the same space as the children).</summary>
public sealed record ArtClip(IReadOnlyList<ArtMask> Mask, IReadOnlyList<ArtNode> Children) : ArtNode;

public sealed record ArtMask(SwfShape Shape, SwfMatrix Matrix)
{
    /// <summary>One square pixel of the game's art, in square twips (20 twips to the pixel).</summary>
    public const double SpeckArea = 20 * 20;

    /// <summary>
    /// Whether fill <paramref name="index"/> of the mask is a stray speck: some of the game's masks are, or carry beside
    /// the real shape, a sliver far smaller than a pixel (13 by 6 twips on some fur patterns). The game shows nothing
    /// there, but a renderer that smooths the mask's edge lets the clipped fur show through as a faint light dot beside
    /// the cat. Pieces under one square pixel, once placed by <see cref="Matrix"/>, are left out of the mask.
    /// </summary>
    public bool IsSpeck(int index) =>
        Area(Shape.Fills[index].Segments) * Math.Abs((Matrix.A * Matrix.D) - (Matrix.B * Matrix.C)) < SpeckArea;

    /// <summary>
    /// The area enclosed by a fill's edges, in square twips: the shoelace sum over its loops, each quadratic edge
    /// counted exactly (⅓(P0×C + C×P2) + ⅙(P0×P2)). Each loop counts by its size, whichever way it winds, so a hole
    /// adds rather than subtracts: an upper bound, which can never make a real piece of a mask pass for a speck.
    /// </summary>
    public static double Area(IReadOnlyList<SwfSegment> segments)
    {
        ArgumentNullException.ThrowIfNull(segments);
        double total = 0, loop = 0;
        SwfPoint? pos = null;
        foreach (var s in segments)
        {
            if (pos != s.Start)
            {
                total += Math.Abs(loop);
                loop = 0;
            }

            loop += s.Control is { } c
                ? ((Cross(s.Start, c) + Cross(c, s.End)) / 3.0) + (Cross(s.Start, s.End) / 6.0)
                : Cross(s.Start, s.End) / 2.0;
            pos = s.End;
        }

        return total + Math.Abs(loop);

        static double Cross(SwfPoint a, SwfPoint b) => ((double)a.X * b.Y) - ((double)a.Y * b.X);
    }
}

/// <summary>
/// A shape to draw. <paramref name="Paletted"/>: grey colours are palette slots (the game's palette shader for cat parts);
/// <paramref name="ColorTransform"/> is applied after the palette.
/// </summary>
public sealed record ArtShape(SwfDocument Document, SwfShape Shape, SwfColorTransform ColorTransform, bool Paletted) : ArtNode;

/// <summary>A composed cat: the drawing tree and the cat's 16-colour palette row.</summary>
public sealed record CatPicture(ArtNode Root, IReadOnlyList<SwfColor> Palette);

/// <summary>Face state laid over an animation: closed eyes (blink, sleep) and an open mouth (meow) or a smile (an open mouth wins).</summary>
[Flags]
public enum CatFace
{
    Normal = 0,
    EyesClosed = 1,
    MouthOpen = 2,
    MouthSmile = 4,
}

/// <summary>An animation of swfs/catanis.swf: a frame label of the CatTest clip and the length of its timeline.</summary>
public sealed record CatAnimationInfo(string Label, int Frames, double FrameRate);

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
    public const string AnimationRoot = "CatTest";

    /// <summary>The house cat of swfs/2d_catanis.swf: the rig the game draws cats with in the house.</summary>
    public const string HouseRoot = "FlatCat";

    /// <summary>Prefix of an animation of the house rig, e.g. "house:playfulRoll".</summary>
    public const string HousePrefix = "house:";

    /// <summary>The clip of swfs/catanis2.swf that continues <see cref="AnimationRoot"/>, with the same slots and coordinates.</summary>
    public const string MoreAnimationsRoot = "_Append_CatTest";

    /// <summary>The cat of the game's event screen (swfs/events.swf).</summary>
    public const string EventRoot = "events_fla.Symbol7_253";

    private const string EventPrefix = "event:";

    /// <summary>The cat of the event screen after a good result, in the part the game loops: it sits and smiles, stars behind it.</summary>
    public const string GoodResult = EventPrefix + "resultGood";

    /// <summary>
    /// The cat of the event screen after a very good result, in the part the game loops: it bobs with joy. Without the
    /// somersault that leads into it and the splash of light under the cat.
    /// </summary>
    public const string VeryGoodResult = EventPrefix + "resultVeryGood";

    /// <summary>One bob of <see cref="VeryGoodResult"/>; the game's loop is the same bob six times.</summary>
    private const int BobFrames = 24;

    private readonly SwfDocument _parts;
    private readonly bool _plain;
    private readonly SwfDocument? _tree;
    private readonly SwfDocument? _anis;
    private readonly int _root;
    /// <summary>The other rigs, by the prefix of their labels, or by a whole label for one animation.</summary>
    private readonly Dictionary<string, Rig> _rigs = new(StringComparer.Ordinal);

    /// <summary>The rest of this rig's animations, which the game keeps in a second file (swfs/catanis2.swf).</summary>
    private Rig? _more;

    /// <summary>What an event clip shows besides the cat's own parts: null everything, false nothing, true its shapes.</summary>
    private bool? _scenery;
    private readonly Dictionary<string, int> _labels = new(StringComparer.Ordinal);
    private readonly HashSet<int> _markers = [];
    private readonly IReadOnlyList<IReadOnlyList<SwfColor>> _palette;
    private readonly IReadOnlyDictionary<string, FaceExpression> _expressions = new Dictionary<string, FaceExpression>();

    /// <summary>Where the far front paw (arm2) holds a weapon: the weapon marker relative to the paw; null when unknown.</summary>
    private SwfMatrix? _grip;

    /// <summary>The weapon animation the grip is read from, and how the grip is found in it.</summary>
    public const string GripAnimation = "weaponstabF";

    private CatArtComposer(SwfDocument plain)
    {
        _parts = plain;
        _plain = true;
        _palette = [];
    }

    /// <summary>
    /// Any symbol of any SWF at one frame, drawn as it is (no cat parts, no palette shader): ability, passive, disorder and
    /// status icons. Null when it draws nothing.
    /// </summary>
    public static ArtNode? DrawSymbol(SwfDocument doc, int id, int frame)
    {
        ArgumentNullException.ThrowIfNull(doc);
        return new CatArtComposer(doc).Draw(doc, id, frame, new Dictionary<string, Override>(StringComparer.Ordinal), 0, SwfColorTransform.Identity, null);
    }

    public CatArtComposer(SwfDocument parts, SwfDocument? familyTree, IReadOnlyList<IReadOnlyList<SwfColor>> paletteRows, SwfDocument? animations = null, string animationRoot = AnimationRoot,
        IReadOnlyDictionary<string, FaceExpression>? expressions = null)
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
        _expressions = expressions ?? _expressions;
        if (animations is not null && animations.Symbols.TryGetValue(animationRoot, out var root))
        {
            _anis = animations;
            _root = root;
            foreach (var (frame, label) in animations.FrameLabels(root))
            {
                _labels.TryAdd(label, frame);
            }

            // Editor markers in the animation clips (effect placeholders, 3D points): never drawn by the game.
            foreach (var (name, id) in animations.Symbols)
            {
                if (name.Contains("MARKER", StringComparison.Ordinal) || name.Contains("PLACEHOLDER", StringComparison.Ordinal) || name.Contains("PointMarker", StringComparison.Ordinal))
                {
                    _markers.Add(id);
                }
            }

            _grip = FindGrip();
        }
    }

    /// <summary>
    /// The weapon's place relative to the far front paw, read from the first frame of the game's weapon stab
    /// (<see cref="GripAnimation"/>) that shows both. Other poses hold the weapon the same way (ESTIMATED: the game
    /// itself only draws a weapon in its weapon animations).
    /// </summary>
    private SwfMatrix? FindGrip()
    {
        if (_anis is null || !_labels.TryGetValue(GripAnimation, out var at))
        {
            return null;
        }

        foreach (var e in _anis.DisplayList(_root, at))
        {
            if (e.CharacterId is not int clip || _anis.KindOf(clip) != SwfCharacterKind.Sprite || _markers.Contains(clip))
            {
                continue;
            }

            for (var f = 0; f < _anis.FrameCount(clip); f++)
            {
                var list = _anis.DisplayList(clip, f);
                if (list.FirstOrDefault(p => p.Name == WeaponMarker) is { } weapon && list.FirstOrDefault(p => p.Name == "arm2") is { } arm)
                {
                    return SwfMatrix.Multiply(arm.Matrix.Invert(), weapon.Matrix);
                }
            }
        }

        return null;
    }

    /// <summary>True when the game's weapon animation told where a paw holds a weapon.</summary>
    public bool KnowsGrip => _grip is not null;

    /// <summary>
    /// One body part on its own, as the game draws it on the cat (the cat's fur texture and palette): the head with its
    /// face, or an ear, eye, eyebrow, mouth, body, tail or leg at the part index of <paramref name="slot"/>. Null when the
    /// game has no such picture. Used to show a mutation or birth defect.
    /// </summary>
    public CatPicture? PartPicture(CatLook look, BodyPartSlot slot)
    {
        ArgumentNullException.ThrowIfNull(look);
        if (slot == BodyPartSlot.Head)
        {
            return Face(look with { Worn = null });
        }

        var (symbol, index) = slot switch
        {
            BodyPartSlot.LeftEar => ("CatEar", look.LeftEar),
            BodyPartSlot.RightEar => ("CatEar", look.RightEar),
            BodyPartSlot.LeftEye => ("CatEye", look.LeftEye),
            BodyPartSlot.RightEye => (RightEye("CatEye"), look.RightEye),
            BodyPartSlot.LeftEyebrow => ("CatEyebrow", look.LeftEyebrow),
            BodyPartSlot.RightEyebrow => ("CatEyebrow", look.RightEyebrow),
            BodyPartSlot.Mouth => ("CatMouth", look.Mouth),
            BodyPartSlot.Body => ("CatBody", look.Body),
            BodyPartSlot.Tail => ("CatTail", look.Tail),
            BodyPartSlot.Leg1 => ("CatLeg", look.Leg1),
            BodyPartSlot.Leg2 => ("CatLeg", look.Leg2),
            BodyPartSlot.Arm1 => ("CatLeg", look.Arm1),
            BodyPartSlot.Arm2 => ("CatLeg", look.Arm2),
            _ => ("", 0),
        };
        if (index <= 0 || !_parts.Symbols.TryGetValue(symbol, out var id) || index > _parts.FrameCount(id))
        {
            return null;
        }

        var ov = FaceOverrides(look with { Worn = null }, CatFace.Normal);
        ov["aux"] = Override.Hidden;
        var root = Draw(_parts, id, index - 1, ov, 0, SwfColorTransform.Identity, null);
        if (root is null)
        {
            return null;
        }

        // An eye or a mouth is small; its eyebrow belongs with it, as on the cat.
        if (slot is BodyPartSlot.LeftEye or BodyPartSlot.RightEye
            && (slot == BodyPartSlot.LeftEye ? look.LeftEyebrow : look.RightEyebrow) is > 0 and var brow
            && _parts.Symbols.TryGetValue("CatEyebrow", out var browId) && brow <= _parts.FrameCount(browId)
            && Draw(_parts, browId, brow - 1, ov, 0, SwfColorTransform.Identity, null) is { } b)
        {
            var x = Expression(FaceExpression.DefaultName);
            root = new ArtGroup(SwfMatrix.Identity, [root, new ArtGroup(BrowAt(x.BrowUp.Left, x.BrowRotation.Left), [b])]);
        }

        return new CatPicture(root, PaletteRow(look.Palette));
    }

    /// <summary>
    /// An item's picture as the game's menus show it (swfs/catparts.swf <c>&lt;slot&gt;Icon</c> at the item's 1-based
    /// <paramref name="frame"/>, without the slot placeholder the game fills in), in the item's own colours: the game draws items the same on every
    /// cat. Null when unknown.
    /// </summary>
    public CatPicture? ItemPicture(string slot, int frame)
    {
        ArgumentNullException.ThrowIfNull(slot);
        if (IconClip(slot) is not { } clip || !_parts.Symbols.TryGetValue(clip, out var id) || frame < 1 || frame > _parts.FrameCount(id))
        {
            return null;
        }

        var ov = new Dictionary<string, Override>(StringComparer.Ordinal) { ["sloticon"] = Override.Hidden, ["rarity"] = Override.Hidden };
        var root = Draw(_parts, id, frame - 1, ov, 0, SwfColorTransform.Identity, null);
        return root is null ? null : new CatPicture(Unpaletted(root), []);
    }

    /// <summary>The clip of the crown a retired cat wears (swfs/catparts.swf), found by name as the game's file names it.</summary>
    public const string CrownClip = "housecrown";

    /// <summary>
    /// The crown a retired cat wears, at a 0-based frame of the game's crown clip (16 crowns, then the same 16 burning for a
    /// Super Retired cat; see <see cref="CatManager.Core.Colony.Retirement"/>). Null when the clip or frame is missing or draws nothing.
    /// </summary>
    public CatPicture? CrownPicture(int frame)
    {
        var id = _parts.Symbols.Where(s => s.Key.Contains(CrownClip, StringComparison.OrdinalIgnoreCase)).Select(s => (int?)s.Value).FirstOrDefault();
        if (id is not { } clip || frame < 0 || frame >= _parts.FrameCount(clip))
        {
            return null;
        }

        var root = CatArtComposer.DrawSymbol(_parts, clip, frame);
        return root is null ? null : new CatPicture(Unpaletted(root), []);
    }

    /// <summary>True when swfs/catanis.swf was loaded and the cat can be animated.</summary>
    public bool CanAnimate => _anis is not null;

    public bool CanDrawBody => _tree is not null;

    /// <summary>The z's the game floats over a sleeping cat; null when unavailable.</summary>
    public SleepZs? SleepZs { get; init; }

    /// <summary>
    /// <see cref="Pose"/> with the game's z's over the head when the animation is one of sleep (<see cref="SleepZs.IsAsleep"/>).
    /// <paramref name="zFrame"/> is the frame of the z's own loop, which runs on its own clock.
    /// </summary>
    public CatPicture? PoseAsleep(CatLook look, string label, int frame, int zFrame, CatFace face = CatFace.Normal)
    {
        var picture = Pose(look, label, frame, face);
        if (picture is null || SleepZs is not { } zs || !SleepZs.IsAsleep(label) || HeadAt(label, frame) is not { } head)
        {
            return picture;
        }

        return picture with { Root = new ArtGroup(SwfMatrix.Identity, [picture.Root, zs.Draw(zFrame, head)]) };
    }

    /// <summary>
    /// Where the head is at a frame of an animation, in the coordinates of <see cref="Pose"/>'s picture (the clip's
    /// placement times the head's). Null when unknown.
    /// </summary>
    public SwfMatrix? HeadAt(string label, int frame)
    {
        if (Find(label) is var (rig, inner))
        {
            return rig.Composer.HeadAt(inner, rig.Start + frame) is { } h ? SwfMatrix.Multiply(rig.Fit, h) : null;
        }

        return PartAt(label, frame, "head");
    }

    /// <summary>The world matrix of the first part whose placement name starts with <paramref name="name"/>, at a frame of an animation of this rig.</summary>
    private SwfMatrix? PartAt(string label, int frame, string name)
    {
        if (_anis is null || !_labels.TryGetValue(label, out var at))
        {
            return null;
        }

        foreach (var e in _anis.DisplayList(_root, at))
        {
            if (e.CharacterId is not int clip || _anis.KindOf(clip) != SwfCharacterKind.Sprite || _markers.Contains(clip))
            {
                continue;
            }

            var n = _anis.FrameCount(clip);
            var head = _anis.DisplayList(clip, Math.Max(0, frame) % n).FirstOrDefault(p => p.Name.StartsWith(name, StringComparison.Ordinal));
            return head is null ? null : SwfMatrix.Multiply(e.Matrix, head.Matrix);
        }

        return null;
    }

    /// <summary>Another set of cat animations.</summary>
    /// <param name="Fit">Moves its poses to where this rig's cat stands, at this rig's size.</param>
    /// <param name="Start">The frame of its clips to begin at.</param>
    /// <param name="Frames">How many frames to play from there; null for all.</param>
    private sealed record Rig(CatArtComposer Composer, SwfMatrix Fit, int Start = 0, int? Frames = null);

    /// <summary>The other rig a label belongs to, and its label there; null for an animation of this rig.</summary>
    private (Rig Rig, string Label)? Find(string label)
    {
        var inner = label.IndexOf(':', StringComparison.Ordinal) + 1;
        if (inner > 0 && (_rigs.TryGetValue(label, out var rig) || _rigs.TryGetValue(label[..inner], out rig)))
        {
            return (rig, label[inner..]);
        }

        return _more is not null && !_labels.ContainsKey(label) && _more.Composer._labels.ContainsKey(label) ? (_more, label) : null;
    }

    private static double Scale(SwfMatrix m) => Math.Sqrt(Math.Abs((m.A * m.D) - (m.B * m.C)));

    /// <summary>Adds the animations of swfs/catanis2.swf (being petted, among others). The game appends them to the same rig.</summary>
    public void AddMoreAnimations(SwfDocument animations)
    {
        ArgumentNullException.ThrowIfNull(animations);
        var more = new CatArtComposer(_parts, null, _palette, animations, MoreAnimationsRoot, _expressions);
        if (more.CanAnimate)
        {
            more._grip = _grip;
            _more = new Rig(more, SwfMatrix.Identity);
        }
    }

    /// <summary>
    /// Adds <see cref="GoodResult"/> and <see cref="VeryGoodResult"/> from swfs/events.swf, keeping only what they need of it.
    /// The cat gets the size of the combat rig's cat and its near feet stand where that one's do when idle; that fit is
    /// ESTIMATED.
    /// </summary>
    public void AddEventResults(SwfDocument events)
    {
        ArgumentNullException.ThrowIfNull(events);
        AddEventResult(events, GoodResult, null, scenery: true);
        AddEventResult(events, VeryGoodResult, BobFrames, scenery: false);
    }

    private void AddEventResult(SwfDocument events, string label, int? frames, bool scenery)
    {
        var name = label[EventPrefix.Length..];
        if (!events.Symbols.TryGetValue(EventRoot, out var root)
            || events.FrameLabels(root).FirstOrDefault(l => l.Label == name) is not { Label: not null } at
            || events.DisplayList(root, at.Frame).Select(p => p.CharacterId).OfType<int>().FirstOrDefault(c => events.KindOf(c) == SwfCharacterKind.Sprite) is not (> 0 and var clip)
            || events.FrameLabels(clip).FirstOrDefault(l => l.Label == "loop") is not { Label: not null } loop)
        {
            return;
        }

        var all = new CatArtComposer(_parts, null, _palette, events, EventRoot, _expressions);
        if (PartAt("idleF", 0, "head") is not { } head || PartAt("idleF", 0, "leg1") is not { } leg || PartAt("idleF", 0, "arm1") is not { } arm
            || all.PartAt("idle", 0, "head") is not { } eventHead || all.PartAt(name, loop.Frame, "leg1") is not { } eventLeg
            || all.PartAt(name, loop.Frame, "arm1") is not { } eventArm)
        {
            return;
        }

        var k = Scale(head) / Scale(eventHead);
        var fit = new SwfMatrix(k, 0, 0, k, ((leg.Tx + arm.Tx) - ((eventLeg.Tx + eventArm.Tx) * k)) / 2, ((leg.Ty + arm.Ty) - ((eventLeg.Ty + eventArm.Ty) * k)) / 2);
        var shapes = scenery
            ? Enumerable.Range(loop.Frame, events.FrameCount(clip) - loop.Frame).SelectMany(f => events.DisplayList(clip, f))
                .Select(p => p.CharacterId).OfType<int>().Where(c => events.KindOf(c) == SwfCharacterKind.Shape).Distinct()
            : [];
        var kept = new CatArtComposer(_parts, null, _palette, events.Only([root, clip, .. shapes]), EventRoot, _expressions) { _scenery = scenery, _grip = _grip };
        _rigs[label] = new Rig(kept, fit, loop.Frame, frames);
    }

    /// <summary>
    /// Adds the house rig (swfs/2d_catanis.swf, FlatCat): the game draws cats in the house with it, and it has
    /// animations the combat rig lacks (rolling on the back). Its poses are scaled and moved so that the body stands
    /// where the combat rig's body stands when idle (both rigs drawn with the same parts); that fit is ESTIMATED.
    /// </summary>
    public void AddHouseRig(SwfDocument houseAnimations)
    {
        ArgumentNullException.ThrowIfNull(houseAnimations);
        var house = new CatArtComposer(_parts, null, _palette, houseAnimations, HouseRoot, _expressions);
        if (!house.CanAnimate || PartAt("idleF", 0, "body") is not { } body || house.PartAt("standingIdle", 0, "body") is not { } houseBody)
        {
            return;
        }

        var k = Scale(body) / Scale(houseBody);
        house._grip = _grip;
        _rigs[HousePrefix] = new Rig(house, new SwfMatrix(k, 0, 0, k, body.Tx - (houseBody.Tx * k), body.Ty - (houseBody.Ty * k)));
    }

    public static CatArtComposer Load(GpakArchive gpak)
    {
        ArgumentNullException.ThrowIfNull(gpak);
        var parts = SwfDocument.Load(gpak.Read("swfs/catparts.swf"));
        var tree = gpak.Contains("swfs/familytree.swf") ? SwfDocument.Load(gpak.Read("swfs/familytree.swf")) : null;
        var anis = gpak.Contains("swfs/catanis.swf") ? SwfDocument.Load(gpak.Read("swfs/catanis.swf")) : null;
        var composer = new CatArtComposer(parts, tree, PalettePng.ReadRows(gpak.Read("textures/palette.png")), anis, expressions: Expressions(gpak)) { SleepZs = SleepZs.Load(gpak) };
        if (anis is not null && gpak.Contains("swfs/2d_catanis.swf"))
        {
            composer.AddHouseRig(SwfDocument.Load(gpak.Read("swfs/2d_catanis.swf")));
        }

        if (anis is not null && gpak.Contains("swfs/catanis2.swf"))
        {
            composer.AddMoreAnimations(SwfDocument.Load(gpak.Read("swfs/catanis2.swf")));
        }

        // Not on the phone: the file is over 100 MB, so it is not copied there.
        if (anis is not null && gpak.Contains("swfs/events.swf"))
        {
            composer.AddEventResults(SwfDocument.Load(gpak.Read("swfs/events.swf")));
        }

        return composer;
    }

    /// <summary>The game's face layouts; null (the built-in default is used) when the file is missing or damaged.</summary>
    private static IReadOnlyDictionary<string, FaceExpression>? Expressions(GpakArchive gpak)
    {
        try
        {
            return gpak.Contains("data/catgen.gon")
                ? FaceExpression.Read(GonParser.Parse(System.Text.Encoding.UTF8.GetString(gpak.Read("data/catgen.gon")), lenient: true))
                : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private FaceExpression Expression(string name) =>
        _expressions.TryGetValue(name, out var e) || _expressions.TryGetValue(FaceExpression.DefaultName, out e) ? e : FaceExpression.Default;

    private IReadOnlyList<SwfColor> PaletteRow(int index) =>
        _palette.Count == 0 ? [] : _palette[index >= 0 && index < _palette.Count ? index : 0];

    /// <summary>The head with its face parts; null if nothing could be drawn.</summary>
    public CatPicture? Face(CatLook look, CatFace face = CatFace.Normal)
    {
        ArgumentNullException.ThrowIfNull(look);
        var root = Draw(_parts, _parts.Symbols[Placements], Math.Max(0, look.Head - 1), FaceOverrides(look, face), 0, SwfColorTransform.Identity, null);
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

        var root = Draw(_tree, _tree.Symbols[TreeRig], 0, BodyOverrides(look, CatFace.Normal), 0, SwfColorTransform.Identity, null);
        return root is null ? null : new CatPicture(root, PaletteRow(look.Palette));
    }

    /// <summary>The animations available: frame labels of CatTest and its second file, and those of the other rigs with their prefix.</summary>
    public IReadOnlyCollection<string> AnimationLabels =>
    [
        .. _labels.Keys,
        .. _more?.Composer._labels.Keys.Where(l => !_labels.ContainsKey(l)) ?? [],
        .. _rigs.SelectMany(r => r.Key[^1] == ':' ? r.Value.Composer._labels.Keys.Select(l => r.Key + l) : [r.Key]),
    ];

    /// <summary>The length of an animation: the timeline of the clip the game shows at that label. Null when unknown.</summary>
    public CatAnimationInfo? Animation(string label)
    {
        if (Find(label) is var (rig, inner))
        {
            return rig.Composer.Animation(inner) is { } info ? info with { Label = label, Frames = rig.Frames ?? (info.Frames - rig.Start) } : null;
        }

        if (_anis is null || !_labels.TryGetValue(label, out var at))
        {
            return null;
        }

        var clip = _anis.DisplayList(_root, at)
            .Select(e => e.CharacterId).OfType<int>()
            .FirstOrDefault(id => _anis.KindOf(id) == SwfCharacterKind.Sprite && !_markers.Contains(id));
        return clip == 0 ? null : new CatAnimationInfo(label, _anis.FrameCount(clip), _anis.FrameRate);
    }

    /// <summary>
    /// The whole cat at one frame of an animation, posed by the game's own clip (CatTest at <paramref name="label"/>, its
    /// clip advanced <paramref name="frame"/> frames), with the cat's own parts in the named slots. Face names the clip
    /// gives the head (e.g. head_eyes_closed) are applied on top of <paramref name="face"/>. Null when unavailable.
    /// </summary>
    public CatPicture? Pose(CatLook look, string label, int frame, CatFace face = CatFace.Normal)
    {
        ArgumentNullException.ThrowIfNull(look);
        if (Find(label) is var (rig, inner))
        {
            return rig.Composer.Pose(look, inner, rig.Start + Math.Max(0, frame), face) is { } p ? p with { Root = new ArtGroup(rig.Fit, [p.Root]) } : null;
        }

        if (_anis is null || !_labels.TryGetValue(label, out var at))
        {
            return null;
        }

        var cache = new Dictionary<(CatFace, FaceExpression), Dictionary<string, Override>>();
        Dictionary<string, Override> Overrides(CatFace f, FaceExpression expression) =>
            cache.TryGetValue((f, expression), out var d) ? d : cache[(f, expression)] = BodyOverrides(look, f, expression);
        var root = Draw(_anis, _root, at, Overrides(face, Expression(FaceExpression.DefaultName)), 0, SwfColorTransform.Identity, new Animate(Math.Max(0, frame), face, Overrides));
        return root is null ? null : new CatPicture(root, PaletteRow(look.Palette));
    }

    /// <summary>Animation state passed down while drawing: frames since the root label (only at the root), and the face.</summary>
    private sealed record Animate(int RootElapsed, CatFace Face, Func<CatFace, FaceExpression, Dictionary<string, Override>> Overrides);

    private Dictionary<string, Override> BodyOverrides(CatLook look, CatFace face, FaceExpression? expression = null)
    {
        var ov = FaceOverrides(look, face, expression);
        ov["tail"] = Part("CatTail", look.Tail);
        ov["body"] = Part("CatBody", look.Body);
        ov["leg1"] = Part("CatLeg", look.Leg1);
        ov["leg2"] = Part("CatLeg", look.Leg2);
        ov["arm1"] = Part("CatLeg", look.Arm1);
        ov["arm2"] = Part("CatLeg", look.Arm2);
        ov["head"] = Part(Placements, look.Head);
        ov["aux"] = Override.Hidden;
        ov[WeaponMarker] = Item(WeaponClip, null, look.Worn?.Weapon ?? 0);
        return ov;
    }

    /// <param name="Back">A second symbol drawn at the same place behind everything else of the parent (an item's back half).</param>
    /// <param name="Behind">Draw the symbol itself behind everything else of the parent too (the ears and a neck item sit under the head).</param>
    /// <param name="Extra">A second symbol drawn over this one, placed relative to it (an eye's eyebrow).</param>
    /// <param name="Shift">A move in the parent's space on top of the marker's place (the face's offset).</param>
    /// <param name="Turn">A turn about the marker's own point (an ear's).</param>
    /// <param name="Plain">Draw the symbol as it is, without the cat's overrides (items have parts of their own named like the cat's).</param>
    private sealed record Override(bool Hide = false, string? Symbol = null, int Frame = 0, bool PositionOnly = false, (int Id, int Frame, SwfMatrix At)? Extra = null, string? Back = null, bool Plain = false, bool Behind = false, SwfMatrix? Shift = null, SwfMatrix? Turn = null)
    {
        public static Override Hidden { get; } = new(Hide: true);
    }

    /// <summary>The marker the game's weapon animations place the weapon at (catanis.swf).</summary>
    public const string WeaponMarker = "weapon";

    /// <summary>
    /// Suffix catanis.swf adds to a front paw's name when the claws are out (arm1_claws, arm2_claws). The claws are the
    /// paw's <c>aux</c> clip in catparts.swf (frame 1: claws, frame 2: none), the same on every paw.
    /// </summary>
    public const string ClawsSuffix = "_claws";

    public const string WeaponClip = "Weapon";
    public const string TrinketClip = "Trinket";

    /// <summary>
    /// The clip the game draws a worn item of a slot with (swfs/catparts.swf): the front half, and the back half drawn behind
    /// the head; null for a slot it does not draw on the cat. Head, face and neck items sit at the head's markers
    /// (ahead, aface, aneck); the weapon at the marker of the weapon animations. The game never draws a trinket on the cat.
    /// </summary>
    public static (string Front, string? Back)? WornClips(string slot) => slot.ToUpperInvariant() switch
    {
        "HEAD" => ("HeadItemF", "HeadItemB"),
        "FACE" => ("FaceItemF", "FaceItemB"),
        "NECK" => ("NeckItemF", "NeckItemB"),
        "WEAPON" => (WeaponClip, null),
        _ => null,
    };

    /// <summary>The clip of an item's picture in the game's menus (swfs/catparts.swf), by slot; null when unknown.</summary>
    public static string? IconClip(string slot) => slot.ToUpperInvariant() switch
    {
        "HEAD" => "HeadItemIcon",
        "FACE" => "FaceItemIcon",
        "NECK" => "NeckItemIcon",
        "WEAPON" => "WeaponIcon",
        "TRINKET" => "TrinketIcon",
        _ => null,
    };

    private Override Item(string front, string? back, int frame, bool behind = false) =>
        frame >= 1 && _parts.Symbols.TryGetValue(front, out var id) && frame <= _parts.FrameCount(id)
            ? new Override(Symbol: front, Frame: frame - 1, Back: back is not null && _parts.Symbols.ContainsKey(back) ? back : null, Plain: true, Behind: behind)
            : Override.Hidden;

    private Dictionary<string, Override> FaceOverrides(CatLook look, CatFace face, FaceExpression? expression = null)
    {
        var x = expression ?? Expression(FaceExpression.DefaultName);
        var shift = SwfMatrix.Identity with { Tx = x.OffsetX * TwipsPerPixel, Ty = x.OffsetY * TwipsPerPixel };
        return new(StringComparer.Ordinal)
        {
            ["tex"] = new Override(Frame: Math.Max(0, look.Texture - 1)),
            [HeadTexture] = new Override(Frame: Math.Max(0, look.Texture - 1), Shift: shift),
            ["scars"] = Override.Hidden,
            ["greyhair"] = Override.Hidden,
            ["wrinkles"] = Override.Hidden,
            ["lear"] = Part("CatEar", look.LeftEar) with { Behind = true, Turn = Rotation(x.EarRotation.Left) },
            ["rear"] = Part("CatEar", look.RightEar) with { Behind = true, Turn = Rotation(x.EarRotation.Right) },
            ["leye"] = Part((face & CatFace.EyesClosed) != 0 ? "CatEyeClosed" : "CatEye", look.LeftEye, positionOnly: true, brow: look.LeftEyebrow, browAt: BrowAt(x.BrowUp.Left, x.BrowRotation.Left)) with { Shift = shift },
            ["reye"] = Part(RightEye((face & CatFace.EyesClosed) != 0 ? "CatEyeClosed" : "CatEye"), look.RightEye, positionOnly: true, brow: look.RightEyebrow, browAt: BrowAt(x.BrowUp.Right, x.BrowRotation.Right)) with { Shift = shift },
            ["mouth"] = Part((face & CatFace.MouthOpen) != 0 ? "CatMouthOpen" : (face & CatFace.MouthSmile) != 0 && _parts.Symbols.ContainsKey("CatMouthSmile") ? "CatMouthSmile" : "CatMouth", look.Mouth, positionOnly: true) with { Shift = shift },
            ["ahead"] = Item("HeadItemF", "HeadItemB", look.Worn?.Head ?? 0),
            ["aface"] = Item("FaceItemF", "FaceItemB", look.Worn?.Face ?? 0) with { Shift = shift },
            ["aneck"] = Item("NeckItemF", "NeckItemB", look.Worn?.Neck ?? 0, behind: true),
        };
    }

    /// <summary>The fur texture on the head, which the game moves along with the face; the fur of other parts stays put.</summary>
    private const string HeadTexture = "head tex";

    /// <summary>The game's clip for the right eye, which differs from the left one for a few eyes.</summary>
    private string RightEye(string symbol) => _parts.Symbols.ContainsKey(symbol + "_Right") ? symbol + "_Right" : symbol;

    private const double TwipsPerPixel = 20;

    /// <summary>An eyebrow relative to its eye. The right eye is mirrored, so the same turn lowers the nose end on both sides.</summary>
    private static SwfMatrix BrowAt(double up, double degrees)
    {
        return Rotation(degrees) with { Ty = -up * TwipsPerPixel };
    }

    /// <summary>A clockwise turn on the screen. The right ear and eye are mirrored, so the same angle turns both sides alike.</summary>
    private static SwfMatrix Rotation(double degrees)
    {
        var (sin, cos) = Math.SinCos(degrees * Math.PI / 180);
        return new SwfMatrix(cos, sin, -sin, cos, 0, 0);
    }

    private Override Part(string symbol, int index, bool positionOnly = false, int brow = 0, SwfMatrix? browAt = null)
    {
        if (index <= 0 || !_parts.Symbols.TryGetValue(symbol, out var id) || index > _parts.FrameCount(id))
        {
            return Override.Hidden;
        }

        (int, int, SwfMatrix)? extra = brow > 0 && _parts.Symbols.TryGetValue("CatEyebrow", out var browId) ? (browId, brow - 1, browAt ?? SwfMatrix.Identity) : null;
        return new Override(Symbol: symbol, Frame: index - 1, PositionOnly: positionOnly, Extra: extra);
    }

    private ArtNode? Draw(SwfDocument doc, int id, int frame, Dictionary<string, Override> ov, int depth, SwfColorTransform cx, Animate? anim)
    {
        switch (doc.KindOf(id))
        {
            case SwfCharacterKind.Shape:
                return new ArtShape(doc, doc.Shape(id), cx, !_plain && ReferenceEquals(doc, _parts));
            case SwfCharacterKind.Sprite when depth <= 12:
                break;
            default:
                return null;
        }

        frame = Math.Clamp(frame, 0, doc.FrameCount(id) - 1);
        var children = new List<ArtNode>();
        var backs = new List<ArtNode>();
        var clips = new Stack<(int ClipDepth, List<ArtNode> Outer, List<ArtMask> Mask)>();
        var displayList = doc.DisplayList(id, frame);

        // A weapon in a pose without the game's weapon marker: held in the far front paw, as in the game's weapon stab (ESTIMATED).
        var heldWeapon = !_plain && _grip is { } grip && ov.TryGetValue(WeaponMarker, out var w) && !w.Hide
                         && !displayList.Any(e => e.Name == WeaponMarker) ? (Grip: grip, Weapon: w) : default((SwfMatrix Grip, Override Weapon)?);

        // Beside the head some clips place a "headblend_<face>": never drawn, its opacity is how far the head's face has
        // changed into that one (the opacity as the share is ESTIMATED).
        var blend = anim is not null && ReferenceEquals(doc, _anis) ? displayList.FirstOrDefault(e => e.Name.StartsWith(HeadBlend, StringComparison.Ordinal)) : null;
        foreach (var e in displayList)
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
            (int Id, int Frame, SwfMatrix At)? extra = null;
            var d = doc;
            var name = e.Name;
            var childOv = ov;
            var behind = false;
            var asItIs = false;
            if (anim is not null && ReferenceEquals(doc, _anis))
            {
                if (_markers.Contains(cid) || name.StartsWith(HeadBlend, StringComparison.Ordinal))
                {
                    continue;
                }

                // The clips name the head after a face of data/catgen.gon (head_eyes_closed, head_shock, ...).
                if (name.StartsWith("head_", StringComparison.Ordinal) || (name == "head" && blend is not null))
                {
                    var expression = Expression(name == "head" ? FaceExpression.DefaultName : name["head_".Length..]);
                    if (blend is not null)
                    {
                        expression = expression.Towards(Expression(blend.Name[HeadBlend.Length..]), blend.ColorTransform?.Am ?? 1);
                    }

                    var f = anim.Face | expression.Face;
                    f |= name.Contains("eyes_closed", StringComparison.Ordinal) ? CatFace.EyesClosed : CatFace.Normal;
                    f |= name.Contains("mouth_open", StringComparison.Ordinal) || name.Contains("shock", StringComparison.Ordinal) ? CatFace.MouthOpen : CatFace.Normal;
                    childOv = anim.Overrides(f, expression);
                    name = "head";
                }
                else if (name is "arm1" + ClawsSuffix or "arm2" + ClawsSuffix)
                {
                    // Claw animations (showclaws, dash attack, falling claws) name a front paw "arm1_claws"/"arm2_claws".
                    // It is the cat's own paw with its claws out: the paw's "aux" clip holds the claws, hidden otherwise.
                    name = name[..^ClawsSuffix.Length];
                    childOv = new Dictionary<string, Override>(ov, StringComparer.Ordinal) { ["aux"] = new Override(Frame: 0) };
                }
                else if (!ov.ContainsKey(name) && doc.KindOf(cid) == SwfCharacterKind.Sprite)
                {
                    // A nested clip plays its own timeline from the frame it was placed (the root is held at its label).

                    var n = doc.FrameCount(cid);
                    childFrame = anim.RootElapsed >= 0 ? anim.RootElapsed % n : (((frame - e.PlacedAt) % n) + n) % n;
                }
            }

            if (_scenery is { } scenery && depth > 0 && ReferenceEquals(doc, _anis) && !ov.ContainsKey(name) && !(scenery && doc.KindOf(cid) == SwfCharacterKind.Shape))
            {
                continue;
            }

            if (name == "tex" && ReferenceEquals(doc, _parts) && _parts.Symbols.TryGetValue(Placements, out var placements) && id == placements)
            {
                name = HeadTexture;
            }

            if (childOv.TryGetValue(name.Length > 0 ? name : "#" + cid, out var o))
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

                if (o.Shift is { } shift)
                {
                    m = SwfMatrix.Multiply(shift, m);
                }

                if (o.Turn is { } turn)
                {
                    m = SwfMatrix.Multiply(m, turn);
                }

                childFrame = o.Frame;
                extra = o.Extra;
                if (o.Plain)
                {
                    childOv = NoOverrides;
                    asItIs = true;
                }

                behind = o.Behind;

                if (o.Back is { } back && DrawItem(back, o.Frame, m, cx) is { } backHalf)
                {
                    backs.Add(backHalf);
                }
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
            var childAnim = anim is null ? null : anim with { RootElapsed = -1 };
            if (Draw(d, child, childFrame, childOv, depth + 1, childCx, childAnim) is { } n1)
            {
                drawn.Add(n1);
            }

            if (extra is { } x && Draw(d, x.Id, x.Frame, childOv, depth + 1, childCx, childAnim) is { } n2)
            {
                drawn.Add(new ArtGroup(x.At, [n2]));
            }

            if (drawn.Count > 0)
            {
                (behind ? backs : children).Add(new ArtGroup(m, asItIs ? drawn.ConvertAll(Unpaletted) : drawn));
            }

            if (name == "arm2" && heldWeapon is { } hw && DrawItem(hw.Weapon.Symbol!, hw.Weapon.Frame, SwfMatrix.Multiply(m, hw.Grip), cx) is { } held)
            {
                backs.Add(held);
            }
        }

        while (clips.Count > 0)
        {
            children = CloseClip(clips.Pop(), children);
        }

        if (backs.Count > 0)
        {
            children.InsertRange(0, backs);
        }

        return children.Count == 0 ? null : new ArtGroup(SwfMatrix.Identity, children);
    }

    private const string HeadBlend = "headblend_";

    private static readonly Dictionary<string, Override> NoOverrides = new(StringComparer.Ordinal);

    /// <summary>A worn item's clip of swfs/catparts.swf at a frame, placed by <paramref name="m"/>; null when it draws nothing.</summary>
    private ArtGroup? DrawItem(string symbol, int frame, SwfMatrix m, SwfColorTransform cx) =>
        _parts.Symbols.TryGetValue(symbol, out var id) && Draw(_parts, id, frame, NoOverrides, 1, cx, null) is { } node ? new ArtGroup(m, [Unpaletted(node)]) : null;

    /// <summary>
    /// The same drawing without the palette shader. Items keep the colours they have in the game's art, whatever the cat's
    /// fur or class colours: the game draws them unchanged.
    /// </summary>
    private static ArtNode Unpaletted(ArtNode node) => node switch
    {
        ArtShape { Paletted: true } s => s with { Paletted = false },
        ArtGroup g => g with { Children = g.Children.Select(Unpaletted).ToList() },
        ArtClip c => c with { Children = c.Children.Select(Unpaletted).ToList() },
        _ => node,
    };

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
