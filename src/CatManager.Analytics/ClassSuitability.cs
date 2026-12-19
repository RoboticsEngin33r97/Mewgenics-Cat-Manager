using System.Globalization;
using CatManager.Breeding.Genetics;
using CatManager.Breeding.Inheritance;
using CatManager.Breeding.Rooms;
using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CatManager.Core.Models;

namespace CatManager.Analytics;

/// <summary>
/// How much each stat counts for a collar class. The starting weights come from the game's class data: a stat counts
/// its collar bonus (positive <c>stat_mods</c> only) plus 1 when the class offers it on level-up (<c>levelup_stats</c>).
/// The data says which stats a class is built around; how much each stat is worth in combat is not in the data, so the
/// weights are an estimate and can be changed.
/// </summary>
public sealed record ClassProfile(ClassInfo Class, IReadOnlyDictionary<StatKind, double> Weights)
{
    public double TotalWeight => Weights.Values.Where(w => w > 0).Sum();

    /// <summary>Profile with the starting weights read from the game's class data (BREEDING_FORMULAS.md §21).</summary>
    public static ClassProfile FromGameData(ClassInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        return new ClassProfile(info, Enum.GetValues<StatKind>().ToDictionary(k => k, k => StartingWeight(info, k)));
    }

    /// <summary>Starting weight of a stat for a class: the collar's positive stat bonus plus 1 when the class can raise the stat on level-up (ESTIMATED use of game data).</summary>
    public static double StartingWeight(ClassInfo info, StatKind k)
    {
        ArgumentNullException.ThrowIfNull(info);
        return Math.Max(0, info.StatModifiers.GetValueOrDefault(k)) + (info.LevelUpStats.Contains(k) ? 1 : 0);
    }

    /// <summary>Weighted mean of the stats, in stat units; 0 when no stat has a weight.</summary>
    public double Score(Func<StatKind, double> stat)
    {
        ArgumentNullException.ThrowIfNull(stat);
        var total = TotalWeight;
        return total <= 0 ? 0 : Weights.Where(w => w.Value > 0).Sum(w => w.Value * stat(w.Key)) / total;
    }

    /// <summary>Where each starting weight comes from, e.g. "CON 5 (collar +4, level-up)".</summary>
    public string DescribeSource() => string.Join(", ", Enum.GetValues<StatKind>()
        .Select(k => (k, w: StartingWeight(Class, k), mod: Class.StatModifiers.GetValueOrDefault(k), up: Class.LevelUpStats.Contains(k)))
        .Where(x => x.w > 0)
        .OrderByDescending(x => x.w)
        .Select(x => $"{Abbreviation(x.k)} {x.w:0.#} (" + string.Join(", ", new[]
        {
            x.mod > 0 ? $"collar +{x.mod}" : null,
            x.up ? "level-up" : null,
        }.OfType<string>()) + ")"));

    /// <summary>Three-letter abbreviation of a stat, as in the game.</summary>
    public static string Abbreviation(StatKind k) => k switch
    {
        StatKind.Strength => "STR",
        StatKind.Dexterity => "DEX",
        StatKind.Constitution => "CON",
        StatKind.Intelligence => "INT",
        StatKind.Speed => "SPD",
        StatKind.Charisma => "CHA",
        StatKind.Luck => "LCK",
        _ => k.ToString(),
    };
}

/// <summary>A cat's fit for a class.</summary>
/// <param name="Score">Class score with the cat's stats including its mutations' stat changes (what the cat has).</param>
/// <param name="BaseScore">Class score with base stats only (what a kitten can inherit).</param>
public sealed record ClassCandidate(CatOverview Cat, double Score, double BaseScore, IReadOnlyDictionary<StatKind, (int Base, int Effective)> Stats)
{
    /// <summary>One line per stat: the cat's value, its weight and its contribution to the class score.</summary>
    public string Explain(ClassProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return string.Join(", ", profile.Weights.Where(w => w.Value > 0).OrderByDescending(w => w.Value).Select(w =>
        {
            var (b, e) = Stats[w.Key];
            return string.Create(CultureInfo.InvariantCulture, $"{ClassProfile.Abbreviation(w.Key)} {e}{(e != b ? $" (base {b})" : "")} × {w.Value:0.#}");
        })) + string.Create(CultureInfo.InvariantCulture, $" → {Score:0.00}");
    }
}

/// <summary>What a pair's kitten looks like for a class.</summary>
/// <param name="Expected">Expected class score of the kitten's base stats.</param>
/// <param name="ChanceAtLeast">Chance that the kitten's class score reaches the threshold.</param>
/// <param name="ChanceSuitable">The chance the pair is ranked by: <see cref="ChanceAtLeast"/>, times the chance of no disorder when that is required.</param>
public sealed record KittenClassOutlook(double Expected, double Min, double Max, double ChanceAtLeast, double ChanceSuitable, double DisorderChance);

/// <summary>A suitable kitten: class score of its inherited base stats at least <paramref name="Threshold"/>, optionally without disorders.</summary>
public sealed record ClassTarget(ClassProfile Profile, double Threshold, bool RequireNoDisorder)
{
    private const double Tolerance = 1e-9;

    /// <summary>
    /// Exact distribution of the kitten's class score. Each base stat comes from one parent independently (§7), so the
    /// weighted mean takes at most 2⁷ values; equal values are merged.
    /// </summary>
    public IReadOnlyList<(double Value, double Chance)> Distribution(BreedingPrediction prediction)
    {
        ArgumentNullException.ThrowIfNull(prediction);
        var total = Profile.TotalWeight;
        var dist = new List<(double Value, double Chance)> { (0, 1) };
        if (total <= 0)
        {
            return dist;
        }

        foreach (var s in prediction.Stats)
        {
            var w = Profile.Weights.GetValueOrDefault(s.Stat);
            if (w <= 0)
            {
                continue;
            }

            var outcomes = s.FromA == s.FromB
                ? [(Value: (double)s.FromA, Chance: 1.0)]
                : new[] { (Value: (double)s.FromA, Chance: s.ChanceFromA), (Value: (double)s.FromB, Chance: s.ChanceFromB) };
            dist = [.. dist.SelectMany(d => outcomes.Select(o => (d.Value + w * o.Value / total, d.Chance * o.Chance)))
                .Where(d => d.Item2 > 0)
                .GroupBy(d => Math.Round(d.Item1, 9))
                .Select(g => (g.First().Item1, g.Sum(x => x.Item2)))];
        }

        return [.. dist.OrderBy(d => d.Value)];
    }

    /// <summary>Distribution of the kitten's class score and the chance that it reaches the threshold (and, if required, has no disorder; disorders are independent of stats, §10).</summary>
    public KittenClassOutlook Outlook(BreedingPrediction prediction)
    {
        var dist = Distribution(prediction);
        var atLeast = dist.Where(d => d.Value >= Threshold - Tolerance).Sum(d => d.Chance);
        // Disorders are decided by their own rolls, independently of the stats (§10), so the chances multiply.
        var suitable = RequireNoDisorder ? atLeast * (1 - prediction.AnyDisorderChance) : atLeast;
        return new KittenClassOutlook(dist.Sum(d => d.Value * d.Chance), dist[0].Value, dist[^1].Value, atLeast, suitable, prediction.AnyDisorderChance);
    }

    /// <summary>Chance that a kitten of the predicted pair is suitable (see <see cref="Outlook"/>).</summary>
    public double Chance(BreedingPrediction prediction) => Outlook(prediction).ChanceSuitable;
}

public sealed record ClassPair(RankedPair Pair, KittenClassOutlook Outlook);

/// <param name="Pairs">The best pairs, best first.</param>
public sealed record ClassPairResult(IReadOnlyList<ClassPair> Pairs, int Evaluated, int SkippedNoStimulation, int SkippedSameSex, bool Cancelled)
{
    /// <summary>The worst pairs, worst first; none of them is also among the best <see cref="Pairs"/>.</summary>
    public IReadOnlyList<ClassPair> Worst { get; init; } = [];
}

/// <summary>Whether a reason makes a pair better, worse, or depends on luck.</summary>
public enum ReasonKind
{
    Good,
    Mixed,
    Bad,
}

/// <summary>One reason a pair is good or bad for a class: a few words for a table (Brief), and a sentence that explains it.</summary>
/// <param name="Strength">
/// How much the reason weighs, from 0 to 1, to rank the strongest pros and cons. This weighting is this app's own
/// judgement (see <see cref="PairReasons"/>), not a game rule.
/// </param>
public sealed record PairReason(ReasonKind Kind, string Brief, string Text, double Strength = 0);

/// <summary>Finds the cats that fit a class best, and the pairs most likely to have a kitten that does.</summary>
/// <summary>How well one cat fits one class, and how it compares with the living cats that already wear that collar.</summary>
/// <param name="Holders">Living cats that have this class now.</param>
/// <param name="Beaten">How many of them have a lower class score than this cat.</param>
public sealed record ClassFit(ClassInfo Class, ClassProfile Profile, ClassCandidate Candidate, int Holders, int Beaten)
{
    /// <summary>Explanation of the candidate's score for this class.</summary>
    public string Explain() => Candidate.Explain(Profile);
}

public static class ClassAdvisor
{
    /// <summary>
    /// Whether a class can be chosen for the cat now: only a collarless cat in the house. A cat that already has a class,
    /// is on an adventure or is retired cannot take a new one. Every living cat can still breed, so all of them stay
    /// possible parents in <see cref="BestPairs"/>.
    /// </summary>
    public static bool CanTakeClass(CatOverview cat)
    {
        ArgumentNullException.ThrowIfNull(cat);
        return cat.Whereabouts.Status == CatStatus.InHouse
            && !cat.Record.Flags.HasFlag(CatStatusBits.Retired)
            && IsCollarless(cat.Record.Collar);
    }

    /// <summary>No class: the game stores "Colorless" (shown as Collarless); empty or "None" are treated the same.</summary>
    public static bool IsCollarless(string? collar) =>
        string.IsNullOrEmpty(collar) || collar.Equals("Colorless", StringComparison.OrdinalIgnoreCase) || collar.Equals("None", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Every class for one cat, best fit first, with the game-data weights of each class. The class score is a weighted
    /// mean of stats in every class, so the scores of different classes can be compared: the best class is the one whose
    /// main stats are this cat's strongest. "Colorless" (no class) is not a class to choose.
    /// </summary>
    public static IReadOnlyList<ClassFit> ClassesFor(CatOverview cat, IEnumerable<ClassInfo> classes, IEnumerable<CatOverview> colony)
    {
        ArgumentNullException.ThrowIfNull(cat);
        ArgumentNullException.ThrowIfNull(classes);
        ArgumentNullException.ThrowIfNull(colony);
        var living = colony.Where(c => c.Id != cat.Id && ColonyStatistics.IsLiving(c)).ToList();
        return [.. classes.Where(c => !IsCollarless(c.Id))
            .Select(c =>
            {
                var profile = ClassProfile.FromGameData(c);
                var me = RankCats([cat], profile)[0];
                var holders = RankCats(living.Where(o => string.Equals(o.Record.Collar, c.Id, StringComparison.OrdinalIgnoreCase)), profile);
                return new ClassFit(c, profile, me, holders.Count, holders.Count(h => h.Score < me.Score - 1e-9));
            })
            .Where(f => f.Profile.TotalWeight > 0)
            .OrderByDescending(f => f.Candidate.Score).ThenByDescending(f => f.Candidate.BaseScore).ThenBy(f => f.Class.Advanced).ThenBy(f => f.Class.Name, StringComparer.Ordinal)];
    }

    /// <summary>All given cats, best first by <see cref="ClassCandidate.Score"/> (ties: base score, then id).</summary>
    public static IReadOnlyList<ClassCandidate> RankCats(IEnumerable<CatOverview> cats, ClassProfile profile)
    {
        ArgumentNullException.ThrowIfNull(cats);
        ArgumentNullException.ThrowIfNull(profile);
        return [.. cats.Select(c =>
            {
                var stats = Enum.GetValues<StatKind>().ToDictionary(k => k, k => (c.Record.Stats.Heritable[k], CatEvaluator.EffectiveStat(c, k)));
                return new ClassCandidate(c, profile.Score(k => stats[k].Item2), profile.Score(k => stats[k].Item1), stats);
            })
            .OrderByDescending(c => c.Score).ThenByDescending(c => c.BaseScore).ThenBy(c => c.Cat.Id)];
    }

    /// <summary>
    /// Default threshold for a suitable kitten: the base-stat class score of the <paramref name="rank"/>-th best cat
    /// (by base score), i.e. a kitten that would enter the current top <paramref name="rank"/>. Null without cats.
    /// </summary>
    public static double? DefaultThreshold(IReadOnlyList<ClassCandidate> ranked, int rank = 3)
    {
        ArgumentNullException.ThrowIfNull(ranked);
        var byBase = ranked.Select(c => c.BaseScore).OrderDescending().ToList();
        return byBase.Count == 0 ? null : byBase[Math.Min(rank, byBase.Count) - 1];
    }

    /// <summary>
    /// Every eligible pair (same rules as <see cref="PairRanker"/>), ordered by the chance of a suitable kitten, then
    /// by the kitten's expected class score, then by lower inbreeding.
    /// </summary>
    public static ClassPairResult BestPairs(ColonyModel colony, KinshipCalculator kinship, HouseRooms? rooms, ClassTarget target,
        PairRankingOptions options, IProgress<double>? progress = null, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(options);
        var r = PairRanker.Rank(colony, kinship, rooms, [new PairObjective(ObjectiveKind.ClassSuitable, 1, Class: target)],
            options with { Keep = int.MaxValue }, progress, cancellation);
        var all = r.Pairs.Select(p => new ClassPair(p, target.Outlook(p.Prediction)))
            .OrderByDescending(p => p.Outlook.ChanceSuitable)
            .ThenByDescending(p => p.Outlook.Expected)
            .ThenBy(p => p.Pair.Prediction.Conditions.Inbreeding)
            .ThenBy(p => p.Pair.A.Id).ThenBy(p => p.Pair.B.Id)
            .ToList();
        var keep = Math.Max(0, options.Keep);
        var pairs = all.Take(keep).ToList();
        var worst = all.Skip(pairs.Count).Reverse().Take(keep).ToList();
        return new ClassPairResult(pairs, r.Evaluated, r.SkippedNoStimulation, r.SkippedSameSex, r.Cancelled) { Worst = worst };
    }
}
