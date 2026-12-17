using System.Globalization;
using System.Text.RegularExpressions;
using CatManager.Core.GameData;
using CatManager.Core.Models;

namespace CatManager.GameData;

/// <summary>
/// Names and descriptions read from the user's resources.gpak: data/text/combined.csv and the
/// data/{abilities,passives,items,mutations}/*.gon files. Nothing is bundled with this application.
/// </summary>
public sealed partial class GameCatalog : IGameCatalog
{
    private static readonly (string Key, StatKind Stat)[] StatKeys =
    [
        ("str", StatKind.Strength), ("dex", StatKind.Dexterity), ("con", StatKind.Constitution), ("int", StatKind.Intelligence),
        ("spd", StatKind.Speed), ("cha", StatKind.Charisma), ("lck", StatKind.Luck),
    ];

    private readonly GameTextTable _text;
    private readonly Dictionary<string, AbilityInfo> _abilities = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PassiveInfo> _passives = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ItemInfo> _items = new(StringComparer.Ordinal);
    private readonly Dictionary<(MutationGroup, int), MutationInfo> _mutations = [];
    private readonly Dictionary<string, FurnitureInfo> _furniture = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyList<string>> _disorderPools = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ClassInfo> _classes = new(StringComparer.Ordinal);
    private readonly List<string> _issues = [];

    private GameCatalog(GameTextTable text) => _text = text;

    public bool IsAvailable => true;
    public string? UnavailableReason => null;
    public string? Language => _text.Language;
    public IReadOnlyList<string> LoadIssues => _issues;
    public int AbilityCount => _abilities.Count;
    public int PassiveCount => _passives.Count;
    public int ItemCount => _items.Count;
    public int MutationCount => _mutations.Count;
    public int FurnitureCount => _furniture.Count;

    /// <summary>Loads the catalog. Problems with single files are collected in <see cref="LoadIssues"/>.</summary>
    public static GameCatalog Load(GpakArchive gpak, string language = "en")
    {
        ArgumentNullException.ThrowIfNull(gpak);
        var catalog = new GameCatalog(GameTextTable.Parse(gpak.ReadText("data/text/combined.csv"), language));
        var gons = new List<(string Name, GonObject Root)>();
        foreach (var name in gpak.EntryNames.Where(n => n.EndsWith(".gon", StringComparison.Ordinal)
                     && (n.StartsWith("data/abilities/", StringComparison.Ordinal) || n.StartsWith("data/passives/", StringComparison.Ordinal)
                         || n.StartsWith("data/items/", StringComparison.Ordinal) || n.StartsWith("data/mutations/", StringComparison.Ordinal)
                         || n.StartsWith("data/classes/", StringComparison.Ordinal)
                         || n is "data/furniture_effects.gon" or "data/passive_pools.gon"))
                     .Order(StringComparer.Ordinal))
        {
            try
            {
                gons.Add((name, GonParser.Parse(gpak.ReadText(name))));
            }
            catch (FormatException ex)
            {
                catalog._issues.Add($"{name}: {ex.Message}");
            }
        }

        catalog.Build(gons);
        return catalog;
    }

    /// <summary>Builds a catalog from already parsed parts (used by tests).</summary>
    public static GameCatalog FromParts(GameTextTable text, IEnumerable<(string Name, GonObject Root)> gons)
    {
        var c = new GameCatalog(text);
        c.Build(gons);
        return c;
    }

    private void Build(IEnumerable<(string Name, GonObject Root)> gons)
    {
        var abilityBlocks = new Dictionary<string, GonObject>(StringComparer.Ordinal);
        foreach (var (name, root) in gons)
        {
            if (name.StartsWith("data/abilities/", StringComparison.Ordinal))
            {
                foreach (var (k, v) in root.Entries)
                {
                    if (v is GonObject o)
                    {
                        abilityBlocks[k] = o;
                    }
                }
            }
            else if (name.StartsWith("data/passives/", StringComparison.Ordinal))
            {
                foreach (var (k, v) in root.Entries)
                {
                    if (v is GonObject o)
                    {
                        _passives[k] = BuildPassive(k, o);
                    }
                }
            }
            else if (name.StartsWith("data/classes/", StringComparison.Ordinal))
            {
                BuildClasses(root, advanced: name.Contains("advanced", StringComparison.Ordinal));
            }
            else if (name == "data/furniture_effects.gon")
            {
                BuildFurniture(root);
            }
            else if (name == "data/passive_pools.gon")
            {
                foreach (var (k, v) in root.Entries)
                {
                    if (v is GonList list)
                    {
                        _disorderPools[k] = list.Items.OfType<GonScalar>().Select(s => s.Value).ToList();
                    }
                }
            }
            else if (name.StartsWith("data/items/", StringComparison.Ordinal))
            {
                foreach (var (k, v) in root.Entries)
                {
                    if (v is GonObject o)
                    {
                        _items[k] = BuildItem(k, o);
                    }
                }
            }
            else
            {
                BuildMutations(name, root);
            }
        }

        foreach (var (k, o) in abilityBlocks)
        {
            _abilities[k] = BuildAbility(k, o, abilityBlocks);
        }
    }

    private AbilityInfo BuildAbility(string id, GonObject block, Dictionary<string, GonObject> all)
    {
        var meta = block.Obj("meta");
        var variantOf = block.Str("variant_of") ?? meta?.Str("variant_of");
        var name = _text.Get(meta?.Str("name"));
        if (name is null && variantOf is not null && all.TryGetValue(variantOf, out var b))
        {
            var baseName = _text.Get(b.Obj("meta")?.Str("name"));
            name = baseName is null ? null : baseName + "+";
        }

        return new AbilityInfo(id, name ?? Humanize(id), _text.Get(meta?.Str("desc")), meta?.Str("class"), variantOf);
    }

    private PassiveInfo BuildPassive(string id, GonObject block)
    {
        var desc = new Dictionary<int, string>();
        if (_text.Get(block.Str("desc")) is { } d0)
        {
            desc[0] = d0;
        }

        foreach (var (k, v) in block.Entries)
        {
            if (v is GonObject lvl && int.TryParse(k, NumberStyles.Integer, CultureInfo.InvariantCulture, out var level) && _text.Get(lvl.Str("desc")) is { } d)
            {
                desc[level] = d;
            }
        }

        var cls = block.Str("class");
        return new PassiveInfo(id, _text.Get(block.Str("name")) ?? Humanize(id), cls, cls == "Disorder", desc);
    }

    private ItemInfo BuildItem(string id, GonObject block)
    {
        var meta = block.Obj("meta");
        var upper = id.ToUpperInvariant();
        var name = _text.Get(block.Str("name")) ?? _text.Get(meta?.Str("name")) ?? _text.Get($"ITEM_{upper}_NAME") ?? _text.Get($"{upper}_NAME");
        var desc = _text.Get(block.Str("desc")) ?? _text.Get(meta?.Str("desc")) ?? _text.Get($"ITEM_{upper}_DESC");
        return new ItemInfo(id, name ?? Humanize(id), desc, block.Str("kind"));
    }

    private void BuildClasses(GonObject root, bool advanced)
    {
        foreach (var (id, value) in root.Entries)
        {
            if (value is not GonObject block || block["levelup_stats"] is not GonList levelUp)
            {
                continue;
            }

            var keys = StatKeys.ToDictionary(k => k.Key, k => k.Stat, StringComparer.Ordinal);
            var mods = new Dictionary<StatKind, int>();
            foreach (var (key, v) in block.Obj("stat_mods")?.Entries ?? [])
            {
                if (keys.TryGetValue(key, out var stat) && v is GonScalar s && int.TryParse(s.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n))
                {
                    mods[stat] = mods.GetValueOrDefault(stat) + n;
                }
            }

            var stats = levelUp.Items.OfType<GonScalar>().Where(s => keys.ContainsKey(s.Value)).Select(s => keys[s.Value]).ToList();
            _classes[id] = new ClassInfo(id, ClassName(id) ?? Humanize(id), mods, stats, advanced);
        }
    }

    private void BuildFurniture(GonObject root)
    {
        foreach (var (id, value) in root.Entries)
        {
            if (value is not GonObject block)
            {
                continue;
            }

            var effects = new Dictionary<RoomStat, int>();
            var other = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (var (key, v) in block.Entries)
            {
                if (v is not GonScalar s || key is "name" or "desc" or "set" or "special" or "can_be_rare" or "removed")
                {
                    continue;
                }

                if (Enum.TryParse<RoomStat>(key, ignoreCase: false, out var stat)
                    && int.TryParse(s.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n))
                {
                    effects[stat] = effects.GetValueOrDefault(stat) + n;
                }
                else if (double.TryParse(s.Value.TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
                {
                    other[key] = d;
                }
            }

            var name = _text.Get(block.Str("name")) ?? _text.Get($"FURNITURE_NAME_{id.ToUpperInvariant()}") ?? Humanize(id);
            _furniture[id] = new FurnitureInfo(id, name, block.Str("set"), block.Str("can_be_rare") != "false",
                block.Str("removed") == "true", effects, other);
        }
    }

    private void BuildMutations(string file, GonObject root)
    {
        foreach (var (groupKey, groupValue) in root.Entries)
        {
            if (groupValue is not GonObject entries || !Enum.TryParse<MutationGroup>(groupKey, ignoreCase: true, out var group))
            {
                _issues.Add($"{file}: unknown mutation group '{groupKey}'");
                continue;
            }

            foreach (var (k, v) in entries.Entries)
            {
                if (v is not GonObject e || !int.TryParse(k, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index))
                {
                    continue;
                }

                var tags = e.Entries.Where(x => x.Key == "tag" && x.Value is GonScalar).Select(x => ((GonScalar)x.Value).Value).ToList();
                var stats = new Dictionary<StatKind, int>();
                foreach (var (key, stat) in StatKeys)
                {
                    if (int.TryParse(e.Str(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var mod))
                    {
                        stats[stat] = mod;
                    }
                }

                var passives = e.Obj("passives")?.Entries.Select(p => p.Key).ToList() ?? [];
                var descKey = e.Str("desc") ?? $"MUTATION_{groupKey.ToUpperInvariant()}_{(index < 0 ? "M" + (-index).ToString(CultureInfo.InvariantCulture) : index.ToString(CultureInfo.InvariantCulture))}_DESC";
                var kind = tags.Contains("birth_defect") || index < 0 ? MutationKind.BirthDefect : MutationKind.Mutation;
                _mutations[(group, index)] = new MutationInfo(group, index, CleanLabel(e.Comment), _text.Get(descKey), kind, stats, tags, passives);
            }
        }
    }

    public string? ClassName(string classId) => string.IsNullOrEmpty(classId) ? null : _text.Get($"CAT_CLASS_{classId.ToUpperInvariant()}_NAME");
    public AbilityInfo? Ability(string id) => _abilities.GetValueOrDefault(id);
    public PassiveInfo? Passive(string id) => _passives.GetValueOrDefault(id);
    public ItemInfo? Item(string id) => _items.GetValueOrDefault(id);
    public MutationInfo? Mutation(MutationGroup group, int index) => _mutations.GetValueOrDefault((group, index));
    public FurnitureInfo? Furniture(string id) => _furniture.GetValueOrDefault(id);
    public IReadOnlyList<string>? DisorderPool(string name) => _disorderPools.GetValueOrDefault(name);
    public IReadOnlyList<ClassInfo> Classes => [.. _classes.Values.OrderBy(c => c.Advanced).ThenBy(c => c.Name, StringComparer.Ordinal)];

    /// <summary>"no eyes (frame 703, but …)" → "No eyes".</summary>
    private static string? CleanLabel(string? comment)
    {
        if (string.IsNullOrWhiteSpace(comment))
        {
            return null;
        }

        var s = ParenRemark().Replace(comment, "").Trim();
        return s.Length == 0 ? null : char.ToUpperInvariant(s[0]) + s[1..];
    }

    /// <summary>"BoostSpellRange" → "Boost Spell Range"; used only when the game has no text for an id.</summary>
    public static string Humanize(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        var s = TrailingDigits().Replace(id, " $1");
        s = CamelBoundary().Replace(s, " ");
        return s.Replace('_', ' ').Trim();
    }

    [GeneratedRegex(@"\(.*$")]
    private static partial Regex ParenRemark();

    [GeneratedRegex(@"(\d+)$")]
    private static partial Regex TrailingDigits();

    [GeneratedRegex(@"(?<=[a-z])(?=[A-Z])")]
    private static partial Regex CamelBoundary();
}
