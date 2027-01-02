using CatManager.Breeding.Inheritance;
using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CatManager.Core.Models;

namespace CatManager.Analytics;

/// <summary>One way to value a stat. The values of a cat's seven stats are added up.</summary>
/// <param name="ClassName">The class it is for; null for every cat.</param>
public sealed record GoalLens(string? ClassName, Func<StatKind, int, double> Value)
{
    public static GoalLens Plain { get; } = new(null, (_, v) => v);

    public double Of(StatBlock stats) => Enum.GetValues<StatKind>().Sum(k => Value(k, stats[k]));
}

/// <summary>What the player breeds for (BREEDING_FORMULAS.md §32). The weights are ESTIMATED.</summary>
/// <param name="Kind">How stats are valued.</param>
/// <param name="Classes">Ids of the classes the player wants: the best cat for each is always kept.</param>
/// <param name="Lenses">A cat or a litter counts by the lens it does best under. Never empty.</param>
public sealed record BreedingGoal(GoalKind Kind, IReadOnlyList<string> Classes, IReadOnlyList<GoalLens> Lenses)
{
    /// <summary>The highest value of a stat seen in any save (TESTED: every cat of one campaign lies within 3 to 7).</summary>
    public const int TopStat = 7;

    public static readonly IReadOnlyList<string> DefaultClasses = ["Medic", "Tank"];

    /// <summary>Strong cats, and a good Cleric and Tank.</summary>
    public static BreedingGoal Default { get; } = new(GoalKind.Strong, DefaultClasses, [GoalLens.Plain]);

    /// <summary>The goal from the player's choices; <paramref name="classes"/> null for a Cleric and a Tank.</summary>
    public static BreedingGoal Of(IGameCatalog catalog, GoalKind kind, IReadOnlyList<string>? classes)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        classes ??= DefaultClasses;
        var profiles = classes.Select(id => catalog.Classes.FirstOrDefault(c => c.Id.Equals(id, StringComparison.OrdinalIgnoreCase)))
            .OfType<ClassInfo>().Select(ClassProfile.FromGameData).Where(p => p.TotalWeight > 0).ToList();
        IReadOnlyList<GoalLens> lenses = kind switch
        {
            GoalKind.Perfect => [new GoalLens(null, (_, v) => v >= TopStat ? 9 : 3 + 0.5 * v)],
            GoalKind.Classes when profiles.Count > 0 => [.. profiles.Select(ForClass)],
            _ => [GoalLens.Plain],
        };
        return new BreedingGoal(kind, classes, lenses);
    }

    /// <summary>Half of the weight on all seven stats alike, half on what the class uses; the weights add up to seven, so the value stays in stat points.</summary>
    private static GoalLens ForClass(ClassProfile p)
    {
        var weights = Enum.GetValues<StatKind>().ToDictionary(k => k, k => 0.5 + 3.5 * Math.Max(0, p.Weights.GetValueOrDefault(k)) / p.TotalWeight);
        return new GoalLens(p.Class.Name, (k, v) => weights[k] * v);
    }

    /// <summary>A cat's seven stats under the lens that suits it best.</summary>
    public double ValueOf(CatOverview cat)
    {
        ArgumentNullException.ThrowIfNull(cat);
        return Lenses.Max(l => l.Of(cat.Record.Stats.Heritable));
    }
}

/// <summary>How close the colony is to a cat with 7 in every stat.</summary>
/// <param name="Closest">The cat with the most sevens; null for an empty colony.</param>
/// <param name="ClosestCount">How many it has.</param>
/// <param name="Present">Stats that some cat living here has at 7.</param>
/// <param name="Missing">Stats nobody here has at 7, with the highest value there is.</param>
public sealed record PerfectProgress(CatOverview? Closest, int ClosestCount, IReadOnlyList<StatKind> Present, IReadOnlyList<(StatKind Stat, int Highest)> Missing)
{
    public static PerfectProgress Of(IEnumerable<CatOverview> cats)
    {
        ArgumentNullException.ThrowIfNull(cats);
        var list = cats.ToList();
        var stats = Enum.GetValues<StatKind>();
        var closest = list.OrderByDescending(Sevens).ThenByDescending(BreedingAdvisor.Total).ThenBy(c => c.Id).FirstOrDefault();
        var highest = stats.Select(k => (Stat: k, Highest: list.Count == 0 ? 0 : list.Max(c => c.Record.Stats.Heritable[k]))).ToList();
        return new PerfectProgress(closest, closest is null ? 0 : Sevens(closest),
            [.. highest.Where(h => h.Highest >= BreedingGoal.TopStat).Select(h => h.Stat)], [.. highest.Where(h => h.Highest < BreedingGoal.TopStat)]);
    }

    public static int Sevens(CatOverview cat)
    {
        ArgumentNullException.ThrowIfNull(cat);
        return Enum.GetValues<StatKind>().Count(k => cat.Record.Stats.Heritable[k] >= BreedingGoal.TopStat);
    }
}
