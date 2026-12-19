using CatManager.Core.GameData;
using CatManager.Core.Models;

namespace CatManager.Breeding.Inheritance;

/// <summary>What a body part version is, as far as inheritance cares.</summary>
public enum PartKind
{
    Ordinary,
    Mutation,
    BirthDefect,

    /// <summary>A mutation-table entry that cannot be classified because the game data is unavailable.</summary>
    Unknown,
}

/// <summary>
/// The 15 heritable body parts (Breeding wiki, step 7): five single parts and five left/right pairs.
/// Arms and legs share the legs mutation table but are separate pairs.
/// </summary>
public enum PartGroup
{
    Body,
    Head,
    Tail,
    Mouth,
    FurTexture,
    Legs,
    Arms,
    Eyes,
    Eyebrows,
    Ears,
}

/// <summary>One side of a group (single groups only use <see cref="Whole"/>).</summary>
public enum PartSide
{
    Whole,
    Left,
    Right,
}

/// <summary>A body part version: the mutation table it reads from and its index there.</summary>
public sealed record PartVersion(MutationGroup Table, int Index, PartKind Kind, string Label)
{
    /// <summary>True when both versions are the same entry of the same mutation table (the kind and label are not compared).</summary>
    public bool SameAs(PartVersion other) => Table == other.Table && Index == other.Index;
}

/// <summary>An ability or passive id a parent can pass on.</summary>
/// <param name="IsCollarless">True for the random Collarless ability a cat without a class collar is born with.</param>
public sealed record HeritableAbility(string Id, string Name, bool IsCollarless);

/// <param name="IsClassPassive">True when the game data gives the passive a class other than Colorless.</param>
public sealed record HeritablePassive(string Id, string Name, int Level, bool IsClassPassive)
{
    /// <summary>Skill Share (any level). Id as used by the game data; see BREEDING_FORMULAS.md.</summary>
    public bool IsSkillShare => Id.Equals(SkillShareId, StringComparison.OrdinalIgnoreCase);

    public bool IsSkillSharePlus => IsSkillShare && Level >= 2;

    public const string SkillShareId = "SkillShare";
}

/// <summary>Everything about one parent that the inheritance rules read.</summary>
public sealed record ParentGenetics(
    CatId Id,
    string Name,
    Sex Sex,
    StatBlock BaseStats,
    IReadOnlyList<HeritableAbility> Actives,
    IReadOnlyList<HeritablePassive> Passives,
    IReadOnlyList<HeritablePassive> Disorders,
    IReadOnlyDictionary<(PartGroup Group, PartSide Side), PartVersion> Parts,
    double? Fertility)
{
    public bool HasClassActives => Actives.Any(a => !a.IsCollarless);

    public bool HasClassPassives => Passives.Any(p => p.IsClassPassive);

    public static IReadOnlyList<(PartGroup Group, PartSide Side)> AllParts { get; } =
    [
        (PartGroup.Body, PartSide.Whole), (PartGroup.Head, PartSide.Whole), (PartGroup.Tail, PartSide.Whole),
        (PartGroup.Mouth, PartSide.Whole), (PartGroup.FurTexture, PartSide.Whole),
        (PartGroup.Legs, PartSide.Left), (PartGroup.Legs, PartSide.Right),
        (PartGroup.Arms, PartSide.Left), (PartGroup.Arms, PartSide.Right),
        (PartGroup.Eyes, PartSide.Left), (PartGroup.Eyes, PartSide.Right),
        (PartGroup.Eyebrows, PartSide.Left), (PartGroup.Eyebrows, PartSide.Right),
        (PartGroup.Ears, PartSide.Left), (PartGroup.Ears, PartSide.Right),
    ];

    /// <summary>True for the five left/right pairs (legs, arms, eyes, eyebrows, ears).</summary>
    public static bool IsPair(PartGroup g) => g >= PartGroup.Legs;

    /// <summary>The game's birth_defects disorder pool (data/passive_pools.gon), or null without game data.</summary>
    public static IReadOnlyList<HeritablePassive>? InbreedingDisorderPool(IGameCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        return catalog.DisorderPool("birth_defects")?.Select(id => new HeritablePassive(id, catalog.Passive(id)?.Name ?? id, 1, false)).ToList();
    }

    /// <summary>
    /// Reads a parent from its cat record. Abilities are the cat's four active slots (empty slots dropped);
    /// passives are the two passive slots; disorders the two disorder slots. Part kinds come from the game data;
    /// without it every mutation-table entry except a missing part is <see cref="PartKind.Unknown"/>.
    /// </summary>
    public static ParentGenetics From(CatRecord cat, IGameCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(cat);
        ArgumentNullException.ThrowIfNull(catalog);
        var actives = cat.Abilities.Accessible
            .Where(a => !CatAbilities.IsEmpty(a))
            .Select(a => new HeritableAbility(a, catalog.Ability(a)?.Name ?? a, IsCollarlessAbility(a, catalog)))
            .ToList();
        var passives = cat.Abilities.Passives
            .Where(p => !CatAbilities.IsEmpty(p.Id))
            .Select(p => new HeritablePassive(p.Id, catalog.Passive(p.Id)?.Name ?? p.Id, p.Level, IsClassPassive(p.Id, catalog)))
            .ToList();
        var disorders = cat.Abilities.DisorderSlots
            .Where(p => !CatAbilities.IsEmpty(p.Id))
            .Select(p => new HeritablePassive(p.Id, catalog.Passive(p.Id)?.Name ?? p.Id, p.Level, false))
            .ToList();

        var a = cat.Appearance;
        var parts = new Dictionary<(PartGroup, PartSide), PartVersion>
        {
            [(PartGroup.Body, PartSide.Whole)] = Version(a[BodyPartSlot.Body].PartIndex, MutationGroup.Body, catalog),
            [(PartGroup.Head, PartSide.Whole)] = Version(a[BodyPartSlot.Head].PartIndex, MutationGroup.Head, catalog),
            [(PartGroup.Tail, PartSide.Whole)] = Version(a[BodyPartSlot.Tail].PartIndex, MutationGroup.Tail, catalog),
            [(PartGroup.Mouth, PartSide.Whole)] = Version(a[BodyPartSlot.Mouth].PartIndex, MutationGroup.Mouth, catalog),
            [(PartGroup.FurTexture, PartSide.Whole)] = Version(a.FurTextureIndex, MutationGroup.Texture, catalog),
            [(PartGroup.Legs, PartSide.Left)] = Version(a[BodyPartSlot.Leg1].PartIndex, MutationGroup.Legs, catalog),
            [(PartGroup.Legs, PartSide.Right)] = Version(a[BodyPartSlot.Leg2].PartIndex, MutationGroup.Legs, catalog),
            [(PartGroup.Arms, PartSide.Left)] = Version(a[BodyPartSlot.Arm1].PartIndex, MutationGroup.Legs, catalog),
            [(PartGroup.Arms, PartSide.Right)] = Version(a[BodyPartSlot.Arm2].PartIndex, MutationGroup.Legs, catalog),
            [(PartGroup.Eyes, PartSide.Left)] = Version(a[BodyPartSlot.LeftEye].PartIndex, MutationGroup.Eyes, catalog),
            [(PartGroup.Eyes, PartSide.Right)] = Version(a[BodyPartSlot.RightEye].PartIndex, MutationGroup.Eyes, catalog),
            [(PartGroup.Eyebrows, PartSide.Left)] = Version(a[BodyPartSlot.LeftEyebrow].PartIndex, MutationGroup.Eyebrows, catalog),
            [(PartGroup.Eyebrows, PartSide.Right)] = Version(a[BodyPartSlot.RightEyebrow].PartIndex, MutationGroup.Eyebrows, catalog),
            [(PartGroup.Ears, PartSide.Left)] = Version(a[BodyPartSlot.LeftEar].PartIndex, MutationGroup.Ears, catalog),
            [(PartGroup.Ears, PartSide.Right)] = Version(a[BodyPartSlot.RightEar].PartIndex, MutationGroup.Ears, catalog),
        };

        return new ParentGenetics(cat.Id, cat.Name, cat.Sex, cat.Stats.Heritable, actives, passives, disorders, parts, cat.Personality.Fertility);
    }

    /// <summary>An ability is Collarless when the game data gives it the Colorless class (variants use their base).</summary>
    private static bool IsCollarlessAbility(string id, IGameCatalog catalog)
    {
        var info = catalog.Ability(id);
        if (info?.Class is null && info?.VariantOf is { } baseId)
        {
            info = catalog.Ability(baseId);
        }

        return info?.Class is { } cls && cls.Equals("Colorless", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsClassPassive(string id, IGameCatalog catalog) =>
        catalog.Passive(id)?.Class is { Length: > 0 } cls
        && !cls.Equals("Colorless", StringComparison.OrdinalIgnoreCase)
        && !cls.Equals("Disorder", StringComparison.OrdinalIgnoreCase);

    private static PartVersion Version(int index, MutationGroup table, IGameCatalog catalog)
    {
        if (index == BodyPart.MissingPartIndex)
        {
            return new PartVersion(table, index, PartKind.BirthDefect, catalog.Mutation(table, index)?.Label ?? "Missing");
        }

        if (index < BodyPart.MutationThreshold)
        {
            return new PartVersion(table, index, PartKind.Ordinary, $"Ordinary #{index}");
        }

        var info = catalog.Mutation(table, index);
        if (info is null)
        {
            return new PartVersion(table, index, PartKind.Unknown, $"#{index}");
        }

        return new PartVersion(table, index, info.Kind == MutationKind.BirthDefect ? PartKind.BirthDefect : PartKind.Mutation,
            info.Label ?? $"#{index}");
    }
}
