using CatManager.Breeding.Genetics;
using CatManager.Core.Colony;
using CatManager.Core.Models;

namespace CatManager.Analytics;

/// <summary>Which cats the statistics cover. Null members mean "no restriction".</summary>
public sealed record StatisticsFilter
{
    public int? MinGeneration { get; init; }
    public int? MaxGeneration { get; init; }
    public IReadOnlySet<CatStatus>? Statuses { get; init; }
    public IReadOnlySet<Sex>? Sexes { get; init; }
    public IReadOnlySet<string>? Classes { get; init; }

    public static StatisticsFilter All { get; } = new();

    /// <summary>True when the cat passes every part of the filter; an unset part lets every cat through.</summary>
    public bool Matches(CatOverview c)
    {
        ArgumentNullException.ThrowIfNull(c);
        return (MinGeneration is null || c.Generation >= MinGeneration)
               && (MaxGeneration is null || c.Generation <= MaxGeneration)
               && (Statuses is null || Statuses.Contains(c.Whereabouts.Status))
               && (Sexes is null || Sexes.Contains(c.Record.Sex))
               && (Classes is null || Classes.Contains(c.Record.Collar));
    }
}

/// <summary>A labelled count or value for a chart or a table.</summary>
public sealed record DataPoint(string Label, double Value, string? Detail = null);

/// <summary>A statistic that the save cannot provide, with the reason. Never replaced by an invented number.</summary>
public sealed record UnavailableStatistic(string Name, string Reason);

public sealed record ColonyOverview(
    int Total,
    int InHouse,
    int OnAdventure,
    int Dead,
    int Departed,
    int UnknownWhereabouts,
    int Generations,
    int Litters,
    double? AverageLitterSize,
    double? AverageAgeDays,
    IReadOnlyDictionary<StatKind, double> AverageBaseStats,
    double? AverageTotalBaseStats)
{
    public int Living => InHouse + OnAdventure;
}

/// <summary>Pedigree-based diversity of the living cats (Lacy 1989).</summary>
/// <param name="Founders">Founders that contribute genes to living cats.</param>
/// <param name="EffectiveFounders">1 / Σ pᵢ² over founder contributions pᵢ; equals the founder count when all contribute equally.</param>
/// <param name="GeneDiversity">1 − mean kinship over all ordered pairs of living cats, self pairs included.</param>
/// <param name="UnknownAncestryShare">Share of the living cats' genes that trace to an unrecorded parent.</param>
public sealed record DiversityIndicators(int LivingCats, int Founders, double? EffectiveFounders, double? GeneDiversity, double UnknownAncestryShare);

public sealed record ColonyStatisticsResult(
    StatisticsFilter Filter,
    int CatsCovered,
    ColonyOverview Overview,
    IReadOnlyList<DataPoint> ByStatus,
    IReadOnlyList<DataPoint> BySex,
    IReadOnlyList<DataPoint> ByClass,
    IReadOnlyList<DataPoint> ByGeneration,
    IReadOnlyDictionary<StatKind, IReadOnlyList<DataPoint>> StatHistograms,
    IReadOnlyList<DataPoint> TotalBaseStatHistogram,
    IReadOnlyList<DataPoint> AverageTotalByGeneration,
    IReadOnlyList<DataPoint> MutationFrequency,
    IReadOnlyList<DataPoint> MutationsPerCat,
    IReadOnlyList<DataPoint> MutationsByGeneration,
    int UniqueMutations,
    int RareMutations,
    double? AverageInbreeding,
    double? HighestInbreeding,
    string? MostInbredCat,
    IReadOnlyList<DataPoint> InbreedingCategories,
    IReadOnlyList<DataPoint> InbreedingHistogram,
    int CatsWithDisorders,
    IReadOnlyList<DataPoint> DisorderFrequency,
    DiversityIndicators? Diversity,
    IReadOnlyList<DataPoint> DeathsByCause,
    IReadOnlyList<DataPoint> DeathsByClass,
    double? DeathRate,
    double? AverageLifespanDays,
    int LifespanSample,
    IReadOnlyList<DataPoint> BirthsPerDay,
    IReadOnlyList<DataPoint> MostProlific,
    IReadOnlyList<DataPoint> LargestBloodlines,
    int CatsWithClearedZones,
    IReadOnlyList<UnavailableStatistic> Unavailable);

/// <summary>
/// Colony statistics computed from the save only. Inbreeding uses the game's stored coefficient (VERIFIED against
/// our own calculation in Phase 4). Values the save cannot support are listed in <see cref="ColonyStatisticsResult.Unavailable"/>.
/// </summary>
public static class ColonyStatistics
{
    /// <summary>Counts, averages, distributions and genetic diversity of the cats in the filter (BREEDING_FORMULAS.md §18). Data the save does not hold is reported as unavailable.</summary>
    public static ColonyStatisticsResult Compute(ColonyModel colony, KinshipCalculator? kinship, StatisticsFilter? filter = null)
    {
        ArgumentNullException.ThrowIfNull(colony);
        filter ??= StatisticsFilter.All;
        var cats = colony.Cats.Values.Where(filter.Matches).OrderBy(c => c.Id).ToList();
        var day = colony.Snapshot.CurrentDay;

        // ---- Overview ----------------------------------------------------------------------------------------------
        int Count(CatStatus s) => cats.Count(c => c.Whereabouts.Status == s);
        var living = cats.Where(IsLiving).ToList();
        var litters = cats.Where(c => colony.Graph.ParentPair(c.Id) is { A: not null, B: not null })
            .GroupBy(c => (Pair: Pair(colony.Graph.ParentPair(c.Id)), c.Record.Birthday)).ToList();
        var gens = cats.Where(c => c.Generation is not null).Select(c => c.Generation!.Value).Distinct().Count();
        var stats = Enum.GetValues<StatKind>();
        var overview = new ColonyOverview(cats.Count, Count(CatStatus.InHouse), Count(CatStatus.OnAdventure), Count(CatStatus.Dead),
            Count(CatStatus.Departed), Count(CatStatus.Unknown), gens, litters.Count,
            litters.Count == 0 ? null : litters.Average(l => (double)l.Count()),
            living.Count == 0 || day is null ? null : living.Average(c => (double)(day.Value - c.Record.Birthday)),
            cats.Count == 0 ? new Dictionary<StatKind, double>() : stats.ToDictionary(k => k, k => cats.Average(c => (double)c.Record.Stats.Heritable[k])),
            cats.Count == 0 ? null : cats.Average(c => (double)c.Record.Stats.Heritable.Total));

        // ---- Distributions -----------------------------------------------------------------------------------------
        var byStatus = Group(cats, c => StatusLabel(c.Whereabouts.Status));
        var bySex = Group(cats, c => c.Record.Sex.ToString());
        var byClass = Group(cats, c => colony.Catalog.ClassName(c.Record.Collar) ?? c.Record.Collar).OrderByDescending(p => p.Value).ToList();
        var byGeneration = cats.GroupBy(c => c.Generation).OrderBy(g => g.Key ?? int.MaxValue)
            .Select(g => new DataPoint(g.Key is { } n ? $"Gen {n}" : "Unknown", g.Count())).ToList();

        var statHist = stats.ToDictionary(k => k, k => (IReadOnlyList<DataPoint>)Histogram(cats.Select(c => c.Record.Stats.Heritable[k])));
        var totalHist = Histogram(cats.Select(c => c.Record.Stats.Heritable.Total));
        var avgByGen = cats.Where(c => c.Generation is not null).GroupBy(c => c.Generation!.Value).OrderBy(g => g.Key)
            .Select(g => new DataPoint($"Gen {g.Key}", g.Average(c => (double)c.Record.Stats.Heritable.Total), $"{g.Count()} cats")).ToList();

        // ---- Mutations --------------------------------------------------------------------------------------------
        var mutationCounts = cats.SelectMany(c => c.Mutations.Where(m => m.IsBirthDefect != true).Select(m => (Cat: c.Id, m.Group, m.Index, Label: m.Info?.Label)))
            .GroupBy(m => (m.Group, m.Index))
            .Select(g => (g.Key, Label: g.First().Label ?? $"{g.Key.Group} #{g.Key.Index}", Cats: g.Select(x => x.Cat).Distinct().Count()))
            .OrderByDescending(x => x.Cats).ThenBy(x => x.Label, StringComparer.Ordinal).ToList();
        var mutationFrequency = mutationCounts.Select(m => new DataPoint($"{m.Label} ({m.Key.Group})", m.Cats)).ToList();
        var perCat = Histogram(cats.Select(c => c.Mutations.Count(m => m.IsBirthDefect != true)));
        var byGenMut = cats.Where(c => c.Generation is not null).GroupBy(c => c.Generation!.Value).OrderBy(g => g.Key)
            .Select(g => new DataPoint($"Gen {g.Key}", g.Average(c => (double)c.Mutations.Count(m => m.IsBirthDefect != true)), $"{g.Count()} cats")).ToList();

        // ---- Inbreeding --------------------------------------------------------------------------------------------
        var coi = cats.Where(c => c.ParentageKnown).ToList();
        var most = coi.MaxBy(c => c.CoefficientOfInbreeding);
        var categories = Enum.GetValues<InbreedingRisk>()
            .Select(r => new DataPoint(InbreedingRiskScale.Label(r), coi.Count(c => InbreedingRiskScale.Of(c.CoefficientOfInbreeding) == r))).ToList();
        var coiHist = Enumerable.Range(0, 10).Select(i =>
        {
            double lo = i * 0.05, hi = (i + 1) * 0.05;
            var n = coi.Count(c => i == 9 ? c.CoefficientOfInbreeding >= lo : c.CoefficientOfInbreeding >= lo && c.CoefficientOfInbreeding < hi);
            return new DataPoint(i == 9 ? "≥45 %" : $"{lo * 100:0}–{hi * 100:0} %", n);
        }).ToList();

        // ---- Disorders ---------------------------------------------------------------------------------------------
        var disorderFrequency = cats.SelectMany(c => c.Disorders.Select(d => (c.Id, Name: colony.Catalog.Passive(d.Id)?.Name ?? d.Id)))
            .GroupBy(x => x.Name).Select(g => new DataPoint(g.Key, g.Select(x => x.Id).Distinct().Count()))
            .OrderByDescending(p => p.Value).ThenBy(p => p.Label, StringComparer.Ordinal).ToList();

        // ---- History -----------------------------------------------------------------------------------------------
        var dead = cats.Where(c => c.Whereabouts.Status == CatStatus.Dead).ToList();
        var deathsByCause = Group(dead, c => c.Whereabouts.DeathCause switch
        {
            DeathCause.OldAge => "Old age",
            DeathCause.Battle => "Battle",
            _ => "Not recorded",
        });
        var deathsByClass = Group(dead, c => colony.Catalog.ClassName(c.Record.Collar) ?? c.Record.Collar).OrderByDescending(p => p.Value).ToList();
        var lifespans = dead.Where(c => c.Record.DeathdayHouse is not null).Select(c => (double)(c.Record.DeathdayHouse!.Value - c.Record.Birthday)).ToList();
        var born = cats.Where(c => c.Record.Birthday >= 0).GroupBy(c => c.Record.Birthday).ToDictionary(g => g.Key, g => g.Count());

        // Days without births count too, or the days would not be evenly spaced in the chart.
        var births = new List<DataPoint>();
        for (var d = born.Count == 0 ? 0 : born.Keys.Min(); born.Count > 0 && d <= born.Keys.Max(); d++)
        {
            births.Add(new DataPoint($"Day {d}", born.GetValueOrDefault(d)));
        }

        var prolific = cats.Where(c => c.Children.Count > 0).OrderByDescending(c => c.Children.Count).ThenBy(c => c.Name, StringComparer.Ordinal).Take(10)
            .Select(c => new DataPoint(c.Name, c.Children.Count, $"#{c.Id}")).ToList();
        var bloodlines = colony.Cats.Values.Where(c => colony.Graph.IsFounder(c.Id))
            .Select(f => (f, Living: colony.Graph.DescendantsOf(f.Id).Count(d => colony.Cats.TryGetValue(d, out var o) && IsLiving(o) && filter.Matches(o))))
            .Where(x => x.Living > 0).OrderByDescending(x => x.Living).ThenBy(x => x.f.Name, StringComparer.Ordinal).Take(10)
            .Select(x => new DataPoint(x.f.Name, x.Living, $"#{x.f.Id}: living descendants")).ToList();

        var unavailable = new List<UnavailableStatistic>
        {
            new("Expedition participation and survival per expedition", "The save keeps only the current party and each cat's cleared zones, not a log of past expeditions."),
            new("Causes of death other than old age and battle", "The save has flags for those two causes only; event deaths are recorded as dead without a cause."),
            new("Lifespan of cats that died outside the house", "The death day is written only for deaths in the house."),
            new("Litter size", "The save has no litter id; a litter is taken as kittens of the same two parents born on the same day."),
        };

        return new ColonyStatisticsResult(filter, cats.Count, overview, byStatus, bySex, byClass, byGeneration, statHist, totalHist, avgByGen,
            mutationFrequency, perCat, byGenMut, mutationCounts.Count, mutationCounts.Count(m => m.Cats == 1),
            coi.Count == 0 ? null : coi.Average(c => c.CoefficientOfInbreeding), most?.CoefficientOfInbreeding, most?.Name,
            categories, coiHist, cats.Count(c => c.Disorders.Count > 0), disorderFrequency,
            kinship is null ? null : Diversity(colony, kinship, living),
            deathsByCause, deathsByClass, cats.Count == 0 ? null : (double)dead.Count / cats.Count,
            lifespans.Count == 0 ? null : lifespans.Average(), lifespans.Count, births, prolific, bloodlines,
            cats.Count(c => c.Record.Progress.ClearedZonesBits != 0), unavailable);
    }

    /// <summary>True for a cat in the house or on an adventure.</summary>
    public static bool IsLiving(CatOverview c)
    {
        ArgumentNullException.ThrowIfNull(c);
        return c.Whereabouts.Status is CatStatus.InHouse or CatStatus.OnAdventure;
    }

    /// <summary>Founder genome contributions and mean kinship of the living cats.</summary>
    public static DiversityIndicators Diversity(ColonyModel colony, KinshipCalculator kinship, IReadOnlyList<CatOverview> living)
    {
        ArgumentNullException.ThrowIfNull(colony);
        ArgumentNullException.ThrowIfNull(kinship);
        ArgumentNullException.ThrowIfNull(living);
        var memo = new Dictionary<CatId, Dictionary<CatId, double>>();
        var unknown = new CatId(long.MinValue);

        Dictionary<CatId, double> Contribution(CatId id, int depth)
        {
            if (memo.TryGetValue(id, out var m))
            {
                return m;
            }

            var r = new Dictionary<CatId, double>();
            var (a, b) = colony.Graph.ParentPair(id);
            if (depth > 200 || !colony.Graph.HasPedigree(id))
            {
                r[unknown] = 1; // parentage not recorded
            }
            else if (a is null && b is null)
            {
                r[id] = 1; // founder
            }
            else
            {
                foreach (var p in new[] { a, b })
                {
                    var part = p is { } pid ? Contribution(pid, depth + 1) : new Dictionary<CatId, double> { [unknown] = 1 };
                    foreach (var (k, v) in part)
                    {
                        r[k] = r.GetValueOrDefault(k) + v / 2;
                    }
                }
            }

            memo[id] = r;
            return r;
        }

        if (living.Count == 0)
        {
            return new DiversityIndicators(0, 0, null, null, 0);
        }

        var total = new Dictionary<CatId, double>();
        foreach (var c in living)
        {
            foreach (var (k, v) in Contribution(c.Id, 0))
            {
                total[k] = total.GetValueOrDefault(k) + v / living.Count;
            }
        }

        var unknownShare = total.GetValueOrDefault(unknown);
        var founders = total.Where(kv => kv.Key != unknown && kv.Value > 0).ToList();
        var known = founders.Sum(kv => kv.Value);
        double? fe = known > 0 ? 1 / founders.Sum(kv => Math.Pow(kv.Value / known, 2)) : null;

        double sum = 0;
        foreach (var x in living)
        {
            foreach (var y in living)
            {
                sum += kinship.Kinship(x.Id, y.Id);
            }
        }

        return new DiversityIndicators(living.Count, founders.Count, fe, 1 - sum / ((double)living.Count * living.Count), unknownShare);
    }

    private static (CatId, CatId) Pair((CatId? A, CatId? B) p) =>
        p.A!.Value.Value <= p.B!.Value.Value ? (p.A.Value, p.B.Value) : (p.B.Value, p.A.Value);

    private static List<DataPoint> Group(IEnumerable<CatOverview> cats, Func<CatOverview, string> key) =>
        cats.GroupBy(key).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => new DataPoint(g.Key, g.Count())).ToList();

    /// <summary>One bar per integer value from the smallest to the largest, empty values included.</summary>
    public static List<DataPoint> Histogram(IEnumerable<int> values)
    {
        var list = values.ToList();
        if (list.Count == 0)
        {
            return [];
        }

        var counts = list.GroupBy(v => v).ToDictionary(g => g.Key, g => g.Count());
        return Enumerable.Range(list.Min(), list.Max() - list.Min() + 1)
            .Select(v => new DataPoint(v.ToString(System.Globalization.CultureInfo.InvariantCulture), counts.GetValueOrDefault(v))).ToList();
    }

    /// <summary>Display text of a status.</summary>
    public static string StatusLabel(CatStatus s) => s switch
    {
        CatStatus.InHouse => "In house",
        CatStatus.OnAdventure => "On adventure",
        CatStatus.Dead => "Dead",
        CatStatus.Departed => "Departed",
        _ => "Unknown",
    };
}
