namespace CatManager.Core.Models;

/// <summary>
/// Everything parsed from one row of the save's <c>cats</c> table. This is game data only;
/// user notes, tags and favourites live elsewhere and link through <see cref="Id"/>.
/// </summary>
public sealed record CatRecord
{
    public required CatId Id { get; init; }

    /// <summary>u32 format version at offset 0 (19 for game 1.0.20695 – 1.1).</summary>
    public required uint FormatVersion { get; init; }

    /// <summary>How the LZ4 blob was framed ("A": u32 size + block, "B": u32 size + u32 compressed size + block).</summary>
    public required string BlobFraming { get; init; }

    public required ulong Entropy { get; init; }
    public required string Name { get; init; }
    public required string NameplateSymbol { get; init; }

    /// <summary>Sex as stored; <see cref="RawSex"/> keeps the number when it is outside the known enum.</summary>
    public required Sex Sex { get; init; }
    public required uint RawSex { get; init; }
    public required uint RawSexDuplicate { get; init; }

    public required CatStatusBits Flags { get; init; }
    public required CatPersonality Personality { get; init; }
    public required CatAppearance Appearance { get; init; }
    public required CatStats Stats { get; init; }
    public required string LastInjuryDebuffedStat { get; init; }
    public required CampaignState Campaign { get; init; }
    public required CatAbilities Abilities { get; init; }
    public required IReadOnlyList<EquipmentSlotState> Equipment { get; init; }

    /// <summary>Class id from the collar (e.g. "Colorless", "Fighter").</summary>
    public required string Collar { get; init; }

    public required int Level { get; init; }

    /// <summary>Coefficient of inbreeding as the game stored it on the cat (also in files/pedigree).</summary>
    public required double CoefficientOfInbreeding { get; init; }

    /// <summary>Day of birth. -2 and -1 are real days (starter cats are born on day -2).</summary>
    public required long Birthday { get; init; }

    /// <summary>Day of death in the house; null when the game wrote -1 (not dead, or died outside the house).</summary>
    public required long? DeathdayHouse { get; init; }

    public required Lifestage Lifestage { get; init; }
    public required uint RawLifestage { get; init; }
    public required CatProgress Progress { get; init; }
    public required CatInjuries Injuries { get; init; }
    public required CatUnknownFields Unknown { get; init; }
}
