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

        foreach (var s in p.Stats.Where(s => target.Profile.Weights.GetValueOrDefault(s.Stat) > 0)
                     .OrderByDescending(s => target.Profile.Weights[s.Stat]).ThenBy(s => s.Stat))
        {
            reasons.Add(Stat(s, target.Threshold, target.Profile.Weights[s.Stat], a, b));
        }

        if (Stimulation(p) is { } stim)
        {
            reasons.Add(stim);
        }

        reasons.Add(Disorder(p, target.RequireNoDisorder));
        reasons.Add(Inbreeding(p.Conditions.Inbreeding));
        return reasons;
    }

    /// <summary>A few words for a table: the strongest reasons of the wanted kind, or the outcome when there are none.</summary>
    public static string Summary(IReadOnlyList<PairReason> reasons, ReasonKind kind, int count = 3)
    {
        ArgumentNullException.ThrowIfNull(reasons);
        var picked = reasons.Skip(1).Where(r => r.Kind == kind).Take(count).Select(r => r.Brief).ToList();
        return picked.Count > 0 ? string.Join(" · ", picked) : (reasons.Count > 0 ? reasons[0].Brief : "");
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

    private static PairReason Stat(StatPrediction s, double threshold, double weight, string a, string b)
    {
        var name = ClassProfile.Abbreviation(s.Stat);
        var w = $"weight {Num(weight)}";
        bool High(int v) => v >= threshold - 0.005;
        if (s.FromA == s.FromB)
        {
            return High(s.FromA)
                ? new(ReasonKind.Good, $"{name} {s.FromA} sure", $"{name} ({w}): both parents have {s.FromA}, so the kitten gets {s.FromA} for certain.")
                : new(ReasonKind.Bad, $"{name} only {s.FromA}", $"{name} ({w}): both parents have only {s.FromA}, so the kitten cannot get more.");
        }

        var (hi, hiName, lo, loName, chanceHi) = s.FromA > s.FromB
            ? (s.FromA, a, s.FromB, b, s.ChanceFromA)
            : (s.FromB, b, s.FromA, a, s.ChanceFromB);
        if (High(lo))
        {
            return new(ReasonKind.Good, $"{name} {lo}+ either way",
                $"{name} ({w}): {hiName} has {hi} and {loName} {lo}; both are high, so the kitten's {name} is good whichever it takes ({Pct(chanceHi)} for the {hi}).");
        }

        if (!High(hi))
        {
            return new(ReasonKind.Bad, $"{name} at most {hi}",
                $"{name} ({w}): {hiName} has {hi} and {loName} {lo}; neither is high, so the kitten gets at most {hi}.");
        }

        return new(ReasonKind.Mixed, $"{name} {hi}: {Pct(chanceHi)}",
            $"{name} ({w}): only {hiName} has a high {name} ({hi}; {loName} has {lo}). The kitten takes the {hi} with {Pct(chanceHi)}.");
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
        return higher >= 0.75 - Tolerance
            ? new(ReasonKind.Good, $"Stimulation {s}", text)
            : higher <= 0.55 + Tolerance
                ? new(ReasonKind.Bad, $"low Stimulation {s}", text + " More Stimulation in the room (furniture) raises that chance.")
                : new(ReasonKind.Mixed, $"Stimulation {s}", text + " More Stimulation in the room raises it.");
    }

    private static PairReason Disorder(BreedingPrediction p, bool required)
    {
        var any = p.AnyDisorderChance;
        if (any <= 0.03)
        {
            return new(ReasonKind.Good, "few disorders", $"Disorder risk is low: {Pct(any)}.");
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
            $"{Pct(any)} chance of at least one disorder{from}.{effect}");
    }

    private static PairReason Inbreeding(double coi)
    {
        var category = Descriptors.Inbreeding(coi);
        var label = Descriptors.Label(category);
        var text = $"Kitten inbreeding {Pct(coi)} ({label}).";
        return coi <= Tolerance
            ? new(ReasonKind.Good, "unrelated", "The parents are not related as far as the pedigree shows: no inbreeding.")
            : category switch
            {
                InbreedingCategory.NotInbred => new(ReasonKind.Good, $"inbreeding {Pct(coi)}", text + " Low."),
                InbreedingCategory.SlightlyInbred => new(ReasonKind.Mixed, $"inbreeding {Pct(coi)}", text + " Adds some risk of birth defects and disorders."),
                _ => new(ReasonKind.Bad, $"inbreeding {Pct(coi)}", text + " Raises the risk of birth defects and disorders."),
            };
    }
}
