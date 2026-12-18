using System.Globalization;
using CatManager.Breeding.Inheritance;
using CatManager.Core.Colony;
using CatManager.Core.Models;

namespace CatManager.Analytics;

/// <summary>
/// Explains, in words, why a pair is good or bad for a class. Every reason is read from the same prediction that the
/// chances come from: the outcome, each weighted stat, the Stimulation, disorders and inbreeding. The rules for what
/// counts as good or bad are this app's own reading of those numbers (a stat is "high" when it reaches the kitten
/// threshold), not game mechanics.
/// <para>
/// Each reason also gets a strength from 0 to 1, to show the strongest pros and cons first. That ranking is this
/// app's own judgement (ESTIMATED), not a game rule:
/// </para>
/// <list type="bullet">
/// <item>A stat weighs its share of the class weights: in full when it is sure (good or bad), 0.9 when both values
/// are high, and as a con by the chance of missing the high value when only one parent has it.</item>
/// <item>Stimulation: as a pro by how far the chance of the higher value is above 50 %, as a con by how far it is below
/// 100 %, halved.</item>
/// <item>Disorders: a low risk is a small pro (0.1). A risk is a con of the chance plus 0.1 when a kitten with a
/// disorder does not count as suitable, and of three quarters of the chance when it still does (at most 0.9). Like
/// a stat left to luck, it weighs about how likely it goes wrong.</item>
/// <item>Inbreeding: unrelated parents are a small pro (0.15), low inbreeding 0.1; more is a con of 0.3 plus the
/// coefficient (at most 0.9).</item>
/// </list>
/// </summary>
public static class PairReasons
{
    private const double Tolerance = 1e-9;

    /// <summary>The reasons for <paramref name="pair"/>: the outcome first, then stats by weight, Stimulation, disorders, inbreeding.</summary>
    public static IReadOnlyList<PairReason> Of(ClassPair pair, ClassTarget target)
    {
        ArgumentNullException.ThrowIfNull(pair);
        ArgumentNullException.ThrowIfNull(target);
        var p = pair.Pair.Prediction;
        var a = pair.Pair.A.Name;
        var b = pair.Pair.B.Name;
        var reasons = new List<PairReason> { Outcome(pair.Outlook, target) };
        var total = target.Profile.Weights.Values.Where(w => w > 0).Sum();

        foreach (var s in p.Stats.Where(s => target.Profile.Weights.GetValueOrDefault(s.Stat) > 0)
                     .OrderByDescending(s => target.Profile.Weights[s.Stat]).ThenBy(s => s.Stat))
        {
            reasons.Add(Stat(s, target.Threshold, target.Profile.Weights[s.Stat], total, a, b));
        }

        if (Stimulation(p) is { } stim)
        {
            reasons.Add(stim);
        }

        reasons.Add(Disorder(p, target.RequireNoDisorder));
        reasons.Add(Inbreeding(p.Conditions.Inbreeding));
        return reasons;
    }

    /// <summary>The strongest pros, strongest first: the good reasons, not counting the outcome (it has its own column).</summary>
    public static IReadOnlyList<PairReason> Pros(IReadOnlyList<PairReason> reasons, int count = 3) => Top(reasons, count, ReasonKind.Good);

    /// <summary>The strongest cons, strongest first: what holds the pair back or is left to luck, not counting the outcome.</summary>
    public static IReadOnlyList<PairReason> Cons(IReadOnlyList<PairReason> reasons, int count = 3) => Top(reasons, count, ReasonKind.Bad, ReasonKind.Mixed);

    /// <summary>A few words for a table: the briefs joined, or a dash when there are none.</summary>
    public static string Brief(IReadOnlyList<PairReason> reasons)
    {
        ArgumentNullException.ThrowIfNull(reasons);
        return reasons.Count > 0 ? string.Join(" · ", reasons.Select(r => r.Brief)) : "–";
    }

    private static List<PairReason> Top(IReadOnlyList<PairReason> reasons, int count, params ReasonKind[] kinds)
    {
        ArgumentNullException.ThrowIfNull(reasons);
        return [.. reasons.Skip(1).Select((r, i) => (r, i)).Where(x => kinds.Contains(x.r.Kind))
            .OrderByDescending(x => x.r.Strength).ThenBy(x => x.i).Take(count).Select(x => x.r)];
    }

    private static string Pct(double v) => (v * 100).ToString(v is > 0 and < 0.01 ? "0.0" : "0", CultureInfo.InvariantCulture) + " %";

    private static string Num(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    private static PairReason Outcome(KittenClassOutlook o, ClassTarget target)
    {
        var t = Num(target.Threshold);
        if (o.ChanceAtLeast <= Tolerance)
        {
            return new(ReasonKind.Bad, "cannot reach " + t,
                $"No kitten of this pair can reach a class score of {t}: even the best mix of the parents' stats gives at most {Num(o.Max)}.");
        }

        var kind = o.ChanceSuitable >= 0.5 ? ReasonKind.Good : o.ChanceSuitable >= 0.15 ? ReasonKind.Mixed : ReasonKind.Bad;
        var disorder = target.RequireNoDisorder && o.DisorderChance > Tolerance
            ? $" and stays free of disorders with {Pct(1 - o.DisorderChance)}, so {Pct(o.ChanceSuitable)} in all"
            : "";
        return new(kind, $"{Pct(o.ChanceSuitable)} suitable",
            $"A kitten reaches a class score of {t} with {Pct(o.ChanceAtLeast)}{disorder}. Expected score {Num(o.Expected)}, possible {Num(o.Min)}–{Num(o.Max)}.");
    }

    private static PairReason Stat(StatPrediction s, double threshold, double weight, double total, string a, string b)
    {
        var name = ClassProfile.Abbreviation(s.Stat);
        var share = total > 0 ? weight / total : 0;
        var w = $"weight {Num(weight)}";
        bool High(int v) => v >= threshold - 0.005;
        if (s.FromA == s.FromB)
        {
            return High(s.FromA)
                ? new(ReasonKind.Good, $"{name} {s.FromA} sure", $"{name} ({w}): both parents have {s.FromA}, so the kitten gets {s.FromA} for certain.", share)
                : new(ReasonKind.Bad, $"{name} only {s.FromA}", $"{name} ({w}): both parents have only {s.FromA}, so the kitten cannot get more.", share);
        }

        var (hi, hiName, lo, loName, chanceHi) = s.FromA > s.FromB
            ? (s.FromA, a, s.FromB, b, s.ChanceFromA)
            : (s.FromB, b, s.FromA, a, s.ChanceFromB);
        if (High(lo))
        {
            return new(ReasonKind.Good, $"{name} {lo}+ either way",
                $"{name} ({w}): {hiName} has {hi} and {loName} {lo}; both are high, so the kitten's {name} is good whichever it takes ({Pct(chanceHi)} for the {hi}).", share * 0.9);
        }

        if (!High(hi))
        {
            return new(ReasonKind.Bad, $"{name} at most {hi}",
                $"{name} ({w}): {hiName} has {hi} and {loName} {lo}; neither is high, so the kitten gets at most {hi}.", share);
        }

        return new(ReasonKind.Mixed, $"{name} {hi}: {Pct(chanceHi)}",
            $"{name} ({w}): only {hiName} has a high {name} ({hi}; {loName} has {lo}). The kitten takes the {hi} with {Pct(chanceHi)}.", share * (1 - chanceHi));
    }

    /// <summary>How often the kitten takes the higher of two different parent values, which the Stimulation sets.</summary>
    private static PairReason? Stimulation(BreedingPrediction p)
    {
        var split = p.Stats.FirstOrDefault(s => s.FromA != s.FromB);
        if (split is null)
        {
            return null;
        }

        var higher = split.FromA > split.FromB ? split.ChanceFromA : split.ChanceFromB;
        var s = p.Conditions.Stimulation;
        var text = $"Stimulation {s}: where the parents differ, the kitten takes the higher value with {Pct(higher)} per stat.";
        var con = (1 - higher) / 2;
        return higher >= 0.75 - Tolerance
            ? new(ReasonKind.Good, $"Stimulation {s}", text, higher - 0.5)
            : higher <= 0.55 + Tolerance
                ? new(ReasonKind.Bad, $"low Stimulation {s}", text + " More Stimulation in the room (furniture) raises that chance.", con)
                : new(ReasonKind.Mixed, $"Stimulation {s}", text + " More Stimulation in the room raises it.", con);
    }

    private static PairReason Disorder(BreedingPrediction p, bool required)
    {
        var any = p.AnyDisorderChance;
        if (any <= 0.03)
        {
            return new(ReasonKind.Good, "few disorders", $"Disorder risk is low: {Pct(any)}.", 0.1);
        }

        var sources = p.Disorders.Where(d => d.Chance > 0.005).OrderByDescending(d => d.Chance)
            .Select(d => $"{d.Name} {Pct(d.Chance)}").ToList();
        if (p.InbreedingDisorderChance > 0.005)
        {
            sources.Add($"a new disorder from inbreeding {Pct(p.InbreedingDisorderChance)}");
        }

        var from = sources.Count > 0 ? " (" + string.Join(", ", sources) + ")" : "";
        var effect = required ? " Such a kitten does not count as suitable." : "";
        return new(any >= 0.15 ? ReasonKind.Bad : ReasonKind.Mixed, $"disorder {Pct(any)}",
            $"{Pct(any)} chance of at least one disorder{from}.{effect}", Math.Min(0.9, required ? any + 0.1 : any * 0.75));
    }

    private static PairReason Inbreeding(double coi)
    {
        var category = Descriptors.Inbreeding(coi);
        var label = Descriptors.Label(category);
        var text = $"Kitten inbreeding {Pct(coi)} ({label}).";
        return coi <= Tolerance
            ? new(ReasonKind.Good, "unrelated", "The parents are not related as far as the pedigree shows: no inbreeding.", 0.15)
            : category switch
            {
                InbreedingCategory.NotInbred => new(ReasonKind.Good, $"inbreeding {Pct(coi)}", text + " Low.", 0.1),
                InbreedingCategory.SlightlyInbred => new(ReasonKind.Mixed, $"inbreeding {Pct(coi)}", text + " Adds some risk of birth defects and disorders.", 0.3),
                _ => new(ReasonKind.Bad, $"inbreeding {Pct(coi)}", text + " Raises the risk of birth defects and disorders.", Math.Min(0.9, 0.3 + coi)),
            };
    }
}
