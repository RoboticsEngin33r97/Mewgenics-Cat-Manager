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

    private readonly SwfDocument? _icons;
    private readonly SwfDocument? _ui;
    private readonly Dictionary<string, int> _ability = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _passive = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _status = new(StringComparer.OrdinalIgnoreCase);

    public GameIconLibrary(SwfDocument? abilityIcons, SwfDocument? ui, GonObject? keywordTooltips)
    {
        _icons = abilityIcons;
        _ui = ui;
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
        return new GameIconLibrary(Swf("swfs/ability_icons.swf"), Swf("swfs/ui.swf"), keywords);
    }

    /// <summary>True when the named icon exists in the game's files.</summary>
    public bool Has(GameIconKind kind, string name) => Frame(kind, name) is not null;

    /// <summary>The icon drawn from the game's art; null when the game has no icon by that name.</summary>
    public ArtNode? Draw(GameIconKind kind, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (Frame(kind, name) is not int frame)
        {
            return null;
        }

        var (doc, clip) = kind == GameIconKind.Status ? (_ui, StatusClip) : (_icons, kind == GameIconKind.Ability ? AbilityClip : PassiveClip);
        return doc is not null && doc.Symbols.TryGetValue(clip, out var id) ? CatArtComposer.DrawSymbol(doc, id, frame) : null;
    }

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
