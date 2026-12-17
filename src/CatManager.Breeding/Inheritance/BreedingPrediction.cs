using CatManager.Core.Models;

namespace CatManager.Breeding.Inheritance;

/// <summary>Confidence labels of docs/BREEDING_FORMULAS.md.</summary>
public enum FormulaConfidence
{
    Verified,
    Tested,
    Documented,
    Estimated,
    Unknown,
}

/// <summary>Room and pair conditions. Stimulation must be given: the app never assumes a default.</summary>
/// <param name="Stimulation">The breeding room's Stimulation.</param>
/// <param name="Inbreeding">The kitten's coefficient of inbreeding F (fraction), i.e. the parents' kinship φ.</param>
/// <param name="InbreedingDisorderPool">The game's birth_defects disorder pool in file order (an entry listed twice is twice as likely);
/// null when the game data is unavailable, in which case the inbreeding disorder is reported without naming it.</param>
public sealed record BreedingConditions(int Stimulation, double Inbreeding, IReadOnlyList<HeritablePassive>? InbreedingDisorderPool = null);

/// <summary>Who an outcome comes from.</summary>
public enum Origin
{
    ParentA,
    ParentB,
    Both,
    Random,
}

/// <summary>Inheritance of one base stat. The kitten takes one parent's value; nothing is averaged.</summary>
public sealed record StatPrediction(StatKind Stat, int FromA, int FromB, double ChanceFromA, double ChanceFromB)
{
    public int Min => Math.Min(FromA, FromB);
    public int Max => Math.Max(FromA, FromB);
    public double Expected => FromA == FromB ? FromA : FromA * ChanceFromA + FromB * ChanceFromB;

    /// <summary>Chance that the kitten's base value is at least <paramref name="target"/>.</summary>
    public double ChanceAtLeast(int target) =>
        FromA == FromB ? (FromA >= target ? 1 : 0)
        : (FromA >= target ? ChanceFromA : 0) + (FromB >= target ? ChanceFromB : 0);
}

/// <summary>Chance of one specific ability or passive.</summary>
public sealed record TraitChance(string Id, string Name, Origin Origin, double Chance, string Note);

/// <summary>Chance of one body part version, or of a random change, after all steps.</summary>
public sealed record PartOutcome(string Key, string Label, PartKind? Kind, Origin Origin, double Chance);

/// <param name="InheritedMutationChance">Chance of a mutation after steps 7 and 9 (inheritance and symmetry), before the reroll and new birth defects.</param>
public sealed record PartPrediction(
    PartGroup Group,
    PartVersion A,
    PartVersion B,
    IReadOnlyList<PartOutcome> Outcomes,
    bool Uncertain,
    string Note,
    double InheritedMutationChance)
{
    public double MutationChance => Outcomes.Where(o => o.Kind == PartKind.Mutation).Sum(o => o.Chance);
    public double DefectChance => Outcomes.Where(o => o.Kind == PartKind.BirthDefect).Sum(o => o.Chance);

    public const string RerollKey = "reroll";
    public const string NewDefectKey = "new-defect";
}

/// <summary>Everything the analytical engine predicts for a kitten of two parents.</summary>
public sealed record BreedingPrediction(
    ParentGenetics A,
    ParentGenetics B,
    BreedingConditions Conditions,
    IReadOnlyList<StatPrediction> Stats,
    IReadOnlyDictionary<int, double> TotalBaseStats,
    double AnyActiveChance,
    double SecondActiveAttemptChance,
    IReadOnlyList<TraitChance> Actives,
    double AnyPassiveChance,
    IReadOnlyList<TraitChance> Passives,
    IReadOnlyList<TraitChance> Disorders,
    double InbreedingDisorderChance,
    double AnyDisorderChance,
    IReadOnlyList<PartPrediction> Parts,
    double NewBirthDefectChance,
    double? TwinChance,
    IReadOnlyList<string> Notes,
    IReadOnlyDictionary<int, double> MutatedGroups)
{
    public double ExpectedTotal => TotalBaseStats.Sum(kv => kv.Key * kv.Value);

    /// <summary>Expected number of the ten part groups that end up with a mutation (the game's cap of 10 follows from symmetry).</summary>
    public double ExpectedMutatedGroups => MutatedGroups.Sum(kv => kv.Key * kv.Value);

    /// <summary>Largest number of mutated groups with a non-zero chance.</summary>
    public int MaxMutatedGroups => MutatedGroups.Where(kv => kv.Value > 0).Select(kv => kv.Key).DefaultIfEmpty(0).Max();
}
