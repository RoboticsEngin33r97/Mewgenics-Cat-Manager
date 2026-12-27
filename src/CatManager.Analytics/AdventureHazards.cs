using System.Globalization;
using CatManager.Core.GameData;

namespace CatManager.Analytics;

/// <summary>Things on an adventure that turn a good team into a lost one (BREEDING_FORMULAS.md §29): a harder difficulty, and electricity in water.</summary>
public static class AdventureHazards
{
    /// <summary>The area with water in its fights: electricity spreads through water tiles and wet cats (DOCUMENTED: wiki, Elements).</summary>
    public const string WaterArea = "sewers";

    /// <summary>What a harder difficulty does to the bosses; null on Normal. The numbers are the game data's.</summary>
    public static PairReason? Harder(DifficultyInfo? difficulty) => difficulty is not { Level: > 0 } d ? null
        : new PairReason(ReasonKind.Bad, "Harder bosses", string.Create(CultureInfo.InvariantCulture,
            $"On {d.Name} every boss and miniboss has {100 * (d.BossHealth - 1):0} % more health (counted here) and {d.BossEliteTraits} elite trait{(d.BossEliteTraits == 1 ? "" : "s")} drawn at random, such as Brace, more damage, or a shield every round (not counted: they are not known before the fight). Play on Normal until a team gets through safely."), 1);

    /// <summary>An ability that deals electric damage or puts it on the cat's weapon.</summary>
    public static bool IsElectric(AbilityInfo? ability) =>
        ability is not null && (ability.Elements.Contains("Electric", StringComparer.OrdinalIgnoreCase) || ability.Effects.Contains("CurrentWeaponAddElectricElement"));

    /// <summary>
    /// The team's cats that can deal electric damage, or whose class may start with it, when the areas include
    /// <see cref="WaterArea"/>; null when nobody can. That it hit the team's own cats there is TESTED on one campaign only as far
    /// as the game's log shows: four of the nine knockouts of a Sewers run came from the team's Tinkerer throwing its weapon.
    /// </summary>
    public static PairReason? Electric(TeamSuggestion? team, IReadOnlyCollection<string> areas, IGameCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(areas);
        ArgumentNullException.ThrowIfNull(catalog);
        if (team is null || !areas.Contains(WaterArea))
        {
            return null;
        }

        var has = new List<string>();
        var may = new List<string>();
        foreach (var m in team.Members)
        {
            var own = m.Cat.ActiveAbilities.Select(catalog.Ability).OfType<AbilityInfo>().Where(IsElectric).Select(a => a.Name).Distinct().ToList();
            if (own.Count > 0)
            {
                has.Add($"{m.Cat.Name} ({string.Join(", ", own)})");
            }
            else if (m.Class.StarterAbilities.Select(catalog.Ability).Where(IsElectric).Select(a => a!.Name).ToList() is { Count: > 0 } starters)
            {
                may.Add($"{m.Cat.Name} as {m.Class.Name} ({string.Join(" or ", starters)})");
            }
        }

        if (has.Count + may.Count == 0)
        {
            return null;
        }

        var who = string.Join(" ", new[]
        {
            has.Count > 0 ? $"{string.Join(", ", has)} can deal electric damage." : "",
            may.Count > 0 ? $"{string.Join(", ", may)} may start with it." : "",
        }.Where(x => x.Length > 0));
        return new PairReason(has.Count > 0 ? ReasonKind.Bad : ReasonKind.Mixed, "Electricity in water",
            $"{who} In {catalog.Chapters.FirstOrDefault(c => c.Id == WaterArea)?.Name ?? "The Sewers"} it spreads through water, wet cats and metal, and can hit your own team: keep the others dry and away from the target.", 0.85);
    }
}
