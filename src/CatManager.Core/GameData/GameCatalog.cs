using CatManager.Core.Models;

namespace CatManager.Core.GameData;

/// <summary>
/// The mutation table a body part slot reads from (data/mutations/&lt;group&gt;.gon). Arms share the legs table.
/// </summary>
public enum MutationGroup
{
    Body,
    Head,
    Tail,
    Legs,
    Eyes,
    Eyebrows,
    Ears,
    Mouth,
    Texture,
}

public static class MutationGroups
{
    public static MutationGroup Of(BodyPartSlot slot) => slot switch
    {
        BodyPartSlot.Body => MutationGroup.Body,
        BodyPartSlot.Head => MutationGroup.Head,
        BodyPartSlot.Tail => MutationGroup.Tail,
        BodyPartSlot.Leg1 or BodyPartSlot.Leg2 or BodyPartSlot.Arm1 or BodyPartSlot.Arm2 => MutationGroup.Legs,
        BodyPartSlot.LeftEye or BodyPartSlot.RightEye => MutationGroup.Eyes,
        BodyPartSlot.LeftEyebrow or BodyPartSlot.RightEyebrow => MutationGroup.Eyebrows,
        BodyPartSlot.LeftEar or BodyPartSlot.RightEar => MutationGroup.Ears,
        BodyPartSlot.Mouth => MutationGroup.Mouth,
        _ => throw new ArgumentOutOfRangeException(nameof(slot)),
    };
}

/// <summary>Kind of a mutation-table entry.</summary>
public enum MutationKind
{
    Mutation,
    BirthDefect,
}

/// <summary>A mutation-table entry.</summary>
/// <param name="Label">Name from the comment next to the entry in the game's data file (the game has no name text for mutations).</param>
/// <param name="StatModifiers">Stat changes the entry gives (str, dex, con, int, spd, cha, lck).</param>
/// <param name="Tags">Tags such as common, animal, birth_defect.</param>
public sealed record MutationInfo(
    MutationGroup Group,
    int Index,
    string? Label,
    string? Description,
    MutationKind Kind,
    IReadOnlyDictionary<StatKind, int> StatModifiers,
    IReadOnlyList<string> Tags,
    IReadOnlyList<string> Passives);

public sealed record AbilityInfo(string Id, string Name, string? Description, string? Class, string? VariantOf);

public sealed record PassiveInfo(string Id, string Name, string? Class, bool IsDisorder, IReadOnlyDictionary<int, string> DescriptionByLevel)
{
    public string? Describe(int level) => DescriptionByLevel.TryGetValue(level, out var d) ? d
        : DescriptionByLevel.TryGetValue(0, out var any) ? any : null;
}

public sealed record ItemInfo(string Id, string Name, string? Description, string? Slot);

/// <summary>
/// Names and descriptions read from the user's own game installation. Every lookup returns null when the
/// game data is unavailable or has no entry, so callers can show the raw id instead of inventing text.
/// </summary>
public interface IGameCatalog
{
    bool IsAvailable { get; }

    /// <summary>Why the catalog is empty, or null if it loaded.</summary>
    string? UnavailableReason { get; }

    string? Language { get; }

    string? ClassName(string classId);
    AbilityInfo? Ability(string id);
    PassiveInfo? Passive(string id);
    ItemInfo? Item(string id);
    MutationInfo? Mutation(MutationGroup group, int index);
}

/// <summary>Catalog used when no game installation is available.</summary>
public sealed class EmptyGameCatalog(string reason) : IGameCatalog
{
    public bool IsAvailable => false;
    public string? UnavailableReason { get; } = reason;
    public string? Language => null;
    public string? ClassName(string classId) => null;
    public AbilityInfo? Ability(string id) => null;
    public PassiveInfo? Passive(string id) => null;
    public ItemInfo? Item(string id) => null;
    public MutationInfo? Mutation(MutationGroup group, int index) => null;
}
