using System.Globalization;
using CatManager.Analytics;
using CatManager.Breeding.Genetics;
using CatManager.Core.Colony;
using CatManager.Core.Models;

namespace CatManager.Skia;

public enum SheetChartKind
{
    /// <summary>Lying bars with the name and value written out; for things with names.</summary>
    Bars,

    /// <summary>Standing columns; for values in order, such as a distribution or days.</summary>
    Columns,

    /// <summary>A line through averages, whose scale need not start at zero.</summary>
    Line,
}

/// <param name="Unit">Written after a value, e.g. "cats".</param>
/// <param name="Format">Number format of the values.</param>
public sealed record SheetChart(string Title, string Note, SheetChartKind Kind, IReadOnlyList<DataPoint> Points, string Unit = "cats", string Format = "0")
{
    public string Value(DataPoint p)
    {
        ArgumentNullException.ThrowIfNull(p);
        var unit = p.Value == 1 ? Unit.TrimEnd('s') : Unit;
        return p.Value.ToString(Format, CultureInfo.InvariantCulture) + (unit.Length > 0 ? " " + unit : "");
    }

    /// <summary>"Day 14: 6 cats", with what the point rests on when known.</summary>
    public string Describe(DataPoint p) => $"{p?.Label}: {Value(p!)}{(p!.Detail is { } d ? $" ({d})" : "")}";
}

public sealed record StatisticsPart(string Title, IReadOnlyList<SheetLine> Facts, IReadOnlyList<SheetChart> Charts, IReadOnlyList<UnavailableStatistic> Unavailable);

/// <summary>The phone's Colony Statistics: the desktop's figures (<see cref="ColonyStatistics"/>) in parts for a small screen.</summary>
public sealed record ColonySheet(string Covered, IReadOnlyList<StatisticsPart> Parts)
{
    public const string StatChart = "Base stat distribution";
    private const int Most = 10;

    /// <param name="stat">Which stat <see cref="StatChart"/> shows.</param>
    public static ColonySheet Of(ColonyModel colony, KinshipCalculator kinship, StatisticsFilter filter, StatKind stat)
    {
        ArgumentNullException.ThrowIfNull(colony);
        var r = ColonyStatistics.Compute(colony, kinship, filter);
        var o = r.Overview;
        string Percent(double? v) => v is { } x ? Formatting.Percent(x) : "unknown";

        var overview = new StatisticsPart("Overview",
        [
            new("Cats", Text(o.Total)),
            new("Living", $"{Text(o.Living)} ({Text(o.InHouse)} in the house, {Text(o.OnAdventure)} on an adventure)"),
            new("Dead", Text(o.Dead)),
            new("Departed", Text(o.Departed)),
            .. o.UnknownWhereabouts > 0 ? new SheetLine[] { new("Whereabouts unknown", Text(o.UnknownWhereabouts)) } : [],
            new("Generations", Text(o.Generations)),
            new("Litters", $"{Text(o.Litters)}, average size {Number(o.AverageLitterSize, "0.00")}"),
            new("Average age", o.AverageAgeDays is { } age ? $"{Number(age, "0.0")} days (living cats)" : "unknown"),
            new("Average total stats", Number(o.AverageTotalBaseStats, "0.00")),
            .. o.AverageBaseStats.Select(kv => new SheetLine("Average " + Formatting.StatShort(kv.Key), Number(kv.Value, "0.00"))),
        ],
        [
            new("Status", "Where the cats are.", SheetChartKind.Bars, r.ByStatus),
            new("Sex", "As stored on each cat.", SheetChartKind.Bars, r.BySex),
            new("Classes", "Cats per class.", SheetChartKind.Bars, r.ByClass),
            new("Generations", "Cats per generation. 0 is founders; unknown has no recorded parents.", SheetChartKind.Columns, r.ByGeneration),
            new(StatChart, "Cats per value of a base stat, which is what kittens inherit.", SheetChartKind.Columns, r.StatHistograms.GetValueOrDefault(stat) ?? []),
            new("Total base stats", "Cats per sum of the seven base stats.", SheetChartKind.Columns, r.TotalBaseStatHistogram),
            new("Total base stats by generation", "Average per generation. The scale does not start at zero.", SheetChartKind.Line, r.AverageTotalByGeneration, "", "0.0"),
            new("Births per day", "Cats by birth day. Starter cats, born before day 0, are left out.", SheetChartKind.Columns, r.BirthsPerDay),
        ], []);

        var genetics = new StatisticsPart("Genetics",
        [
            new("Average inbreeding", Percent(r.AverageInbreeding) + " (the game's value)"),
            new("Highest inbreeding", Percent(r.HighestInbreeding) + (r.MostInbredCat is { } name ? $" ({name})" : "")),
            new("Different mutations", $"{Text(r.UniqueMutations)}, of which {Text(r.RareMutations)} on a single cat"),
            new("Cats with a disorder", Text(r.CatsWithDisorders)),
            .. r.Diversity is { } d ? new SheetLine[]
            {
                new("Founders", $"{Text(d.Founders)} behind the living cats; as if {Number(d.EffectiveFounders, "0.00")} had given equally much"),
                new("Gene diversity", $"{Number(d.GeneDiversity, "0.000")} (living cats; 1 is unrelated)"),
                new("Genes of unknown origin", Percent(d.UnknownAncestryShare)),
            } : [],
        ],
        [
            new("Most common mutations", $"Cats with each mutation, the {Text(Most)} most common. Birth defects are left out.", SheetChartKind.Bars, [.. r.MutationFrequency.Take(Most)]),
            new("Mutations per cat", "Cats by number of mutated parts.", SheetChartKind.Columns, r.MutationsPerCat),
            new("Mutations by generation", "Average number of mutated parts per cat.", SheetChartKind.Line, r.MutationsByGeneration, "", "0.00"),
            new("Inbreeding", "Cats with recorded parents, by the game's coefficient.", SheetChartKind.Columns, r.InbreedingHistogram),
            new("Inbreeding categories", "Descriptive bands, not a game mechanic.", SheetChartKind.Bars, r.InbreedingCategories),
            new("Disorders", $"Cats with each disorder, the {Text(Most)} most common.", SheetChartKind.Bars, [.. r.DisorderFrequency.Take(Most)]),
        ], []);

        var history = new StatisticsPart("History",
        [
            new("Death rate", Percent(r.DeathRate) + " of these cats are dead"),
            new("Average lifespan", r.AverageLifespanDays is { } life ? $"{Number(life, "0.0")} days ({Text(r.LifespanSample)} cats that died in the house)" : "no deaths in the house recorded"),
            new("Cleared a zone", $"{Text(r.CatsWithClearedZones)} cats have cleared at least one"),
        ],
        [
            new("Deaths by cause", "The save records only old age and battle.", SheetChartKind.Bars, r.DeathsByCause),
            new("Deaths by class", "Dead cats per class.", SheetChartKind.Bars, r.DeathsByClass),
            new("Most kittens", $"Recorded kittens per cat, the {Text(Most)} with most.", SheetChartKind.Bars, r.MostProlific, "kittens"),
            new("Largest bloodlines", $"Founders by living descendants, the {Text(Most)} largest.", SheetChartKind.Bars, r.LargestBloodlines, "descendants"),
        ], r.Unavailable);

        return new ColonySheet($"{Text(r.CatsCovered)} of {Text(colony.Cats.Count)} cats", [overview, genetics, history]);
    }

    private static string Number(double? v, string format) => v is { } x ? x.ToString(format, CultureInfo.InvariantCulture) : "unknown";

    private static string Text(int v) => v.ToString(CultureInfo.InvariantCulture);
}
