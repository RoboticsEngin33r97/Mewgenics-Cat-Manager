using CatManager.Breeding.Inheritance;
using CatManager.Core.Colony;
using CatManager.Core.Models;

namespace CatManager.Analytics;

/// <summary>
/// What two cats can expect of their kittens, as one number to compare pairs by (BREEDING_FORMULAS.md §31).
/// The stat odds and the risks are <see cref="BreedingRules"/>; how much a risk costs is ESTIMATED.
/// </summary>
/// <param name="Kinship">Their kinship, which is the kittens' inbreeding coefficient.</param>
/// <param name="Expected">The seven inherited stats of a kitten added up, on average.</param>
/// <param name="Good">About the best of ten kittens: the average and 1.54 standard deviations, never above <paramref name="Best"/>.</param>
/// <param name="Best">The sum when every stat is the better parent's.</param>
/// <param name="DefectChance">Chance that inbreeding gives a kitten a new birth defect.</param>
/// <param name="Value">What the pair is worth for the goal: <paramref name="Good"/> as the goal values stats, minus the cost of the risks.</param>
public sealed record LitterOutlook(CatOverview A, CatOverview B, double Kinship, double Expected, double Good, int Best, double DefectChance, double Value)
{
    /// <summary>Closer relatives than this are never suggested as a pair: half-siblings (0.125) are just allowed, siblings (0.25) are not.</summary>
    public const double MaxKinship = 0.15;

    /// <summary>Stat points a certain birth defect or disorder costs (ESTIMATED).</summary>
    public const double TroubleCost = 10;

    /// <summary>The mean of the highest of ten draws from a normal distribution, in standard deviations.</summary>
    private const double BestOfTen = 1.54;

    private static readonly StatKind[] Stats = Enum.GetValues<StatKind>();

    /// <summary>The value under each of the goal's lenses, in their order; <see cref="Value"/> is the highest.</summary>
    public IReadOnlyList<double> LensValues { get; init; } = [];

    /// <summary>The class whose lens gives <see cref="Value"/>; null when the goal is not about classes.</summary>
    public string? ForClass { get; init; }

    /// <summary>Stats a kitten can have at 7.</summary>
    public int Sevens { get; init; }

    /// <summary>Chance that a kitten gets all of them.</summary>
    public double SevensChance { get; init; }

    public bool TooClose => Kinship > MaxKinship;

    /// <summary>The other cat of the pair.</summary>
    public CatOverview PartnerOf(CatId id) => A.Id == id ? B : A;

    /// <summary>The two can have kittens: one of them is neutral (the game then ignores what they like), or their sexes differ and neither likes only its own. DOCUMENTED: the wiki's Breeding page.</summary>
    public static bool CanPair(CatOverview a, CatOverview b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        return a.Id != b.Id
            && (a.Record.Sex == Sex.Neutral || b.Record.Sex == Sex.Neutral
                || (a.Record.Sex != b.Record.Sex && a.Record.Personality.Sexuality <= 0.9 && b.Record.Personality.Sexuality <= 0.9));
    }

    public static LitterOutlook Of(CatOverview a, CatOverview b, double kinship, int stimulation, BreedingGoal? goal = null)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        goal ??= BreedingGoal.Default;
        var stats = Stats.Select(k => InheritanceCalculator.Stat(k, a.Record.Stats.Heritable[k], b.Record.Stats.Heritable[k], stimulation)).ToList();
        var defect = BreedingRules.NewBirthDefectChance(kinship);
        var trouble = defect + InheritedTrouble(a) + InheritedTrouble(b) + BreedingRules.InbreedingDisorderChance(kinship) - BreedingRules.InbreedingDisorderChance(0);
        var values = goal.Lenses.Select(l => GoodOf(stats, l) - TroubleCost * trouble).ToList();
        var value = values.Max();
        var tops = stats.Where(s => s.Max >= BreedingGoal.TopStat).ToList();
        return new LitterOutlook(a, b, kinship, stats.Sum(s => s.Expected), GoodOf(stats, GoalLens.Plain), stats.Sum(s => s.Max), defect, value)
        {
            LensValues = values,
            ForClass = goal.Lenses[values.IndexOf(value)].ClassName,
            Sevens = tops.Count,
            SevensChance = tops.Aggregate(1.0, (p, s) => p * s.ChanceAtLeast(BreedingGoal.TopStat)),
        };
    }

    /// <summary>About the best of ten kittens under a lens.</summary>
    private static double GoodOf(List<StatPrediction> stats, GoalLens lens)
    {
        double mean = 0, variance = 0, best = 0;
        foreach (var s in stats)
        {
            var (x, y) = (lens.Value(s.Stat, s.FromA), lens.Value(s.Stat, s.FromB));
            mean += x * s.ChanceFromA + y * s.ChanceFromB;
            variance += (x - y) * (x - y) * s.ChanceFromA * s.ChanceFromB;
            best += Math.Max(x, y);
        }

        return Math.Min(best, mean + BestOfTen * Math.Sqrt(variance));
    }

    /// <summary>Disorders and birth defects a kitten can expect from one parent: 15 % for a disorder, about half of its defects.</summary>
    private static double InheritedTrouble(CatOverview cat) =>
        (cat.Disorders.Count > 0 ? BreedingRules.ParentDisorderChance : 0) + Math.Min(1, 0.5 * cat.Mutations.Count(m => m.IsBirthDefect == true));
}
