using System.Globalization;
using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CatManager.Core.Models;

namespace CatManager.Analytics;

/// <summary>
/// About how much damage a cat does to one enemy per turn (BREEDING_FORMULAS.md §27). The base damage, hits, mana cost and limits
/// are read from the game data; how stats add to it is DOCUMENTED (wiki: Stats, last edited 11 Dec 2026). That a cat spends all its
/// mana on its best attack and always hits is this app's ESTIMATE: read it as a way to compare cats, not as what a fight will show.
/// Damage from statuses, summons, items, criticals and passives is not counted.
/// </summary>
public static class DamageEstimate
{
    /// <summary>Turns the mana is spread over, and the length of fight a team is measured against.</summary>
    public const int Turns = 10;

    /// <summary>What a stat adds to one hit: Strength −5 for a basic melee attack, half of it for a melee ability, half of Dexterity −5 for a ranged one.</summary>
    public static int Bonus(DamageScale scale, IReadOnlyDictionary<StatKind, int> stats)
    {
        ArgumentNullException.ThrowIfNull(stats);
        return scale switch
        {
            DamageScale.Melee => stats[StatKind.Strength] - 5,
            DamageScale.MeleeAbility => Half(stats[StatKind.Strength] - 5),
            DamageScale.Ranged => Half(stats[StatKind.Dexterity] - 5),
            _ => 0,
        };

        static int Half(int n) => (int)Math.Floor(n / 2.0);
    }

    /// <summary>One use of an attack against an enemy with this much Brace: each hit does that much less, but at least 1 (wiki: Brace).</summary>
    public static double PerUse(AttackDamage attack, IReadOnlyDictionary<StatKind, int> stats, int brace = 0)
    {
        ArgumentNullException.ThrowIfNull(attack);
        var hit = (attack.Base + Bonus(attack.Scale, stats)) / (attack.Halved ? 2.0 : 1);
        return hit <= 0 ? 0 : attack.Hits * Math.Max(1, Math.Ceiling(hit) - brace);
    }

    /// <summary>
    /// Damage per turn over <see cref="Turns"/> turns: the best attack that takes the turn's action, plus the attacks paid with mana,
    /// the most damage per mana first. Mana: Charisma at the start and Intelligence each turn after.
    /// </summary>
    public static double PerTurn(IEnumerable<AbilityInfo> attacks, IReadOnlyDictionary<StatKind, int> stats, int brace = 0)
    {
        ArgumentNullException.ThrowIfNull(attacks);
        ArgumentNullException.ThrowIfNull(stats);
        var all = attacks.Select(a => a.Attack).OfType<AttackDamage>().Select(a => (Attack: a, Damage: PerUse(a, stats, brace))).Where(a => a.Damage > 0).ToList();
        var total = Turns * all.Where(a => a.Attack.TakesAction).Select(a => a.Damage).DefaultIfEmpty(0).Max();
        double mana = Math.Max(0, stats[StatKind.Charisma]) + ((Turns - 1) * Math.Max(0, stats[StatKind.Intelligence]));
        foreach (var (a, damage) in all.Where(a => !a.Attack.TakesAction).OrderByDescending(a => a.Damage / Math.Max(0.1, a.Attack.Mana)))
        {
            var most = a.OncePerFight ? 1 : a.OncePerTurn || a.Mana == 0 ? Turns : int.MaxValue;
            var uses = a.Mana == 0 ? most : Math.Min(most, Math.Floor(mana / a.Mana));
            total += uses * damage;
            mana -= uses * a.Mana;
        }

        return total / Turns;
    }

    /// <summary>
    /// A cat's damage per turn in a class. A cat that does not wear the collar yet also gets one ability of the class's starter
    /// list: the mean over the list, each as likely.
    /// </summary>
    public static double PerTurn(CatOverview cat, ClassInfo? cls, IGameCatalog catalog, int brace = 0)
    {
        ArgumentNullException.ThrowIfNull(cat);
        ArgumentNullException.ThrowIfNull(catalog);
        var stats = Enum.GetValues<StatKind>().ToDictionary(k => k, k => HouseDefence.FightStat(cat, k, cls));
        var own = cat.ActiveAbilities.Select(catalog.Ability).OfType<AbilityInfo>().ToList();
        var basics = (cls?.AttackPool ?? []).Concat(cls?.ExtraAttacks ?? []).Select(catalog.Ability).OfType<AbilityInfo>()
            .Select(a => a.Attack is { } d ? a with { Attack = d with { TakesAction = true } } : a).ToList();

        // Several basic attacks (Jester, collarless): one of them at random.
        var kits = basics.Count > 1 && cls!.ExtraAttacks.Count == 0 ? basics.Select(b => new List<AbilityInfo> { b }).ToList() : [basics];
        var wears = cls is null || string.Equals(cls.Id, cat.Record.Collar, StringComparison.OrdinalIgnoreCase);
        var starters = wears ? [] : cls!.StarterAbilities.Select(catalog.Ability).OfType<AbilityInfo>().ToList();
        return kits.Average(basic => starters.Count == 0
            ? PerTurn(basic.Concat(own), stats, brace)
            : starters.Average(s => PerTurn(basic.Concat(own).Append(s), stats, brace)));
    }

    /// <summary>The health a team has to take off in a fight: the main enemies, those with at least half as much as the biggest.</summary>
    public static int Health(IEnumerable<EnemyInfo> enemies)
    {
        ArgumentNullException.ThrowIfNull(enemies);
        var all = enemies.Select(e => e.Health ?? 0).ToList();
        return all.Where(h => 2 * h >= all.Max()).Sum();
    }

    /// <summary>How much of the health the team takes off in <see cref="Turns"/> turns, at most 1.</summary>
    public static double Share(double perTurn, double health) => health <= 0 ? 1 : Math.Min(1, perTurn * Turns / health);

    /// <summary>For the user, e.g. "about 22 damage a turn, 400 health: about 19 turns".</summary>
    public static string Text(double perTurn, double health) => string.Create(CultureInfo.InvariantCulture,
        $"about {perTurn:0} damage a turn against {health:0} health{(perTurn >= 0.5 ? string.Create(CultureInfo.InvariantCulture, $": about {Math.Ceiling(health / perTurn):0} turns") : "")}");
}
