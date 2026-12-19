using System.Collections.Concurrent;
using System.Globalization;
using CatManager.Breeding.Genetics;
using CatManager.Breeding.Inheritance;
using CatManager.Breeding.Rooms;
using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CatManager.Core.Models;

namespace CatManager.Analytics;

public enum ObjectiveKind
{
    /// <summary>Expected value of one base stat of the kitten.</summary>
    ExpectedStat,

    /// <summary>Expected sum of the seven base stats.</summary>
    ExpectedTotal,

    /// <summary>Expected stats weighted by a role profile's stat weights (for class-oriented bloodlines).</summary>
    RoleFit,

    /// <summary>Kitten's coefficient of inbreeding; lower is better.</summary>
    LowInbreeding,

    /// <summary>Chance of at least one disorder; lower is better.</summary>
    LowDisorderRisk,

    /// <summary>Expected number of part groups with a birth defect; lower is better.</summary>
    LowBirthDefects,

    /// <summary>Expected number of part groups with a mutation.</summary>
    ManyMutations,

    /// <summary>Chance that the kitten carries one specific mutation.</summary>
    KeepMutation,

    /// <summary>Chance that the kitten inherits one specific passive.</summary>
    InheritPassive,

    /// <summary>Chance that the kitten inherits one specific active ability.</summary>
    InheritActive,

    /// <summary>Chance of a kitten suitable for a class (see <see cref="ClassTarget"/>).</summary>
    ClassSuitable,
}

/// <summary>One thing to optimise and how much it counts.</summary>
/// <param name="Target">Stat name, trait id, or "Table:Index" of a mutation, depending on <paramref name="Kind"/>.</param>
public sealed record PairObjective(ObjectiveKind Kind, double Weight, string? Target = null, string? TargetName = null, RoleProfile? Role = null, ClassTarget? Class = null)
{
    public bool LowerIsBetter => Kind is ObjectiveKind.LowInbreeding or ObjectiveKind.LowDisorderRisk or ObjectiveKind.LowBirthDefects;

    public string Title => Kind switch
    {
        ObjectiveKind.ExpectedStat => $"Expected {TargetName ?? Target}",
        ObjectiveKind.ExpectedTotal => "Expected total base stats",
        ObjectiveKind.RoleFit => $"{Role?.Name ?? "Role"} stats",
        ObjectiveKind.LowInbreeding => "Low inbreeding",
        ObjectiveKind.LowDisorderRisk => "Low disorder risk",
        ObjectiveKind.LowBirthDefects => "Few birth defects",
        ObjectiveKind.ManyMutations => "Many mutations",
        ObjectiveKind.KeepMutation => $"Keep mutation {TargetName ?? Target}",
        ObjectiveKind.InheritPassive => $"Passive {TargetName ?? Target}",
        ObjectiveKind.InheritActive => $"Ability {TargetName ?? Target}",
        ObjectiveKind.ClassSuitable => $"Suitable {Class?.Profile.Class.Name ?? "class"} kitten",
        _ => Kind.ToString(),
    };

    public bool IsPercentage => Kind is ObjectiveKind.LowInbreeding or ObjectiveKind.LowDisorderRisk or ObjectiveKind.KeepMutation
        or ObjectiveKind.InheritPassive or ObjectiveKind.InheritActive or ObjectiveKind.ClassSuitable;
}

/// <summary>Which pairs are ranked and in which conditions.</summary>
/// <param name="UseSharedRoom">Use the Stimulation of the room both cats are in, when they share one.</param>
/// <param name="FallbackStimulation">Stimulation for pairs that do not share a room; null skips those pairs (no default is assumed).</param>
/// <param name="LivingOnly">Only cats in the house or on an adventure.</param>
/// <param name="CompatibleSexOnly">Skip pairs of the same sex (the game does not breed them; Neutral cats pair with anyone).</param>
public sealed record PairRankingOptions(bool UseSharedRoom = true, int? FallbackStimulation = null, bool LivingOnly = true, bool CompatibleSexOnly = true, int Keep = 200);

/// <summary>One objective's contribution to a pair's score.</summary>
/// <param name="Raw">The objective's value for the pair (e.g. 0.12 for 12 % inbreeding).</param>
/// <param name="Normalised">0–1 relative to the best and worst pair ranked.</param>
public sealed record ObjectiveResult(PairObjective Objective, double Raw, double Normalised)
{
    public string RawText => Objective.IsPercentage
        ? (Raw * 100).ToString("0.0", CultureInfo.InvariantCulture) + " %"
        : Raw.ToString("0.00", CultureInfo.InvariantCulture);
}

public sealed record RankedPair(
    CatOverview A,
    CatOverview B,
    int Stimulation,
    string StimulationSource,
    double Score,
    IReadOnlyList<ObjectiveResult> Results,
    BreedingPrediction Prediction)
{
    /// <summary>One line per weighted objective: raw value, scaled value and weight.</summary>
    public string Explain() => string.Join("; ", Results.Where(r => r.Objective.Weight > 0)
        .Select(r => $"{r.Objective.Title}: {r.RawText} ({r.Normalised * 100:0} % of the best–worst range, weight {r.Objective.Weight:0.#})"));
}

public sealed record PairRankingResult(IReadOnlyList<RankedPair> Pairs, int Evaluated, int SkippedNoStimulation, int SkippedSameSex, bool Cancelled);

/// <summary>
/// Ranks breeding pairs. Every candidate pair is run through <see cref="InheritanceCalculator"/>; each objective's
/// value is scaled 0–1 between the worst and best pair in this run (inverted where lower is better), and the score is
/// the weighted mean of those, 0–100. A score therefore compares pairs within one run under the chosen weights; it
/// is not an objective "best pair" (spec §8).
/// </summary>
public static class PairRanker
{
    /// <summary>Scales a raw value to 0–1 between the worst and best pair of a run. When all pairs are equal on the
    /// objective none is worse, so each gets 1.</summary>
    public static double Normalise(double raw, double lo, double hi, bool lowerIsBetter)
    {
        if (hi == lo)
        {
            return 1;
        }

        var n = (raw - lo) / (hi - lo);
        return lowerIsBetter ? 1 - n : n;
    }

    /// <summary>Predicts every eligible pair and orders them by the weighted, normalised objectives (BREEDING_FORMULAS.md §20). Pairs without a known Stimulation are skipped and counted, never given a default.</summary>
    public static PairRankingResult Rank(ColonyModel colony, KinshipCalculator kinship, HouseRooms? rooms, IReadOnlyList<PairObjective> objectives,
        PairRankingOptions options, IProgress<double>? progress = null, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(colony);
        ArgumentNullException.ThrowIfNull(kinship);
        ArgumentNullException.ThrowIfNull(objectives);
        ArgumentNullException.ThrowIfNull(options);

        var cats = colony.Cats.Values.Where(c => !options.LivingOnly || ColonyStatistics.IsLiving(c)).OrderBy(c => c.Id).ToList();
        var genetics = cats.ToDictionary(c => c.Id, c => ParentGenetics.From(c.Record, colony.Catalog));
        var pool = ParentGenetics.InbreedingDisorderPool(colony.Catalog);
        var candidates = new List<(CatOverview A, CatOverview B)>();
        int sameSex = 0, noStim = 0;
        for (var i = 0; i < cats.Count; i++)
        {
            for (var j = i + 1; j < cats.Count; j++)
            {
                var (a, b) = (cats[i], cats[j]);
                if (options.CompatibleSexOnly && a.Record.Sex == b.Record.Sex && a.Record.Sex != Sex.Neutral)
                {
                    sameSex++;
                    continue;
                }

                // Put the female (or the first) cat first, as the planner does.
                candidates.Add(a.Record.Sex == Sex.Male && b.Record.Sex != Sex.Male ? (b, a) : (a, b));
            }
        }

        var evaluated = new ConcurrentBag<(CatOverview A, CatOverview B, int S, string Source, BreedingPrediction P, double[] Raw)>();
        long done = 0;
        var cancelled = false;
        try
        {
            Parallel.ForEach(candidates, new ParallelOptions { CancellationToken = cancellation }, pair =>
            {
                var (a, b) = pair;
                var ra = rooms?.RoomOf(a.Id);
                int s;
                string source;
                if (options.UseSharedRoom && ra is not null && ra == rooms!.RoomOf(b.Id))
                {
                    (s, source) = (ra.Stimulation, ra.DisplayName);
                }
                else if (options.FallbackStimulation is { } f)
                {
                    (s, source) = (f, "entered");
                }
                else
                {
                    Interlocked.Increment(ref noStim);
                    return;
                }

                var p = InheritanceCalculator.Predict(genetics[a.Id], genetics[b.Id], new BreedingConditions(s, kinship.Kinship(a.Id, b.Id), pool));
                evaluated.Add((a, b, s, source, p, objectives.Select(o => Raw(o, p)).ToArray()));
                var n = Interlocked.Increment(ref done);
                if ((n & 63) == 0)
                {
                    progress?.Report((double)n / candidates.Count);
                }
            });
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
        }

        var list = evaluated.ToList();
        var lo = new double[objectives.Count];
        var hi = new double[objectives.Count];
        for (var k = 0; k < objectives.Count; k++)
        {
            lo[k] = list.Count == 0 ? 0 : list.Min(e => e.Raw[k]);
            hi[k] = list.Count == 0 ? 0 : list.Max(e => e.Raw[k]);
        }

        var weightSum = objectives.Sum(o => Math.Max(0, o.Weight));
        var ranked = list.Select(e =>
        {
            var results = objectives.Select((o, k) =>
            {
                return new ObjectiveResult(o, e.Raw[k], Normalise(e.Raw[k], lo[k], hi[k], o.LowerIsBetter));
            }).ToList();
            var score = weightSum <= 0 ? 0 : 100 * results.Sum(r => Math.Max(0, r.Objective.Weight) * r.Normalised) / weightSum;
            return new RankedPair(e.A, e.B, e.S, e.Source, score, results, e.P);
        })
        .OrderByDescending(r => r.Score).ThenBy(r => r.A.Id).ThenBy(r => r.B.Id).Take(options.Keep).ToList();

        progress?.Report(1);
        return new PairRankingResult(ranked, list.Count, noStim, sameSex, cancelled);
    }

    /// <summary>The objective's raw value for one prediction.</summary>
    public static double Raw(PairObjective o, BreedingPrediction p)
    {
        ArgumentNullException.ThrowIfNull(o);
        ArgumentNullException.ThrowIfNull(p);
        return o.Kind switch
        {
            ObjectiveKind.ExpectedStat => p.Stats.Single(s => s.Stat.ToString() == o.Target).Expected,
            ObjectiveKind.ExpectedTotal => p.ExpectedTotal,
            ObjectiveKind.RoleFit => RoleFit(o.Role!, p),
            ObjectiveKind.LowInbreeding => p.Conditions.Inbreeding,
            ObjectiveKind.LowDisorderRisk => p.AnyDisorderChance,
            ObjectiveKind.LowBirthDefects => p.Parts.Sum(x => x.DefectChance),
            ObjectiveKind.ManyMutations => p.ExpectedMutatedGroups,
            ObjectiveKind.KeepMutation => MutationChance(p, o.Target!),
            ObjectiveKind.InheritPassive => p.Passives.FirstOrDefault(t => t.Id == o.Target)?.Chance ?? 0,
            ObjectiveKind.InheritActive => p.Actives.FirstOrDefault(t => t.Id == o.Target)?.Chance ?? 0,
            ObjectiveKind.ClassSuitable => o.Class?.Chance(p) ?? 0,
            _ => 0,
        };
    }

    /// <summary>Expected stats weighted by the role's stat weights, on the stat scale.</summary>
    public static double RoleFit(RoleProfile role, BreedingPrediction p)
    {
        ArgumentNullException.ThrowIfNull(role);
        ArgumentNullException.ThrowIfNull(p);
        var w = role.StatWeights.Values.Sum();
        return w <= 0 ? 0 : p.Stats.Sum(s => role.StatWeights.GetValueOrDefault(s.Stat) * s.Expected) / w;
    }

    /// <summary>
    /// Chance that a mutation ("Table:Index") is on the kitten in at least one part group. Legs and arms share the legs
    /// table, so a legs mutation can appear twice; the groups are combined as independent (ESTIMATED: the reroll and
    /// birth-defect steps link them slightly).
    /// </summary>
    public static double MutationChance(BreedingPrediction p, string key)
    {
        ArgumentNullException.ThrowIfNull(p);
        return 1 - p.Parts.Aggregate(1.0, (acc, part) => acc * (1 - part.Outcomes.Where(o => o.Key == key).Sum(o => o.Chance)));
    }

    /// <summary>The mutations (not defects) the cats carry, as objective targets: key "Table:Index" and a label.</summary>
    public static IReadOnlyList<(string Key, string Label)> MutationTargets(IEnumerable<CatOverview> cats)
    {
        ArgumentNullException.ThrowIfNull(cats);
        return cats.SelectMany(c => c.Mutations).Where(m => m.IsBirthDefect != true)
            .Select(m => (Key: $"{m.Group}:{m.Index}", Label: $"{m.Info?.Label ?? "#" + m.Index.ToString(CultureInfo.InvariantCulture)} ({m.Group})"))
            .DistinctBy(x => x.Key).OrderBy(x => x.Label, StringComparer.Ordinal).ToList();
    }
}
