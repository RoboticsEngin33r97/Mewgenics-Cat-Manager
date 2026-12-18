namespace CatManager.Core.Models;

/// <summary>
/// One body part as stored (5 × s32). Part index semantics (game data files data/mutations/*.gon):
/// indices below 300 are ordinary parts; 300 and above are entries of the mutation tables, which hold
/// mutations, birth defects (700+, tagged birth_defect) and special sets (900); -2 is a missing part.
/// Which of these an index is can only be told with the game data (IGameCatalog).
/// Field names after <see cref="PartIndex"/> are not yet verified.
/// </summary>
public sealed record BodyPart(BodyPartSlot Slot, int PartIndex, int TextureIndex, int ScarIndex, int Unknown1, int Unknown2)
{
    public const int MutationThreshold = 300;
    public const int MissingPartIndex = -2;

    public bool IsMutationTableEntry => PartIndex >= MutationThreshold || IsMissing;
    public bool IsMissing => PartIndex == MissingPartIndex;
}

/// <summary>Appearance and voice data of a cat.</summary>
public sealed record CatAppearance(
    int FurTextureIndex,
    int PaletteIndex,
    int CollarPaletteIndex,
    IReadOnlyList<BodyPart> Parts,
    int Unknown0,
    int Unknown1,
    string Voice,
    double VoicePitch)
{
    public BodyPart this[BodyPartSlot slot] => Parts[(int)slot];

    /// <summary>The items to draw on the cat; null draws none. Not read from the appearance block: the app fills it from the equipment.</summary>
    public WornItems? Worn { get; init; }
}

/// <summary>
/// The pictures of the items a cat wears, to draw on it: per slot the 1-based frame of the slot's clips in
/// swfs/catparts.swf (data/items/*.gon <c>frame</c>); 0 when nothing (or nothing drawable) is worn.
/// </summary>
public sealed record WornItems(int Head, int Face, int Neck, int Weapon, int Trinket)
{
    public static WornItems None { get; } = new(0, 0, 0, 0, 0);

    public bool IsEmpty => this == None;
}

/// <summary>A passive or disorder slot: id of the passive and its level (1 base, 2 upgraded "+").</summary>
public sealed record PassiveSlot(string Id, int Level);

/// <summary>Active abilities exactly as stored (string ids, "None" for an empty slot).</summary>
/// <param name="Basic">Two basic actives: movement and basic attack.</param>
/// <param name="Accessible">The four usable active slots (includes inherited ones).</param>
/// <param name="Inherited">Copy of actives originally inherited from parents.</param>
public sealed record CatAbilities(
    IReadOnlyList<string> Basic,
    IReadOnlyList<string> Accessible,
    IReadOnlyList<string> Inherited,
    IReadOnlyList<PassiveSlot> Passives,
    IReadOnlyList<PassiveSlot> DisorderSlots)
{
    public const string EmptySlot = "None";

    public static bool IsEmpty(string id) => string.IsNullOrEmpty(id) || id == EmptySlot;
}

/// <summary>One equipment slot. <see cref="Item"/> is null when nothing is worn.</summary>
public sealed record EquipmentSlotState(EquipmentSlot Slot, uint FormatVersion, EquipmentItem? Item);

/// <summary>A worn item. Unknown fields are kept raw for later analysis.</summary>
public sealed record EquipmentItem(
    string Id,
    string AuxString,
    int UsesLeft,
    int Unknown2,
    int Unknown3,
    int Unknown4,
    byte Unknown5,
    byte TimesTakenOnAdventure);

/// <summary>Personality and relationships. Rolled at creation; not inherited.</summary>
public sealed record CatPersonality(
    double Libido,
    double Sexuality,
    CatId? Lover,
    double LoverAffinity,
    double Aggression,
    CatId? Rival,
    double RivalAffinity,
    double Fertility);

/// <summary>A temporary stat modifier from an event (next battle only).</summary>
public sealed record StatModifier(string Expression, uint BattlesRemaining);

/// <summary>Adventure state carried between battles.</summary>
/// <param name="RawHp">HP as stored. <see cref="UnsetHp"/> (0x3FFFFFFF) is written for cats without current HP.</param>
public sealed record CampaignState(int RawHp, bool Dead, bool Unknown0, int Unknown1, IReadOnlyList<StatModifier> EventStatModifiers)
{
    /// <summary>Sentinel seen on save 1.1 for cats that have no current HP (not on an adventure).</summary>
    public const int UnsetHp = 0x3FFFFFFF;

    /// <summary>Current HP, or null when the game has not set it.</summary>
    public int? Hp => RawHp == UnsetHp ? null : RawHp;
}

/// <summary>Injury counters, index-aligned with the game's injuries.gon (16 slots, last 4 unused).</summary>
public sealed record CatInjuries(IReadOnlyList<int> Counts)
{
    public static readonly IReadOnlyList<string> Names =
    [
        "broken_paw", "torn_tendon", "broken_rib", "concussion", "disfigured", "broken_leg", "jinxed",
        "immolated", "exsanguinated", "poisoned", "cursed", "radiated", "unused_12", "unused_13", "unused_14", "unused_15",
    ];

    public int Total => Counts.Sum();
}

/// <summary>Campaign progress stored on the cat.</summary>
public sealed record CatProgress(
    IReadOnlyList<byte> HouseBossKills,
    ulong ClearedZonesBits,
    byte CompletedAct,
    byte CompletedChapter,
    byte CompletedDifficulty);

/// <summary>Fields whose meaning is not known. Kept so nothing read from the save is discarded.</summary>
public sealed record CatUnknownFields(string Unknown2String, uint Unknown3);
