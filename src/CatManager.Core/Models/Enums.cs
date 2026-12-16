namespace CatManager.Core.Models;

/// <summary>Sex as stored in the cat record (u32). Values outside 0..2 are kept as raw numbers.</summary>
public enum Sex : uint
{
    Male = 0,
    Female = 1,
    /// <summary>The game's third sex ("Neutral"/"Ditto"); can take either role when breeding.</summary>
    Neutral = 2,
}

/// <summary>Cat life stage. Cats roll each night to advance; Old is followed by death of old age.</summary>
public enum Lifestage : uint
{
    Young = 0,
    Midage = 1,
    Old = 2,
}

/// <summary>
/// Status bit field (u64) of a cat record. Bit meanings from p0lymeric/mewgenics_analysis (cat.hexpat,
/// game 1.0.20695) and MewTree (game 1.1). Unnamed bits are preserved in the raw value.
/// </summary>
[Flags]
public enum CatStatusBits : ulong
{
    None = 0,
    /// <summary>Stayed in the house at least one night, or was sent to an NPC.</summary>
    Owned = 1UL << 0,
    /// <summary>Cannot be sent on adventures any more.</summary>
    Retired = 1UL << 1,
    Starving = 1UL << 2,
    /// <summary>Sent to the trash.</summary>
    Trashed = 1UL << 4,
    Dead = 1UL << 5,
    DiedOfOldAge = 1UL << 10,
    DonatedToDrBeanies = 1UL << 11,
    DonatedToButch = 1UL << 12,
    DonatedToTink = 1UL << 13,
    DonatedToTracy = 1UL << 14,
    DonatedToOrganGrinder = 1UL << 15,
    DonatedToFrank = 1UL << 16,
    DonatedToBabyJack = 1UL << 17,
    /// <summary>Died in battle (event deaths are not included).</summary>
    DiedInBattle = 1UL << 18,
    OnAdventure = 1UL << 19,

    AnyDonation = DonatedToDrBeanies | DonatedToButch | DonatedToTink | DonatedToTracy
                  | DonatedToOrganGrinder | DonatedToFrank | DonatedToBabyJack,
    KnownBits = Owned | Retired | Starving | Trashed | Dead | DiedOfOldAge | AnyDonation | DiedInBattle | OnAdventure,
}

/// <summary>Where a cat is, derived from the save (see <see cref="CatStatusResolver"/>).</summary>
public enum CatStatus
{
    /// <summary>Listed in <c>files/house_state</c>.</summary>
    InHouse,
    /// <summary>In the current adventure party (<c>files/adventure_state</c>) or flagged OnAdventure.</summary>
    OnAdventure,
    /// <summary>Dead flag set.</summary>
    Dead,
    /// <summary>Given to an NPC.</summary>
    Departed,
    /// <summary>Not in the house, not dead, no known departure: the save does not say where it went.</summary>
    Unknown,
}

/// <summary>Who a departed cat was given to (status flag bits 11..17).</summary>
public enum DepartureRecipient
{
    DrBeanies,
    Butch,
    Tink,
    Tracy,
    OrganGrinder,
    Frank,
    BabyJack,
}

/// <summary>How a dead cat died, as far as the save records it.</summary>
public enum DeathCause
{
    /// <summary>Dead, but the save does not record why (e.g. event deaths).</summary>
    NotRecorded,
    OldAge,
    Battle,
}

/// <summary>The fourteen body part slots of the cat record, in record order.</summary>
public enum BodyPartSlot
{
    Body,
    Head,
    Tail,
    Leg1,
    Leg2,
    Arm1,
    Arm2,
    LeftEye,
    RightEye,
    LeftEyebrow,
    RightEyebrow,
    LeftEar,
    RightEar,
    Mouth,
}

/// <summary>Equipment slots in record order.</summary>
public enum EquipmentSlot
{
    Head,
    Face,
    Neck,
    Weapon,
    Trinket,
}

/// <summary>The seven core stats, in record order.</summary>
public enum StatKind
{
    Strength,
    Dexterity,
    Constitution,
    Intelligence,
    Speed,
    Charisma,
    Luck,
}
