namespace CatManager.Core.Colony;

/// <summary>The game's descriptive inbreeding labels.</summary>
public enum InbreedingCategory
{
    NotInbred,
    SlightlyInbred,
    ModeratelyInbred,
    HighlyInbred,
    ExtremelyInbred,
}

public enum Orientation
{
    Straight,
    Bisexual,
    Gay,
}

/// <summary>
/// Labels for stored values. Confidence DOCUMENTED: thresholds from mewgenics.wiki.gg (Breeding page, game 1.1)
/// and MewTree; exact boundary handling (≤ vs &lt;) is not verified. Labels only, not used in any calculation.
/// </summary>
public static class Descriptors
{
    /// <summary>The descriptive inbreeding band of a COI given as a fraction (BREEDING_FORMULAS.md §5).</summary>
    public static InbreedingCategory Inbreeding(double coi) => coi switch
    {
        < 0.10 => InbreedingCategory.NotInbred,
        < 0.25 => InbreedingCategory.SlightlyInbred,
        < 0.50 => InbreedingCategory.ModeratelyInbred,
        <= 0.80 => InbreedingCategory.HighlyInbred,
        _ => InbreedingCategory.ExtremelyInbred,
    };

    /// <summary>Display text of an inbreeding band.</summary>
    public static string Label(InbreedingCategory c) => c switch
    {
        InbreedingCategory.NotInbred => "Not inbred",
        InbreedingCategory.SlightlyInbred => "Slightly inbred",
        InbreedingCategory.ModeratelyInbred => "Moderately inbred",
        InbreedingCategory.HighlyInbred => "Highly inbred",
        _ => "Extremely inbred",
    };

    /// <summary>Sexuality value: below 0.1 straight, above 0.9 gay, otherwise bisexual.</summary>
    public static Orientation OrientationOf(double sexuality) => sexuality switch
    {
        < 0.1 => Orientation.Straight,
        > 0.9 => Orientation.Gay,
        _ => Orientation.Bisexual,
    };
}
