using CatManager.Core.Models;

namespace CatManager.Core.Colony;

/// <summary>Whether a cat can still go out: not retired, retired (no more adventures) or Super Retired (no more fights at all).</summary>
public enum RetirementStatus
{
    /// <summary>Can still go on adventures.</summary>
    No,

    /// <summary>Came back from an adventure: cannot go on another, but can defend the house against a House Boss.</summary>
    Retired,

    /// <summary>Beat a House Boss: cannot defend the house again; can still breed.</summary>
    SuperRetired,
}

/// <summary>
/// A cat's retirement and the crown the game puts on its head for it (swfs/catparts.swf <c>housecrown</c>).
/// <list type="bullet">
/// <item>Retired: status bit 1 (VERIFIED, MewTree and p0lymeric). "Cats that have already been on an adventure are retired"
/// (Tink, NPC_POPUP_HOUSE_INTRO_9).</item>
/// <item>Super Retired: a non-empty <c>house_boss_kills</c> list. TESTED on one campaign: empty for every cat before the first
/// House Boss, one entry for exactly the four cats that won it. The rule (no more house defence, still breeds) is Butch's
/// dialogue after the first House Boss (DOCUMENTED).</item>
/// <item>Crown: the clip has 32 frames, 16 crowns and the same 16 with a red flame (seen by drawing them). The wiki (Stats, via
/// "Retired", last edited 11 Dec 2026) says the crown's colour follows the act beaten and its size the chapter, a Super
/// Retired cat's crown burns, and a cat that never retired first wears the small bronze one. Which frame goes with which
/// act and chapter is ESTIMATED from the frames: rows of four by act (frame 0 alone for act 0, then bronze, silver, gold),
/// sizes by chapter within a row.</item>
/// </list>
/// </summary>
public static class Retirement
{
    /// <summary>Frames of one set of crowns; the burning set follows.</summary>
    public const int CrownsPerSet = 16;

    public static RetirementStatus Of(CatRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (record.Progress.HouseBossKills.Count > 0)
        {
            return RetirementStatus.SuperRetired;
        }

        return record.Flags.HasFlag(CatStatusBits.Retired) ? RetirementStatus.Retired : RetirementStatus.No;
    }

    public static string Label(RetirementStatus status) => status switch
    {
        RetirementStatus.SuperRetired => "Super Retired",
        RetirementStatus.Retired => "Retired",
        _ => "No",
    };

    public static string Explain(RetirementStatus status) => status switch
    {
        RetirementStatus.SuperRetired => "Super Retired: beat a House Boss; cannot defend the house again, can still breed",
        RetirementStatus.Retired => "Retired: cannot go on adventures any more, can defend the house against a House Boss",
        _ => "Not retired: can go on adventures",
    };

    /// <summary>
    /// The 0-based frame of the game's crown clip for this cat (ESTIMATED, see the class remarks), or null for a cat that is
    /// not retired. Act 0, or no progress stored: frame 0 (the small bronze crown). Acts 1 to 3: row 4 × act, the chapter
    /// (1–4) picking the size. Super Retired: the same crown in the burning set.
    /// </summary>
    public static int? CrownFrame(CatRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var status = Of(record);
        if (status == RetirementStatus.No)
        {
            return null;
        }

        var act = record.Progress.CompletedAct;
        var chapter = record.Progress.CompletedChapter;
        var frame = act is >= 1 and <= 3 ? act * 4 + Math.Clamp(chapter - 1, 0, 3) : 0;
        return frame + (status == RetirementStatus.SuperRetired ? CrownsPerSet : 0);
    }
}
