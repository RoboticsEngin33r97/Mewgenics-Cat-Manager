using CatManager.GameData.Swf;

namespace CatManager.GameData.CatArt;

/// <summary>The kinds of game icon the app shows.</summary>
public enum GameIconKind
{
    /// <summary>AbilityIcon in swfs/ability_icons.swf, by frame label.</summary>
    Ability,

    /// <summary>PassiveIcon in swfs/ability_icons.swf, by frame label (passives and disorders).</summary>
    Passive,

    /// <summary>StatusIcon in swfs/ui.swf, by a keyword of data/keyword_tooltips.gon that sets <c>icon_frame</c>.</summary>
    Status,

    /// <summary>ClassCollar in swfs/ui.swf, by class id (its frame labels: Fighter, Tank, ..., Necromancer).</summary>
    Collar,

    /// <summary>A named symbol of swfs/ui.swf drawn as it is (e.g. FontIcon_male, the game's sex icons).</summary>
    Symbol,

    /// <summary>A named object of swfs/interactive_objects.swf at its first frame (e.g. Tombstone, the game's grave).</summary>
    WorldObject,

    /// <summary>A named portrait of swfs/portraits.swf at its first frame (e.g. PyrophinaPortrait, the game's boss portraits).</summary>
    Portrait,

    /// <summary>An item's picture (swfs/catparts.swf <c>&lt;slot&gt;Icon</c>), by "slot:frame" (e.g. "head:141"); drawn by the cat art, not this library.</summary>
    Item,

    /// <summary>A body part of a cat on its own (a mutation or birth defect), by slot name; drawn by the cat art, not this library.</summary>
    Mutation,

    /// <summary>The crown a retired cat wears (swfs/catparts.swf <c>housecrown</c>), by 0-based frame; drawn by the cat art, not this library.</summary>
    Crown,

    /// <summary>
    /// Art of the game's adventure map (swfs/map.swf), by "kind:name": "area:MapNodeExit_Sewers" (the picture of an exit into
    /// that area, without its banner), "title:thecore" (an area's title by its world_name_frame label) or "node:MapNode_Boss"
    /// (a map symbol at its first frame).
    /// </summary>
    MapArt,
}

/// <summary>The frame the game draws around an icon in its menus (swfs/ui.swf AbilityChooser).</summary>
public enum IconFrame
{
    None,

    /// <summary>The ability card shell (ABILITYICONSHELL).</summary>
    Ability,

    /// <summary>The passive frame (the shell of a selectable passive, first frame).</summary>
    Passive,

    /// <summary>The disorder frame: the passive shell's second frame, the dark cloud.</summary>
    Disorder,

    /// <summary>The box the game shows items and mutations in (swfs/ui.swf ItemBG, its background at the second frame).</summary>
    Box,
}

/// <summary>
/// Icons from the user's own game installation: ability and passive/disorder icons (swfs/ability_icons.swf, one frame
/// per id, named by frame labels) and status icons (swfs/ui.swf StatusIcon; the keyword → frame map is
/// data/keyword_tooltips.gon <c>icon_frame</c>, counted from 1). Nothing is bundled.
/// </summary>
public sealed class GameIconLibrary
{
    public const string AbilityClip = "AbilityIcon";
    public const string PassiveClip = "PassiveIcon";
    public const string StatusClip = "StatusIcon";
    public const string CollarClip = "ClassCollar";
    public const string ObjectsFile = "swfs/interactive_objects.swf";
    public const string Tombstone = "Tombstone";
    public const string PortraitsFile = "swfs/portraits.swf";
    public const string MapFile = "swfs/map.swf";

    private readonly SwfDocument? _icons;
    private readonly SwfDocument? _ui;
    private readonly SwfDocument? _objects;
    private readonly SwfDocument? _portraits;
    private readonly SwfDocument? _map;
    private readonly Dictionary<string, int> _ability = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _passive = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _status = new(StringComparer.OrdinalIgnoreCase);

    public GameIconLibrary(SwfDocument? abilityIcons, SwfDocument? ui, GonObject? keywordTooltips, SwfDocument? objects = null, SwfDocument? portraits = null,
        SwfDocument? map = null)
    {
        _map = map;
        _portraits = portraits;
        _icons = abilityIcons;
        _ui = ui;
        _objects = objects;
        Labels(abilityIcons, AbilityClip, _ability);
        Labels(abilityIcons, PassiveClip, _passive);
        foreach (var (key, value) in keywordTooltips?.Entries ?? [])
        {
            if (value is GonObject o && int.TryParse(o.Str("icon_frame"), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var f) && f >= 1)
            {
                _status.TryAdd(key, f - 1);
            }
        }
    }

    public static GameIconLibrary Load(GpakArchive gpak)
    {
        ArgumentNullException.ThrowIfNull(gpak);
        SwfDocument? Swf(string name) => gpak.Contains(name) ? SwfDocument.Load(gpak.Read(name)) : null;
        var keywords = gpak.Contains("data/keyword_tooltips.gon") ? GonParser.Parse(gpak.ReadText("data/keyword_tooltips.gon")) : null;
        return new GameIconLibrary(Swf("swfs/ability_icons.swf"), Swf("swfs/ui.swf"), keywords, Swf(ObjectsFile), Swf(PortraitsFile), Swf(MapFile));
    }

    /// <summary>True when the named icon exists in the game's files.</summary>
    public bool Has(GameIconKind kind, string name) =>
        kind is GameIconKind.Collar or GameIconKind.Symbol or GameIconKind.WorldObject or GameIconKind.Portrait or GameIconKind.MapArt ? Draw(kind, name) is not null : Frame(kind, name) is not null;

    /// <summary>The icon drawn from the game's art; null when the game has no icon by that name.</summary>
    public ArtNode? Draw(GameIconKind kind, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (kind == GameIconKind.MapArt)
        {
            return MapArt(name);
        }

        if (kind == GameIconKind.Portrait)
        {
            return _portraits is not null && _portraits.Symbols.TryGetValue(name, out var pid) ? CatArtComposer.DrawSymbol(_portraits, pid, 0) : null;
        }

        if (kind == GameIconKind.WorldObject)
        {
            return _objects is not null && _objects.Symbols.TryGetValue(name, out var oid) ? CatArtComposer.DrawSymbol(_objects, oid, 0) : null;
        }

        if (kind == GameIconKind.Symbol)
        {
            return _ui is not null && _ui.Symbols.TryGetValue(name, out var sid) ? CatArtComposer.DrawSymbol(_ui, sid, 0) : null;
        }

        if (kind == GameIconKind.Collar)
        {
            return _ui is not null && _ui.Symbols.TryGetValue(CollarClip, out var cid)
                   && _ui.FrameLabels(cid).FirstOrDefault(l => string.Equals(l.Label, name, StringComparison.OrdinalIgnoreCase)) is { Label: not null } at
                ? CatArtComposer.DrawSymbol(_ui, cid, at.Frame)
                : null;
        }

        if (Frame(kind, name) is not int frame)
        {
            return null;
        }

        var (doc, clip) = kind == GameIconKind.Status ? (_ui, StatusClip) : (_icons, kind == GameIconKind.Ability ? AbilityClip : PassiveClip);
        return doc is not null && doc.Symbols.TryGetValue(clip, out var id) ? CatArtComposer.DrawSymbol(doc, id, frame) : null;
    }

    /// <summary>The clip of the areas' title art in swfs/map.swf, one frame per world_name_frame label (alley … theinfinite).</summary>
    public const string WorldNamePrefix = "map_fla.WorldName";

    /// <summary>
    /// <see cref="GameIconKind.MapArt"/>: "area:&lt;symbol&gt;" is the first sprite of an exit symbol (its picture; the banner,
    /// the area name and the arrow to the next area are left out), "title:&lt;label&gt;" the title sprite of the WorldName clip
    /// at that label (without the grey card behind it), "node:&lt;symbol&gt;" any map symbol at its first frame.
    /// </summary>
    private ArtNode? MapArt(string name)
    {
        if (_map is null || name.IndexOf(':', StringComparison.Ordinal) is var colon && colon < 0)
        {
            return null;
        }

        var (kind, what) = (name[..colon], name[(colon + 1)..]);
        switch (kind)
        {
            case "node":
                return _map.Symbols.TryGetValue(what, out var node) ? CatArtComposer.DrawSymbol(_map, node, 0) : null;
            case "area":
                if (!_map.Symbols.TryGetValue(what, out var exit))
                {
                    return null;
                }

                var picture = _map.DisplayList(exit, 0).Where(p => p.CharacterId is int c && _map.KindOf(c) == SwfCharacterKind.Sprite)
                    .OrderBy(p => p.Depth).FirstOrDefault();
                return picture is { CharacterId: int pic } ? CatArtComposer.DrawSymbol(_map, pic, 0) : null;
            case "title":
                var clip = _map.Symbols.Where(s => s.Key.StartsWith(WorldNamePrefix, StringComparison.Ordinal)).Select(s => (int?)s.Value).FirstOrDefault();
                if (clip is not int id || _map.FrameLabels(id).FirstOrDefault(l => string.Equals(l.Label, what, StringComparison.OrdinalIgnoreCase)) is not { Label: not null } at)
                {
                    return null;
                }

                // The title is the clip's top sprite; the shape under it is a grey card.
                var title = _map.DisplayList(id, at.Frame).Where(p => p.CharacterId is int c && _map.KindOf(c) == SwfCharacterKind.Sprite)
                    .OrderByDescending(p => p.Depth).FirstOrDefault();
                return title is { CharacterId: int t } && CatArtComposer.DrawSymbol(_map, t, 0) is { } art ? new ArtGroup(title.Matrix, [art]) : null;
            default:
                return null;
        }
    }

    public const string ChooserClip = "AbilityChooser";

    /// <summary>
    /// The icon inside the frame the game's menus draw around it: the shell of an ability card or of a passive in
    /// swfs/ui.swf (AbilityChooser at "ability" / "passive"; a disorder is the passive shell's second frame, the dark
    /// cloud). The shell's own frame art is kept; what the game fills in at run time (the placeholder icon, damage, mana,
    /// type, elements, the class marker) is left out, and the icon goes where the placeholder was.
    /// <paramref name="tint"/> colours the frame in a class colour (light parts take it, dark parts a share of it;
    /// how the game itself colours its shells is not in its data, so this tint is ESTIMATED); null leaves it as drawn.
    /// Returns the plain icon when the frame is unavailable, and null when the icon is.
    /// </summary>
    public ArtNode? DrawFramed(GameIconKind kind, string name, IconFrame frame, SwfColor? tint = null)
    {
        var icon = Draw(kind, name);
        if (icon is null || frame == IconFrame.None || _ui is null || Shell(frame) is not var (shell, shellFrame))
        {
            return icon;
        }

        var parts = new List<ArtNode>();
        foreach (var p in _ui.DisplayList(shell, shellFrame))
        {
            if (p.CharacterId is not int c)
            {
                continue;
            }

            if (p.Name == "icon")
            {
                parts.Add(new ArtGroup(p.Matrix, [icon]));
                continue;
            }

            var keep = _ui.KindOf(c) == SwfCharacterKind.Shape || p.Name.StartsWith("up", StringComparison.Ordinal);
            if (keep && CatArtComposer.DrawSymbol(_ui, c, 0) is { } art)
            {
                var cx = p.ColorTransform ?? SwfColorTransform.Identity;
                if (tint is { } t)
                {
                    cx = SwfColorTransform.Compose(Tinted(t), cx);
                }

                parts.Add(new ArtGroup(p.Matrix, [Recolour(art, cx)]));
            }
        }

        return new ArtGroup(SwfMatrix.Identity, parts);
    }

    /// <summary>Light parts take the colour; dark parts get a share of it, so a frame reads as the class on a dark page.</summary>
    private static SwfColorTransform Tinted(SwfColor t) => new(t.R / 255.0, t.G / 255.0, t.B / 255.0, 1, t.R * 0.45, t.G * 0.45, t.B * 0.45, 0);

    public const string ItemBoxClip = "ItemBG";

    /// <summary>
    /// The box the game shows an item or a mutation in (ui.swf ItemBG: its "bg" at the second frame, the metal frame),
    /// tinted like <see cref="DrawFramed"/> when <paramref name="tint"/> is given; null when unavailable.
    /// </summary>
    public ArtNode? ItemBox(SwfColor? tint = null)
    {
        if (_ui is null || !_ui.Symbols.TryGetValue(ItemBoxClip, out var id) || _ui.DisplayList(id, 0).FirstOrDefault(p => p.Name == "bg") is not { CharacterId: int bg })
        {
            return null;
        }

        var art = CatArtComposer.DrawSymbol(_ui, bg, Math.Min(1, _ui.FrameCount(bg) - 1));
        return art is null || tint is not { } t ? art : Recolour(art, Tinted(t));
    }

    private (int Id, int Frame)? Shell(IconFrame frame)
    {
        if (_ui is null || !_ui.Symbols.TryGetValue(ChooserClip, out var chooser))
        {
            return null;
        }

        var label = frame == IconFrame.Ability ? "ability" : "passive";
        if (_ui.FrameLabels(chooser).FirstOrDefault(l => l.Label == label) is not { Label: not null } at)
        {
            return null;
        }

        int? Find(int sprite, int f, int depth)
        {
            foreach (var p in _ui.DisplayList(sprite, f))
            {
                if (p.CharacterId is not int c || _ui.KindOf(c) != SwfCharacterKind.Sprite)
                {
                    continue;
                }

                if (p.Name == "shell")
                {
                    return c;
                }

                if (depth < 4 && Find(c, 0, depth + 1) is int found)
                {
                    return found;
                }
            }

            return null;
        }

        return Find(chooser, at.Frame, 0) is int id ? (id, frame == IconFrame.Disorder ? Math.Min(1, _ui.FrameCount(id) - 1) : 0) : null;
    }

    private static ArtNode Recolour(ArtNode node, SwfColorTransform cx) => node switch
    {
        ArtGroup g => new ArtGroup(g.Matrix, g.Children.Select(c => Recolour(c, cx)).ToList()),
        ArtClip c => new ArtClip(c.Mask, c.Children.Select(n => Recolour(n, cx)).ToList()),
        ArtShape s => s with { ColorTransform = SwfColorTransform.Compose(cx, s.ColorTransform) },
        _ => node,
    };
    private int? Frame(GameIconKind kind, string name)
    {
        var map = kind switch { GameIconKind.Ability => _ability, GameIconKind.Passive => _passive, _ => _status };
        // Upgraded abilities and passives are the base id with a number (Marked2); without their own icon they use the base's.
        if (!map.TryGetValue(name, out var frame) && (kind == GameIconKind.Status || !map.TryGetValue(name.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9'), out frame)))
        {
            return null;
        }

        if (kind == GameIconKind.Status)
        {
            return _ui is not null && _ui.Symbols.TryGetValue(StatusClip, out var sid) && frame < _ui.FrameCount(sid) ? frame : null;
        }

        return frame;
    }

    private static void Labels(SwfDocument? doc, string clip, Dictionary<string, int> into)
    {
        if (doc is null || !doc.Symbols.TryGetValue(clip, out var id))
        {
            return;
        }

        foreach (var (frame, label) in doc.FrameLabels(id))
        {
            // Frame 0 is "unknown" (the empty placeholder); the first frame of a label wins.
            if (frame > 0)
            {
                into.TryAdd(label, frame);
            }
        }
    }

    /// <summary>
    /// The status keyword whose icon stands for an injury slot (index-aligned with injuries.gon): "Cursed" for the
    /// cursed injury, otherwise "RandomInjury", the game's own injury icon. The game's choice for injuries is not in its data.
    /// </summary>
    public static string InjuryKeyword(int injuryIndex) => injuryIndex == 10 ? "Cursed" : "RandomInjury";
}
