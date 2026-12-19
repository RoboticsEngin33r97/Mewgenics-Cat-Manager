using CatManager.Core.Models;

namespace CatManager.Breeding.Inheritance;

/// <summary>
/// The breeding rules as numbers. Every member names its source; see docs/BREEDING_FORMULAS.md §7 onwards.
/// Source unless stated otherwise: mewgenics.wiki.gg/wiki/Breeding (last edited 2026-09-13, game 1.1.21039),
/// confidence DOCUMENTED. The analytical engine and the Monte Carlo simulator both use only these members.
/// </summary>
public static class BreedingRules
{
    /// <summary>Probability that a stat comes from the parent favoured by Stimulation: (100+|S|)/(200+|S|).
    /// S ≥ 0 favours the higher value, S &lt; 0 the lower one.</summary>
    public static double FavouredStatChance(int stimulation)
    {
        var s = Math.Abs(stimulation);
        return (100.0 + s) / (200.0 + s);
    }

    /// <summary>Chance that a stat takes the higher parental value.</summary>
    public static double HigherStatChance(int stimulation) =>
        stimulation >= 0 ? FavouredStatChance(stimulation) : 1 - FavouredStatChance(stimulation);

    /// <summary>First active-ability attempt: 20 % + 2.5 % per Stimulation (certain from 32).</summary>
    public static double FirstActiveChance(int stimulation) => Clamp01(0.20 + 0.025 * stimulation);

    /// <summary>Second active-ability attempt: 2 % + 0.5 % per Stimulation (certain from 196).</summary>
    public static double SecondActiveChance(int stimulation) => Clamp01(0.02 + 0.005 * stimulation);

    /// <summary>
    /// Step 2, Skill Share+: the parent that has Skill Share+ is guaranteed to pass its <em>other</em> passive.
    /// When both parents have it, only the father's other passive is passed (a game bug listed on the wiki).
    /// Returns that parent and the passives it can pass (its list with the Skill Share+ entry removed once),
    /// or <c>null</c> when neither parent has Skill Share+. The wiki does not say how a cat with more than one
    /// other passive chooses; the caller draws uniformly (ESTIMATED).
    /// </summary>
    /// <param name="a">First parent.</param>
    /// <param name="b">Second parent.</param>
    public static (ParentGenetics Donor, IReadOnlyList<HeritablePassive> Pool, bool BothHaveIt)? SkillSharePlus(ParentGenetics a, ParentGenetics b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        var aPlus = a.Passives.Any(p => p.IsSkillSharePlus);
        var bPlus = b.Passives.Any(p => p.IsSkillSharePlus);
        if (!aPlus && !bPlus)
        {
            return null;
        }

        // Both: the father's passive wins. A cat with an unknown or neutral sex is not taken as the father
        // when the other parent is male; otherwise the second parent is assumed to be the father.
        var donor = aPlus && bPlus ? (a.Sex == Sex.Male && b.Sex != Sex.Male ? a : b) : aPlus ? a : b;
        var pool = new List<HeritablePassive>(donor.Passives);
        pool.RemoveAt(pool.FindIndex(p => p.IsSkillSharePlus));
        return (donor, pool, aPlus && bPlus);
    }

    /// <summary>Passive attempt: 5 % + 1 % per Stimulation (certain from 95).</summary>
    public static double PassiveChance(int stimulation) => Clamp01(0.05 + 0.01 * stimulation);

    /// <summary>When exactly one parent has class (non-Collarless) abilities, the chance that the attempt is forced to
    /// that parent before the random choice: 1 % per Stimulation.</summary>
    public static double ForceClassParentChance(int stimulation) => Clamp01(0.01 * stimulation);

    /// <summary>Chance to inherit one random disorder from a parent that has any: 15 % per parent.</summary>
    public const double ParentDisorderChance = 0.15;

    /// <summary>The most disorders a cat has.</summary>
    public const int MaxDisorders = 2;

    /// <summary>Inbreeding disorder (only when fewer than two were inherited): max(2 %, 0.4·F − 6 %), F as a fraction.</summary>
    public static double InbreedingDisorderChance(double coi) => Clamp01(Math.Max(0.02, 0.4 * coi - 0.06));

    /// <summary>Step 7, mutation against an ordinary part: chance to keep the mutation, 50 % + 50 %·S/(200+|S|).</summary>
    public static double MutationOverOrdinary(int stimulation) =>
        Clamp01(0.5 + 0.5 * stimulation / (200.0 + Math.Abs(stimulation)));

    /// <summary>Step 7, ordinary part against a birth defect: chance to take the ordinary part,
    /// 50 % + 50 %·(S−2I)/(200+|S−2I|) with I the inbreeding in percent points. Datamined (v1.1.21039, FUN_1400a7f00).</summary>
    public static double OrdinaryOverDefect(int stimulation, double coi)
    {
        var x = stimulation - 2 * coi * 100;
        return Clamp01(0.5 + 0.5 * x / (200.0 + Math.Abs(x)));
    }

    /// <summary>Step 7, mutation against a birth defect: 50 % + 50 %·(S + (S−2I))/(200 + |S| + |S−2I|).</summary>
    public static double MutationOverDefect(int stimulation, double coi)
    {
        var x = stimulation - 2 * coi * 100;
        return Clamp01(0.5 + 0.5 * (stimulation + x) / (200.0 + Math.Abs(stimulation) + Math.Abs(x)));
    }

    /// <summary>Step 8: chance that one part group (or the fur palette) is rerolled at random.</summary>
    public const double RerollChance = 0.20;

    /// <summary>Step 8 picks uniformly among 11 choices: the 10 part groups and the fur palette.</summary>
    public const int RerollChoices = 11;

    /// <summary>Step 9: each left/right pair is made symmetric, copying the left side or the right side with equal chance.</summary>
    public const double SymmetrizeLeftChance = 0.5;

    /// <summary>Step 12: a birth defect is added only above 5 % inbreeding, with chance 1.5·F (certain from 66.7 %).</summary>
    public static double NewBirthDefectChance(double coi) => coi > 0.05 ? Clamp01(1.5 * coi) : 0;

    /// <summary>Above this inbreeding the step-12 defect hits two parts of pairs instead of one group.</summary>
    public const double TwoDefectThreshold = 0.90;

    /// <summary>Twins: chance combined fertility − 1, with combined = product of both cats' fertility (1.0–1.25 each),
    /// as the wiki states (maximum 56.25 % = 1.25² − 1). DOCUMENTED.</summary>
    public static double TwinChance(double fertilityA, double fertilityB) => Clamp01(fertilityA * fertilityB - 1);

    /// <summary>Limits a probability to the range 0–1 (the wiki's linear formulas exceed 100 % at high Stimulation, which means "certain").</summary>
    public static double Clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : v;
}
