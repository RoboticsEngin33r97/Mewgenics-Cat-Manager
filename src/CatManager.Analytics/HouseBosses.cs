using System.Globalization;
using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CatManager.Core.Models;

namespace CatManager.Analytics;

/// <summary>What a <see cref="BossCounter"/> looks for in a cat.</summary>
public enum CounterKind
{
    /// <summary>An active ability with this damage element (game data <c>elements</c>, e.g. Water, Fire, Electric).</summary>
    Element,
    /// <summary>An active ability that applies this status (keys of the ability's <c>effects</c>, e.g. Poison, Stun, Cleanse).</summary>
    Effect,
    /// <summary>An active ability that knocks back (a positive <c>knockback</c>).</summary>
    Knockback,
    /// <summary>An active ability that does this (<see cref="AbilityFunction"/>, e.g. RangedDamage, Spawn).</summary>
    Function,
    /// <summary>The cat's class (collar id, e.g. Butcher).</summary>
    Class,
    /// <summary>A specific active ability (its id or the id it upgrades, e.g. EatRock).</summary>
    Ability,
    /// <summary>A specific passive or disorder (its id, e.g. MountainForm).</summary>
    Passive,
}

/// <summary>
/// Something in a cat that helps (positive points) or hurts (negative points) against one house boss. Ability-based
/// counters score <see cref="Points"/> for each of the cat's active abilities that matches, at most
/// <see cref="BossCounter.MaxMatches"/> times; class and passive counters score once.
/// </summary>
/// <param name="Why">The reason, from the wiki page of the boss or from the game data.</param>
public sealed record BossCounter(CounterKind Kind, string Value, double Points, string Why)
{
    /// <summary>How many of a cat's abilities one counter counts at most (so a cat full of fire spells is not sunk without limit).</summary>
    public const int MaxMatches = 2;
}

/// <summary>
/// One house boss fight and what helps against it (BREEDING_FORMULAS.md §25). Health is the Normal difficulty value
/// from the wiki. The counters and tips are DOCUMENTED (the boss's wiki page, dated in <see cref="Source"/>); turning
/// them into points and stat weights is this app's own ESTIMATE.
/// </summary>
/// <param name="Id">The fight's id in <c>data/house_boss_info.gon</c>.</param>
/// <param name="StatWeights">How much each fight stat counts (1 when not listed).</param>
/// <param name="RoleWeights">How much covering each team role is worth, in stat points (the general default when not listed).</param>
public sealed record HouseBossProfile(string Id, string Name, int Act, string Health, string Summary, string Source,
    IReadOnlyDictionary<StatKind, double> StatWeights, IReadOnlyList<BossCounter> Counters, IReadOnlyDictionary<TeamRole, double> RoleWeights)
{
    /// <summary>The numbers of <see cref="Health"/> added up ("250 head + 250 body" = 500); 400, the first boss's, when no boss is chosen.</summary>
    public int TotalHealth => Health.Split(' ').Sum(w => int.TryParse(w, out var n) ? n : 0) is > 0 and var sum ? sum : HouseBosses.UsualHealth;

    public double StatWeight(StatKind k) => StatWeights.GetValueOrDefault(k, 1);

    /// <summary>The boss's portraits in swfs/portraits.swf (two for the kaiju fight), drawn from the user's installation.</summary>
    public IReadOnlyList<string> Portraits => HouseBosses.PortraitsOf(Id);

    public override string ToString() => Name;
}

/// <summary>A cat's points against one boss and what they come from.</summary>
public sealed record BossFit(double Points, IReadOnlyList<string> Parts, IReadOnlyList<string> Helps, IReadOnlyList<string> Hurts)
{
    public static BossFit None { get; } = new(0, [], [], []);
}

/// <summary>The nine house boss fights in the game (data/house_boss_info.gon) and their counters (wiki).</summary>
public static class HouseBosses
{
    /// <summary>Health to measure a team against when no boss is chosen: Guillotina's.</summary>
    public const int UsualHealth = 400;

    private static readonly IReadOnlyDictionary<StatKind, double> Even = new Dictionary<StatKind, double>();
    private static readonly IReadOnlyDictionary<TeamRole, double> DefaultRoles = new Dictionary<TeamRole, double>();

    private static BossCounter C(CounterKind kind, string value, double points, string why) => new(kind, value, points, why);

    /// <summary>All fights in the order the game brings them (act, then index).</summary>
    public static IReadOnlyList<HouseBossProfile> All { get; } =
    [
        new("guillotina_1", "Guillotina", 1, "400",
            "Three actions a round, swallows cats, enrages at 200 HP (heals 50, +100 max HP, cleanses). Mobility matters most.",
            "wiki: Guillotina (last edited 2 Dec 2026)",
            new Dictionary<StatKind, double> { [StatKind.Speed] = 1.5 },
            [
                C(CounterKind.Knockback, "", 2, "strong knockback lets you kite her"),
                C(CounterKind.Element, "Water", 2, "water grows Tall Grass: +50 % dodge"),
                C(CounterKind.Element, "Ice", 2, "ice is useful crowd control"),
                C(CounterKind.Effect, "Freeze", 2, "crowd control"),
                C(CounterKind.Effect, "Immobile", 2, "Immobile is useful crowd control"),
                C(CounterKind.Effect, "Petrify", 2, "Petrify is useful crowd control"),
                C(CounterKind.Effect, "Poison", 2, "poison limits her phase-2 health gain"),
                C(CounterKind.Element, "Fire", -1, "fire is risky: Burn and fire tiles"),
                C(CounterKind.Function, nameof(AbilityFunction.Spawn), -1, "she eats weak summons in phase 2"),
            ],
            DefaultRoles),
        new("guillotina_2", "Guillotina 2", 1, "250 head + 250 body",
            "A head (3 turns a round) and a body. When one part dies the other heals 100. Focus the head first.",
            "wiki: Guillotina 2 (last edited 2 Dec 2026)",
            Even,
            [
                C(CounterKind.Function, nameof(AbilityFunction.RangedDamage), 1, "reaching the head from a distance helps focus it first"),
                C(CounterKind.Effect, "Stun", 1, "stopping the head's three turns"),
            ],
            DefaultRoles),
        new("guillotina_3", "Guillotina 3", 1, "200 head + 400 body",
            "Poisons and hexes the whole party, spawns maggots and Mama Maggot. Hit the body first; she is a Maggot, so Holy does nothing.",
            "wiki: Guillotina 3 (last edited 9 Dec 2026)",
            Even,
            [
                C(CounterKind.Class, "Butcher", 3, "the Butcher's hook helps positioning"),
                C(CounterKind.Effect, "Cleanse", 2, "debuff removal offsets the Poison and Hex"),
                C(CounterKind.Knockback, "", 2, "knockback keeps the body from reaching the head"),
                C(CounterKind.Effect, "Immobile", 2, "immobilising the body (Bear Trap, Grapple) lets cats hit the head safely"),
                C(CounterKind.Ability, "BearTrap", 2, "a Bear Trap immobilises the body so cats can hit the head safely"),
                C(CounterKind.Ability, "Grapple", 2, "Grapple immobilises the body so cats can hit the head safely"),
                C(CounterKind.Effect, "Stun", 1, "crowd control against the maggots"),
                C(CounterKind.Effect, "Freeze", 1, "crowd control against the maggots"),
                C(CounterKind.Element, "Holy", -2, "she is a Maggot, not Undead: Holy damage does not affect her (Holy heals still work)"),
            ],
            new Dictionary<TeamRole, double> { [TeamRole.Healer] = 8 }),
        new("pyrophina", "Pyrophina", 2, "600",
            "Immune to knockback and to fire (Burn, her fire tiles). Roars everyone to the edge, breathes fire, throws cats into lava.",
            "wiki: Pyrophina (last edited 2 Dec 2026); immunities also in data/characters/kaijus.gon",
            Even,
            [
                C(CounterKind.Element, "Water", 3, "water (Wet, water tiles) keeps Burn under control"),
                C(CounterKind.Element, "Earth", 2, "earth spells turn fire into dirt for safe spots"),
                C(CounterKind.Passive, "MountainForm", 4, "Mountain Form+ gives fire and knockback immunity"),
                C(CounterKind.Effect, "Cleanse", 1, "removes Burn"),
                C(CounterKind.Element, "Fire", -3, "she is immune to fire damage"),
                C(CounterKind.Effect, "Burn", -2, "she is immune to Burn"),
                C(CounterKind.Knockback, "", -1, "she is immune to knockback"),
            ],
            DefaultRoles),
        new("zaratana", "Zaratana", 2, "600",
            "A Rock kaiju: meteor bombardments, spin dash, turtles up with 10 Brace. Rocks litter the arena.",
            "wiki: Zaratana (last edited 8 Dec 2026)",
            Even,
            [
                C(CounterKind.Ability, "EatRock", 4, "Eat Rock gives +5 shield, +1 STR and hits her for 5: she counts as a Rock"),
                C(CounterKind.Class, "Butcher", 3, "a Butcher instantly clears her rocks"),
                C(CounterKind.Class, "Tank", 1, "Eat Rock is a Tank ability"),
            ],
            DefaultRoles),
        new("pyrophina_vs_zaratana", "Pyrophina vs Zaratana", 2, "1000 each",
            "The two kaijus fight each other; the danger is their area attacks and the terrain. Chaotic: tanks, healing and cleansing.",
            "wiki: Pyrophina vs Zaratana (last edited 2 Dec 2026)",
            Even,
            [
                C(CounterKind.Class, "Tank", 2, "tanks with Brace survive the chaos"),
                C(CounterKind.Effect, "Shield", 1, "shields soak the area attacks"),
                C(CounterKind.Effect, "Cleanse", 2, "cleansing is recommended"),
                C(CounterKind.Element, "Water", 2, "a water source helps against Burn"),
                C(CounterKind.Class, "Butcher", 2, "a Butcher helps clear rocks"),
                C(CounterKind.Passive, "MountainForm", 3, "fire immunity is very useful"),
                C(CounterKind.Ability, "SoulLink", 2, "Soul Link on both kaijus shortens the fight"),
            ],
            new Dictionary<TeamRole, double> { [TeamRole.Healer] = 10, [TeamRole.FrontLine] = 8 }),
        new("terminator_1", "C-800", 3, "250 + 50 Brace",
            "A robot with grenades and a rotating firearm (shotgun, sniper, SMG); walks towards cats that cast spells. An endurance fight.",
            "wiki: C-800 (last edited 2 Dec 2026)",
            new Dictionary<StatKind, double> { [StatKind.Constitution] = 1.5 },
            [
                C(CounterKind.Element, "Electric", 2, "Electric makes it Energized"),
                C(CounterKind.Effect, "Poison", 2, "poison chips it passively"),
                C(CounterKind.Effect, "Bleed", 2, "bleed chips it passively"),
                C(CounterKind.Effect, "Thorns", 2, "thorns strip its Brace faster"),
                C(CounterKind.Effect, "DivineShield", 2, "Holy Shield blocks the sniper shots"),
                C(CounterKind.Passive, "Hack", 3, "Hack's critical hits strip all Brace"),
            ],
            DefaultRoles),
        new("terminator_2", "C-1000", 3, "500",
            "Starts with 100 % dodge; copies the abilities, items and stats of a cat it stands next to; its stab ignores shields.",
            "wiki: C-1000 (last edited 2 Dec 2026)",
            Even,
            [
                C(CounterKind.Element, "Electric", 2, "Electric makes it Energized"),
                C(CounterKind.Effect, "Fear", 2, "Fear makes it run instead of copying"),
                C(CounterKind.Passive, "HardHead", 4, "Hard Head blocks its copying"),
                C(CounterKind.Passive, "HawkEye", 2, "Bullseye makes ranged attacks unmissable"),
                C(CounterKind.Ability, "Backflip", 2, "Backflip dodges its copying"),
                C(CounterKind.Passive, "Stinky", 2, "Stinky stops it from copying"),
            ],
            DefaultRoles),
        new("terminator_3", "Hitler III", 3, "100 + 100 Shield",
            "Summons up to 14 armoured robo minibosses two at a time, then fights; armour applies to him and the robos.",
            "wiki: Hitler III (page read 20 Dec 2026)",
            Even,
            [
                C(CounterKind.Class, "Thief", 3, "Thief abilities that ignore shields help against the armour"),
                C(CounterKind.Ability, "Crushinator", 3, "Crushinator damages only Shield and stuns shielded targets"),
                C(CounterKind.Effect, "Stun", 1, "stuns stop the robos"),
            ],
            DefaultRoles),
    ];

    // Portrait symbols of swfs/portraits.swf per fight (VERIFIED: a test checks each exists). Guillotina 2 and 3 show
    // the part the wiki says to focus (the head; the body), the kaiju fight both kaijus.
    private static readonly Dictionary<string, string[]> PortraitNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["guillotina_1"] = ["Guillotina1Portrait"],
        ["guillotina_2"] = ["Guillotina2HeadPortrait"],
        ["guillotina_3"] = ["Guillotina3BodyPortrait"],
        ["pyrophina"] = ["PyrophinaPortrait"],
        ["zaratana"] = ["ZaratanaPortrait"],
        ["pyrophina_vs_zaratana"] = ["PyrophinaPortrait", "ZaratanaPortrait"],
        ["terminator_1"] = ["Terminator1Portrait"],
        ["terminator_2"] = ["Terminator2Portrait"],
        ["terminator_3"] = ["HitlerPortrait"],
    };

    /// <summary>Portrait symbol names for a fight; empty when unknown.</summary>
    public static IReadOnlyList<string> PortraitsOf(string id) => PortraitNames.TryGetValue(id, out var p) ? p : [];

    /// <summary>The profile with this id, or null.</summary>
    /// <summary>
    /// No particular boss: stats, abilities and team roles only (no counters, no extra weights). Not one of
    /// <see cref="All"/>; lets the team card show the strongest retired cats for any fight.
    /// </summary>
    public static HouseBossProfile Any { get; } = new("any", "Any boss", 0, "", "No boss-specific weighing: the strongest team of retired cats by stats, abilities and team roles.", "",
        new Dictionary<StatKind, double>(), [], new Dictionary<TeamRole, double>());

    /// <summary>True for <see cref="Any"/>.</summary>
    public static bool IsAny(HouseBossProfile? boss) => boss is not null && ReferenceEquals(boss, Any);

    public static HouseBossProfile? Find(string? id) =>
        string.Equals(id, Any.Id, StringComparison.OrdinalIgnoreCase) ? Any : All.FirstOrDefault(b => string.Equals(b.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// A cat's points against a boss: its extra stat weight, plus the sum of every counter that matches it (see
    /// <see cref="BossCounter"/>). A negative element counter (an immunity) only counts abilities that do damage, so a Holy
    /// heal is not marked down against a boss immune to Holy damage. Abilities the game data does not know add nothing.
    /// </summary>
    public static BossFit Fit(CatOverview cat, ClassInfo? cls, HouseBossProfile boss, IGameCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(cat);
        ArgumentNullException.ThrowIfNull(boss);
        ArgumentNullException.ThrowIfNull(catalog);
        var abilities = cat.ActiveAbilities.Select(catalog.Ability).OfType<AbilityInfo>().ToList();
        var points = 0.0;
        var parts = new List<string>();
        var helps = new List<string>();
        var hurts = new List<string>();
        foreach (var (k, w) in boss.StatWeights.Where(x => x.Value != 1))
        {
            var extra = (w - 1) * HouseDefence.FightStat(cat, k, cls);
            points += extra;
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{ClassProfile.Abbreviation(k)} ×{w:0.##} {extra:+0.#;-0.#;0}"));
        }

        foreach (var c in boss.Counters)
        {
            List<string> matched = c.Kind switch
            {
                CounterKind.Class => cls is not null && Same(cls.Id, c.Value) ? [cls.Name] : [],
                CounterKind.Passive => cat.Passives.Select(p => p.Id).Concat(cat.Disorders.Select(d => d.Id))
                    .Where(id => Same(id, c.Value)).Select(id => catalog.Passive(id)?.Name ?? id).Take(1).ToList(),
                _ => abilities.Where(a => Matches(a, c) && (c.Points > 0 || c.Kind != CounterKind.Element || a.Functions.HasFlag(AbilityFunction.Damage))).Select(a => a.Name).Distinct().Take(BossCounter.MaxMatches).ToList(),
            };
            if (matched.Count == 0)
            {
                continue;
            }

            var p = c.Points * matched.Count;
            points += p;
            var line = string.Create(CultureInfo.InvariantCulture, $"{string.Join(", ", matched)}{Tag(c)} {p:+0.#;-0.#}");
            parts.Add(line);
            (c.Points > 0 ? helps : hurts).Add($"{string.Join(", ", matched)}: {c.Why}");
        }

        return new BossFit(points, parts, helps, hurts);
    }

    /// <summary>What matched, after the names: " (Water)", " (knockback)"; nothing for a class or passive, whose name says it.</summary>
    private static string Tag(BossCounter c) => c.Kind switch
    {
        CounterKind.Element or CounterKind.Effect => $" ({c.Value})",
        CounterKind.Knockback => " (knockback)",
        CounterKind.Function => c.Value == nameof(AbilityFunction.RangedDamage) ? " (ranged)" : $" ({c.Value.ToLowerInvariant()})",
        _ => "",
    };

    private static bool Matches(AbilityInfo a, BossCounter c) => c.Kind switch
    {
        CounterKind.Element => a.Elements.Contains(c.Value),
        CounterKind.Effect => a.Effects.Contains(c.Value),
        CounterKind.Knockback => a.Knockback,
        CounterKind.Function => Enum.TryParse<AbilityFunction>(c.Value, out var f) && a.Functions.HasFlag(f),
        CounterKind.Ability => Same(a.Id, c.Value) || Same(a.VariantOf, c.Value),
        _ => false,
    };

    private static bool Same(string? a, string b) => a is not null && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
