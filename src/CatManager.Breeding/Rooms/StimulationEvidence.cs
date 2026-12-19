using CatManager.Breeding.Inheritance;
using CatManager.Core.GameData;
using CatManager.Core.Models;
using CatManager.Core.Save;

namespace CatManager.Breeding.Rooms;

/// <summary>One kitten whose birth falls between two saves of the same colony.</summary>
/// <param name="Room">The room both parents were in on the earlier save (where the game breeds them).</param>
/// <param name="Stimulation">That room's Stimulation on the earlier save.</param>
/// <param name="DayGap">Days between the two saves; furniture may have changed in between when it is above 1.</param>
/// <param name="HigherStatTaken">For each base stat where the parents differ: did the kitten get the higher value?</param>
/// <param name="MutationTaken">For each part where exactly one parent has a mutation and the other an ordinary part: did the kitten get the mutation?</param>
public sealed record KittenObservation(
    CatId Kitten,
    string Name,
    CatId ParentA,
    CatId ParentB,
    string Room,
    int Stimulation,
    bool RoomComplete,
    long DayBefore,
    long DayAfter,
    IReadOnlyList<bool> HigherStatTaken,
    IReadOnlyList<bool> MutationTaken)
{
    public long DayGap => DayAfter - DayBefore;
}

/// <summary>Observed against predicted counts for one rule.</summary>
/// <param name="Trials">Number of observations.</param>
/// <param name="Observed">How many favoured the side the rule favours (higher stat or mutation).</param>
/// <param name="ExpectedByRule">Expected count under the rule at each observation's Stimulation.</param>
/// <param name="LogLikelihoodRatio">ln L(rule) − ln L(50/50). Positive values favour the rule.</param>
/// <param name="StandardDeviation">Standard deviation of the count under the rule.</param>
public sealed record RuleCheck(string Rule, int Trials, int Observed, double ExpectedByRule, double ExpectedAt50, double LogLikelihoodRatio, double StandardDeviation)
{
    /// <summary>(Observed − expected) / SD; |z| below 2 means the save does not contradict the rule.</summary>
    public double Z => StandardDeviation > 0 ? (Observed - ExpectedByRule) / StandardDeviation : 0;
}

public sealed record StimulationEvidenceReport(
    IReadOnlyList<KittenObservation> Kittens,
    RuleCheck Stats,
    RuleCheck Mutations,
    int SavesUsed,
    IReadOnlyList<string> Skipped);

/// <summary>
/// Tests the Stimulation rules against a series of saves of the same colony (e.g. the game's own backups).
/// Rooms' past Stimulation is not stored, but each save holds that day's furniture, so a kitten that appears
/// between two saves can be paired with its parents' room on the earlier one. A kitten is used only when both
/// parents were in the same room. The checks have little power when Stimulation is low (the rule then predicts
/// close to 50 %); the report gives the counts so that is visible.
/// </summary>
public static class StimulationEvidence
{
    /// <summary>Compares kittens born between consecutive saves with the Stimulation rule and with 50/50 (BREEDING_FORMULAS.md §17).</summary>
    public static StimulationEvidenceReport Analyse(IReadOnlyList<SaveSnapshot> saves, IGameCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(saves);
        ArgumentNullException.ThrowIfNull(catalog);
        var ordered = saves.Where(s => s.CurrentDay is not null).OrderBy(s => s.CurrentDay).ToList();
        var kittens = new List<KittenObservation>();
        var skipped = new List<string>();
        var seen = new HashSet<CatId>();

        for (var i = 1; i < ordered.Count; i++)
        {
            var before = ordered[i - 1];
            var after = ordered[i];
            if (before.CurrentDay == after.CurrentDay)
            {
                continue;
            }

            var rooms = RoomCalculator.Compute(before, catalog);
            foreach (var cat in after.Cats.Values)
            {
                if (before.Cats.ContainsKey(cat.Id) || !seen.Add(cat.Id)
                    || after.Pedigree?.Entries.GetValueOrDefault(cat.Id) is not { ParentA: { } ia, ParentB: { } ib }
                    || !before.Cats.TryGetValue(ia, out var pa) || !before.Cats.TryGetValue(ib, out var pb))
                {
                    continue;
                }

                var ra = rooms.RoomOf(ia);
                var rb = rooms.RoomOf(ib);
                if (ra is null || ra != rb)
                {
                    skipped.Add($"{cat.Name}: parents in {ra?.Room ?? "no room"} and {rb?.Room ?? "no room"} on day {before.CurrentDay}");
                    continue;
                }

                var stats = new List<bool>();
                foreach (var k in Enum.GetValues<StatKind>())
                {
                    int a = pa.Stats.Heritable[k], b = pb.Stats.Heritable[k], v = cat.Stats.Heritable[k];
                    if (a != b && (v == a || v == b))
                    {
                        stats.Add(v == Math.Max(a, b));
                    }
                }

                var mutations = new List<bool>();
                var gk = ParentGenetics.From(cat, catalog);
                var ga = ParentGenetics.From(pa, catalog);
                var gb = ParentGenetics.From(pb, catalog);
                foreach (var key in ParentGenetics.AllParts)
                {
                    var (x, y, kid) = (ga.Parts[key], gb.Parts[key], gk.Parts[key]);
                    var mixed = (x.Kind, y.Kind) is (PartKind.Mutation, PartKind.Ordinary) or (PartKind.Ordinary, PartKind.Mutation);
                    if (mixed && (kid.SameAs(x) || kid.SameAs(y)))
                    {
                        mutations.Add(kid.Kind == PartKind.Mutation);
                    }
                }

                kittens.Add(new KittenObservation(cat.Id, cat.Name, ia, ib, ra.Room, ra.Stimulation, ra.IsComplete,
                    before.CurrentDay!.Value, after.CurrentDay!.Value, stats, mutations));
            }
        }

        return new StimulationEvidenceReport(kittens,
            Check("Higher base stat taken: (100+|S|)/(200+|S|)", kittens, k => k.HigherStatTaken, s => BreedingRules.HigherStatChance(s)),
            Check("Mutation taken over ordinary part: 0.5+0.5·S/(200+|S|)", kittens, k => k.MutationTaken, s => BreedingRules.MutationOverOrdinary(s)),
            ordered.Count, skipped);
    }

    /// <remarks>For negative Stimulation the stat rule favours the lower value, so "favoured" flips.</remarks>
    private static RuleCheck Check(string rule, List<KittenObservation> kittens, Func<KittenObservation, IReadOnlyList<bool>> pick, Func<int, double> chance)
    {
        int n = 0, observed = 0;
        double expected = 0, variance = 0, llr = 0;
        foreach (var k in kittens)
        {
            var p = chance(k.Stimulation);
            foreach (var hit in pick(k))
            {
                n++;
                observed += hit ? 1 : 0;
                expected += p;
                variance += p * (1 - p);
                llr += Math.Log(hit ? p : 1 - p) - Math.Log(0.5);
            }
        }

        return new RuleCheck(rule, n, observed, expected, n / 2.0, llr, Math.Sqrt(variance));
    }
}
