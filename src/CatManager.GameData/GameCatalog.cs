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
    private IReadOnlyList<ChapterInfo> _chapters = [];
    private IReadOnlyDictionary<string, EnemyInfo> _enemies = new Dictionary<string, EnemyInfo>();

    public IReadOnlyList<ChapterInfo> Chapters => _chapters;

    public IReadOnlyList<DifficultyInfo> Difficulties { get; private set; } = [];

    public EnemyInfo? Enemy(string id) => _enemies.GetValueOrDefault(id);

    private readonly Dictionary<string, KeywordInfo> _keywords = new(StringComparer.OrdinalIgnoreCase);

    public KeywordInfo? Keyword(string id) => _keywords.GetValueOrDefault(id);

    public IEnumerable<AbilityInfo> AllAbilities => _abilities.Values;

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
                         || n.StartsWith("data/ability_templates/", StringComparison.Ordinal)
                         || n == "data/keyword_tooltips.gon"
                         || n is "data/furniture_effects.gon" or "data/passive_pools.gon" or "data/catquotes.gon" or "data/npc_favor_unlocks.gon"))
                     .Order(StringComparer.Ordinal))
        {
            try
            {
                gons.Add((name, GonParser.Parse(gpak.ReadText(name), lenient: name == "data/keyword_tooltips.gon")));
            }
            catch (FormatException ex)
            {
                catalog._issues.Add($"{name}: {ex.Message}");
            }
        }

        catalog.Build(gons);
        var adventure = AdventureData.Load(gpak, catalog._text, catalog._issues);
        catalog._chapters = adventure.Chapters;
        catalog._enemies = adventure.Enemies;
        catalog.Difficulties = adventure.Difficulties;
        if (gpak.Contains("textures/palette.png"))
        {
            catalog.ApplyPalette(CatArt.PalettePng.ReadRows(gpak.Read("textures/palette.png")));
        }

        return catalog;
    }

    /// <summary>Builds a catalog from already parsed parts (used by tests).</summary>
    public static GameCatalog FromParts(GameTextTable text, IEnumerable<(string Name, GonObject Root)> gons)
    {
        var c = new GameCatalog(text);
        c.Build(gons);
        return c;
    }

    /// <summary>data/keyword_tooltips.gon: name, tooltip_stacks, tooltip_stackless / tooltip (None = no text), alias.</summary>
    private void ReadKeywords(GonObject root)
    {
        var aliases = new List<(string Id, string Target)>();
        foreach (var (id, value) in root.Entries)
        {
            if (value is not GonObject o)
            {
                continue;
            }

            if (o.Str("alias") is { Length: > 0 } alias)
            {
                aliases.Add((id, alias));
                continue;
            }

            string? Text(string key) => o.Str(key) is { Length: > 0 } k && k != "None" ? _text.Get(k) : null;
            _keywords[id] = new KeywordInfo(id, Text("name") ?? id, Text("tooltip_stacks"), Text("tooltip_stackless") ?? Text("tooltip"));
        }

        foreach (var (id, target) in aliases)
        {
            if (_keywords.TryGetValue(target, out var k))
            {
                _keywords.TryAdd(id, k with { Id = id });
            }
        }
    }

    private void Build(IEnumerable<(string Name, GonObject Root)> gons)
    {
        var abilityBlocks = new Dictionary<string, GonObject>(StringComparer.Ordinal);
        var templates = new Dictionary<string, GonObject>(StringComparer.Ordinal);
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
            else if (name.StartsWith("data/ability_templates/", StringComparison.Ordinal))
            {
                foreach (var (k, v) in root.Entries)
                {
                    if (v is GonObject o)
                    {
                        templates[k] = o;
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
            else if (name == "data/keyword_tooltips.gon")
            {
                ReadKeywords(root);
            }
            else if (name == "data/catquotes.gon")
            {
                BuildQuotes(root);
            }
            else if (name == "data/npc_favor_unlocks.gon")
            {
                BuildFavor(root);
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
            _abilities[k] = BuildAbility(k, o, abilityBlocks, templates);
        }
    }

    private AbilityInfo BuildAbility(string id, GonObject block, Dictionary<string, GonObject> all, Dictionary<string, GonObject> templates)
    {
        var meta = block.Obj("meta");
        var variantOf = block.Str("variant_of") ?? meta?.Str("variant_of");
        var name = _text.Get(meta?.Str("name"));
        if (name is null && variantOf is not null && all.TryGetValue(variantOf, out var b))
        {
            var baseName = _text.Get(b.Obj("meta")?.Str("name"));
            name = baseName is null ? null : baseName + "+";
        }

        // The icon: this ability's ability_icon, else the nearest one up the variant_of chain, else the chain's base id.
        var icon = meta?.Str("ability_icon");
        var root = id;
        var at = variantOf;
        for (var hops = 0; icon is null && at is not null && hops < 8 && all.TryGetValue(at, out var up); hops++)
        {
            root = at;
            icon = up.Obj("meta")?.Str("ability_icon");
            at = up.Str("variant_of") ?? up.Obj("meta")?.Str("variant_of");
        }

        icon ??= root;

        // What it does: this block and every block up its variant_of chain (a variant inherits its base).
        var functions = AbilityFunction.None;
        var traits = new AbilityTraits();
        GonObject? at2 = block;
        for (var hops = 0; at2 is not null && hops < 8; hops++)
        {
            functions |= Functions(at2, 0);
            Traits(at2, null, 0, traits);
            var parent = at2.Str("variant_of") ?? at2.Obj("meta")?.Str("variant_of");
            at2 = parent is not null ? all.GetValueOrDefault(parent) : null;
        }

        var shape = Shape(block, all, templates, functions.HasFlag(AbilityFunction.Damage));
        return new AbilityInfo(id, name ?? Humanize(id), _text.Get(meta?.Str("desc")), meta?.Str("class"), variantOf, icon, functions)
        {
            Elements = traits.Elements,
            Effects = traits.Effects,
            Knockback = traits.Knockback,
            HitsFromAfar = shape.Afar,
            HitsArea = shape.Area,
            SelfOnly = shape.Self,
            Attack = Attack(block, all, templates),
        };
    }

    /// <summary>
    /// The damage of one use: <c>damage_instance.damage</c>, <c>target.multihit</c> and <c>cost</c>, each from the nearest block up the
    /// variant_of chain that has it, else from the chain's <c>template</c>. Null for no damage, for heals and summons, and for sums this does not read (X, a stat).
    /// </summary>
    private static AttackDamage? Attack(GonObject block, Dictionary<string, GonObject> all, Dictionary<string, GonObject> templates)
    {
        var chain = new List<GonObject>();
        for (var at = block; at is not null && chain.Count < 8; at = (at.Str("variant_of") ?? at.Obj("meta")?.Str("variant_of")) is { } parent ? all.GetValueOrDefault(parent) : null)
        {
            chain.Add(at);
        }

        var template = chain.Select(b => b.Str("template")).FirstOrDefault(t => t is not null);
        if (chain.All(b => b.Obj("damage_instance")?.Str("damage") is null)
            && (template == "spawn" || chain.Any(b => b.Obj("damage_instance") is { } d && (d.Str("heal") ?? d.Str("raw_damage")) is not null)))
        {
            return null; // it places something, or it heals: the template's damage does not apply
        }

        if (template is not null && templates.GetValueOrDefault("template_" + template) is { } basis)
        {
            chain.Add(basis);
        }

        string? Nearest(string section, string key) => chain.Select(b => b.Obj(section)?.Str(key)).FirstOrDefault(v => v is not null);
        bool Yes(string key) => Nearest("cost", key) == "true";
        if (DamageSum().Match((Nearest("damage_instance", "damage") ?? "").Replace(" ", "", StringComparison.Ordinal)) is not { Success: true } sum)
        {
            return null;
        }

        var scale = sum.Groups["bonus"].Value switch
        {
            "melee_damage" => DamageScale.Melee,
            "melee_ability_damage" => DamageScale.MeleeAbility,
            "ranged_damage" => DamageScale.Ranged,
            _ => DamageScale.None,
        };
        var amount = int.Parse(sum.Groups["base"].Value, CultureInfo.InvariantCulture);
        if (amount == 0 && scale == DamageScale.None)
        {
            return null;
        }

        var hits = LeadingNumber(Nearest("target", "multihit") ?? "") is { } n and > 0 ? n
            : LeadingNumber(Nearest("target", "multihit_min") ?? "") is { } min && LeadingNumber(Nearest("target", "multihit_max") ?? "") is { } max ? (min + max) / 2.0 : 1;
        var mana = Nearest("cost", "mana") ?? "";
        return new AttackDamage(amount, scale, hits, sum.Groups["half"].Success, LeadingNumber(mana) ?? 0,
            TakesAction: !Yes("infcantrip") && !Yes("cantrip"),
            OncePerTurn: !Yes("infcantrip") || mana.Contains('X', StringComparison.Ordinal), // a cost that grows with each cast
            OncePerFight: Yes("once_per_fight"));
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^""?\(?(?<base>\d+)(\+bonus_(?<bonus>\w+?))?(?<half>\+1\)/2)?""?$")]
    private static partial System.Text.RegularExpressions.Regex DamageSum();

    /// <summary>Templates (data/ability_templates/ability_templates.gon) that are attacks, and whether they strike from a distance.</summary>
    private static readonly Dictionary<string, bool> AttackTemplates = new(StringComparer.OrdinalIgnoreCase)
    {
        ["melee_attack"] = false, ["dash_attack"] = false, ["trample_dash"] = false, ["jump_attack"] = false,
        ["ranged_attack"] = true, ["lobbed_attack"] = true, ["straightshot_attack"] = true,
    };

    /// <summary>
    /// How an ability reaches its targets: <c>target.max_range</c> and <c>target.max_aoe</c>, each from the nearest block up
    /// the variant_of chain that has it, else from the chain's <c>template</c>. For a line (every plain melee attack) the area is
    /// its length, so one tile is a single target; for a straight shot it is the reach.
    /// </summary>
    private static (bool Afar, bool Area, bool Self) Shape(GonObject block, Dictionary<string, GonObject> all, Dictionary<string, GonObject> templates, bool damages)
    {
        string? range = null, aoe = null, template = null, mode = null;
        int? custom = null;
        GonObject? at = block;
        for (var hops = 0; at is not null && hops < 8; hops++)
        {
            range ??= at.Obj("target")?.Str("max_range");
            aoe ??= at.Obj("target")?.Str("max_aoe");
            mode ??= at.Obj("target")?.Str("aoe_mode");
            custom ??= (at.Obj("target")?["custom_aoe"] as GonList)?.Items.Count;
            template ??= at.Str("template");
            at = (at.Str("variant_of") ?? at.Obj("meta")?.Str("variant_of")) is { } parent ? all.GetValueOrDefault(parent) : null;
        }

        if (template is not null && templates.GetValueOrDefault("template_" + template)?.Obj("target") is { } t)
        {
            range ??= t.Str("max_range");
            aoe ??= t.Str("max_aoe");
            mode ??= t.Str("aoe_mode");
        }

        var attack = AttackTemplates.TryGetValue(template ?? "", out var ranged);
        var far = LeadingNumber(range ?? "") is >= 3;
        var size = LeadingNumber(aoe ?? "") ?? 0;
        var wide = mode switch
        {
            "all" => true,
            "custom" => custom is null or > 1,
            "line" or "cone" => size >= 2,
            null when template == "straightshot_attack" => false, // max_aoe is how far the shot flies
            _ => size >= 1,
        };
        return ((attack && ranged) || (damages && !attack && far), (attack || damages) && wide, !attack && !wide && LeadingNumber(range ?? "") is 0);
    }

    /// <summary>Passive effects whose block names statuses that land on an enemy.</summary>
    private static readonly HashSet<string> InflictingKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "AddStatusToBasicAttack", "AddTemporaryEffectsToBasicAttack", "AddStatusToExplosions", "AddStatusToElementDamage", "CritsApplyStatus",
    };

    /// <summary>The effect keys of one passive level, the statuses it inflicts and what it is immune to.</summary>
    public static PassiveTraits ReadPassiveTraits(GonObject level)
    {
        ArgumentNullException.ThrowIfNull(level);
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var inflicts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var immune = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Walk(level, false, 0);
        return new PassiveTraits(keys, inflicts, immune);

        void Walk(GonObject o, bool onEnemy, int depth)
        {
            if (depth > 16)
            {
                return;
            }

            foreach (var (key, value) in o.Entries)
            {
                keys.Add(key);
                if (onEnemy)
                {
                    inflicts.Add(key);
                }

                if (key == "PoisonThorns")
                {
                    inflicts.Add("Poison");
                }

                if (key is "StatusImmunity" or "ElementImmune")
                {
                    IEnumerable<string> names = value switch
                    {
                        GonList l => l.Items.OfType<GonScalar>().Select(x => x.Value),
                        GonScalar x => x.Value.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries),
                        _ => [],
                    };
                    immune.UnionWith(names.Select(n => n.Trim(' ', ',')));
                }

                if (value is GonObject child)
                {
                    Walk(child, onEnemy || InflictingKeys.Contains(key), depth + 1);
                }
            }
        }
    }

    private sealed class AbilityTraits
    {
        public HashSet<string> Elements { get; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> Effects { get; } = new(StringComparer.OrdinalIgnoreCase);
        public bool Knockback { get; set; }
    }

    /// <summary>
    /// Collects an ability block's damage elements (<c>elements [Fire Explosion]</c> or <c>element Water</c>), the keys of its
    /// <c>effects</c> blocks (the statuses it applies), and whether it has a positive <c>knockback</c>. Nesting is bounded.
    /// </summary>
    private static void Traits(GonObject o, string? parentKey, int depth, AbilityTraits t)
    {
        if (depth > 16)
        {
            return;
        }

        foreach (var (key, value) in o.Entries)
        {
            if (parentKey == "effects")
            {
                t.Effects.Add(key);
            }

            switch (value)
            {
                case GonList list when key is "elements" or "element":
                    foreach (var s in list.Items.OfType<GonScalar>())
                    {
                        t.Elements.Add(s.Value.Trim());
                    }

                    break;
                case GonScalar s when key is "elements" or "element":
                    t.Elements.Add(s.Value.Trim());
                    break;
                case GonScalar s when key == "knockback":
                    if (LeadingNumber(s.Value) is null or > 0)
                    {
                        t.Knockback = true;
                    }

                    break;
                case GonObject child:
                    Traits(child, key, depth + 1, t);
                    break;
                case GonList items:
                    foreach (var child in items.Items.OfType<GonObject>())
                    {
                        Traits(child, key, depth + 1, t);
                    }

                    break;
            }
        }
    }

    /// <summary>
    /// What one ability block does: its <c>meta.type_icon</c> (the game's own category), plus a positive <c>heal</c> or a
    /// non-zero <c>damage</c> anywhere in it. Nesting is bounded (blocks are already depth-limited by the parser).
    /// </summary>
    private static AbilityFunction Functions(GonObject o, int depth)
    {
        var f = AbilityFunction.None;
        if (depth > 16)
        {
            return f;
        }

        foreach (var (key, value) in o.Entries)
        {
            switch (value)
            {
                case GonObject child:
                    f |= Functions(child, depth + 1);
                    break;
                case GonScalar s when key == "type_icon":
                    f |= s.Value.Trim().ToLowerInvariant() switch
                    {
                        "attack" or "melee" => AbilityFunction.Damage,
                        "ranged" or "magic" => AbilityFunction.Damage | AbilityFunction.RangedDamage,
                        "heal" => AbilityFunction.Heal,
                        "defense" => AbilityFunction.Defense,
                        "buff" => AbilityFunction.Buff,
                        "debuff" => AbilityFunction.Debuff,
                        "movement" or "move" => AbilityFunction.Movement,
                        "spawn" => AbilityFunction.Spawn,
                        _ => AbilityFunction.None,
                    };
                    break;
                case GonScalar s when key == "heal":
                    if (LeadingNumber(s.Value) is null or > 0)
                    {
                        f |= AbilityFunction.Heal;
                    }

                    break;
                case GonScalar s when key == "damage":
                    if (LeadingNumber(s.Value) is not 0)
                    {
                        f |= AbilityFunction.Damage;
                    }

                    break;
            }
        }

        return f;
    }

    /// <summary>The number an expression such as "3+bonus_melee_ability_damage" starts with; null when it starts with no number (then it is a formula, taken as non-zero).</summary>
    private static int? LeadingNumber(string s)
    {
        var t = s.TrimStart();
        var n = 0;
        while (n < t.Length && (char.IsAsciiDigit(t[n]) || (n == 0 && t[n] == '-')))
        {
            n++;
        }

        return int.TryParse(t.AsSpan(0, n), System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : null;
    }

    private PassiveInfo BuildPassive(string id, GonObject block)
    {
        var desc = new Dictionary<int, string>();
        var icons = new Dictionary<int, string>();
        if (block.Str("icon") is { } i0)
        {
            icons[0] = i0;
        }

        if (_text.Get(block.Str("desc")) is { } d0)
        {
            desc[0] = d0;
        }

        foreach (var (k, v) in block.Entries)
        {
            if (v is GonObject lv && int.TryParse(k, NumberStyles.Integer, CultureInfo.InvariantCulture, out var lvn) && lv.Str("icon") is { } ic)
            {
                icons[lvn] = ic;
            }

            if (v is GonObject lvl && int.TryParse(k, NumberStyles.Integer, CultureInfo.InvariantCulture, out var level) && _text.Get(lvl.Str("desc")) is { } d)
            {
                desc[level] = d;
            }
        }

        var cls = block.Str("class");
        var traits = new Dictionary<int, PassiveTraits>();
        foreach (var (k, v) in block.Entries)
        {
            if (v is GonObject lvl && int.TryParse(k, NumberStyles.Integer, CultureInfo.InvariantCulture, out var level))
            {
                traits[level] = ReadPassiveTraits(lvl);
            }
        }

        return new PassiveInfo(id, _text.Get(block.Str("name")) ?? Humanize(id), cls, cls == "Disorder", desc, icons) { TraitsByLevel = traits };
    }

    private ItemInfo BuildItem(string id, GonObject block)
    {
        var meta = block.Obj("meta");
        var upper = id.ToUpperInvariant();
        var name = _text.Get(block.Str("name")) ?? _text.Get(meta?.Str("name")) ?? _text.Get($"ITEM_{upper}_NAME") ?? _text.Get($"{upper}_NAME");
        var desc = _text.Get(block.Str("desc")) ?? _text.Get(meta?.Str("desc")) ?? _text.Get($"ITEM_{upper}_DESC");
        var frame = int.TryParse(block.Str("frame"), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var f) && f >= 1 ? f : (int?)null;
        return new ItemInfo(id, name ?? Humanize(id), desc, block.Str("kind"), frame, block.Str("rarity"));
    }

    private readonly Dictionary<string, List<string>> _quotes = new(StringComparer.OrdinalIgnoreCase);
    private List<NpcTip>? _tips;

    public IReadOnlyList<string> CatQuotes(string classId) =>
        _quotes.TryGetValue(classId ?? "", out var q) ? q : [];

    public IReadOnlyList<NpcTip> Tips => _tips ??= BuildTips();

    private readonly List<NpcFavorTable> _favor = [];

    public IReadOnlyList<NpcFavorTable> FavorTables => _favor;

    private void BuildFavor(GonObject root)
    {
        static int? Int(GonObject o, string key) =>
            int.TryParse(o.Str(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : null;

        // NPC blocks start with a capital letter (Tink, Butch, ...); the lower-case blocks are quest and idol lists.
        foreach (var (npc, v) in root.Entries)
        {
            if (v is not GonObject block || npc.Length == 0 || !char.IsUpper(npc[0]))
            {
                continue;
            }

            var steps = new List<FavorStep>();
            foreach (var (id, sv) in block.Entries)
            {
                if (sv is GonObject s && Int(s, "favor") is { } favor)
                {
                    var repeat = s.Str("repeat");
                    steps.Add(new FavorStep(id, favor, _text.Get(s.Str("reward_text")),
                        repeat is null || repeat == "infinite" ? null : Int(s, "repeat"), repeat == "infinite",
                        Int(s, "required_age"), Int(s, "required_act"), Int(s, "required_chapter"), Int(s, "required_difficulty")));
                }
            }

            _favor.Add(new NpcFavorTable(npc, steps));
        }
    }

    private void BuildQuotes(GonObject root)
    {
        // vs_boss_quotes, embark_quotes, return_early_quotes, return_quotes: { Class [KEY ...] }
        foreach (var (_, kind) in root.Entries)
        {
            foreach (var (cls, list) in (kind as GonObject)?.Entries ?? [])
            {
                if (list is not GonList keys)
                {
                    continue;
                }

                if (!_quotes.TryGetValue(cls, out var into))
                {
                    _quotes[cls] = into = [];
                }

                into.AddRange(keys.Items.OfType<GonScalar>().Select(k => _text.Get(k.Value)).OfType<string>().Where(t => t.Length > 0));
            }
        }
    }

    private List<NpcTip> BuildTips()
    {
        var tips = new List<NpcTip>();
        foreach (var g in _text.Keys.Select(k => (Key: k, Match: TipKey().Match(k))).Where(x => x.Match.Success)
                     .GroupBy(x => (Npc: x.Match.Groups[1].Value, Topic: x.Match.Groups[2].Value)))
        {
            var lines = g.OrderBy(x => int.Parse(x.Match.Groups[3].Value, CultureInfo.InvariantCulture))
                .Select(x => _text.GetDialogue(x.Key)).OfType<string>().Where(t => t.Length > 0).ToList();
            if (lines.Count > 0)
            {
                var npc = g.Key.Npc;
                tips.Add(new NpcTip(npc[..1] + npc[1..].ToLowerInvariant(), g.Key.Topic, lines));
            }
        }

        return tips;
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^NPC_([A-Z]+)_\1_TIPS_([A-Z0-9_]+?)_([0-9]+)$")]
    private static partial System.Text.RegularExpressions.Regex TipKey();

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
            var idle = (block.Obj("graphics")?["alt_animations"] as GonList)?.Items.OfType<GonList>()
                .Select(p => p.Items.OfType<GonScalar>().Select(s => s.Value).ToList())
                .FirstOrDefault(p => p is ["idle", _])?[1];
            var palette = block.Obj("graphics")?["palette"];
            var palettes = (palette is GonList pl ? pl.Items : palette is null ? [] : [palette]).OfType<GonScalar>()
                .Select(s => int.TryParse(s.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var row) ? row : -1).Where(r => r >= 0).ToList();
            _classes[id] = new ClassInfo(id, ClassName(id) ?? Humanize(id), mods, stats, advanced, idle, palettes)
            {
                AttackPool = Names("attack_pool"),
                ExtraAttacks = block.Obj("innate_passives")?.Obj("TinkererBasicAttackSwitching")?.Str("throw_ability") is { } thrown ? [thrown] : [],
                StarterAbilities = Names("starter_abilities"),
                AbilityPool = Names("ability_pool"),
                PassivePool = Names("passive_pool"),
            };

            IReadOnlyList<string> Names(string key) => block[key] is GonList l ? [.. l.Items.OfType<GonScalar>().Select(s => s.Value).Distinct()] : [];
        }
    }


    /// <summary>Sets each class's colours from the palette rows it names: the row's main colour (entry 1), as the collar shows it.</summary>
    internal void ApplyPalette(IReadOnlyList<IReadOnlyList<Swf.SwfColor>> rows)
    {
        foreach (var (id, info) in _classes.ToList())
        {
            var colors = (info.Palettes ?? []).Where(r => r < rows.Count && rows[r].Count > 1)
                .Select(r => $"#{rows[r][1].R:X2}{rows[r][1].G:X2}{rows[r][1].B:X2}").ToList();
            _classes[id] = info with { Colors = colors };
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
