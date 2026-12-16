using CatManager.Core.Models;
using CatManager.Core.Save;

namespace CatManager.SaveParser;

/// <summary>
/// Consistency checks on a parsed cat. A failed check is reported as a warning, never "fixed".
/// Several checks mirror the assertions in p0lymeric/mewgenics_analysis (dumped_save.py).
/// </summary>
public static class CatRecordValidator
{
    /// <summary>Stat debuffs per injury slot (str, dex, con, int, spd, cha, lck), from the game's injuries.gon.</summary>
    private static readonly int[][] InjuryDebuffs =
    [
        [-1, 0, 0, 0, 0, 0, 0], [0, -1, 0, 0, 0, 0, 0], [0, 0, -1, 0, 0, 0, 0], [0, 0, 0, -1, 0, 0, 0],
        [0, 0, 0, 0, 0, -1, 0], [0, 0, 0, 0, -1, 0, 0], [0, 0, 0, 0, 0, 0, -1], [0, 0, 0, 0, 0, -1, -1],
        [-1, -1, 0, 0, 0, 0, 0], [0, 0, -1, -1, 0, 0, 0], [0, 0, 0, 0, 0, 0, -2], [0, 0, -1, 0, 0, 0, 0],
        [0, 0, 0, 0, 0, 0, 0], [0, 0, 0, 0, 0, 0, 0], [0, 0, 0, 0, 0, 0, 0], [0, 0, 0, 0, 0, 0, 0],
    ];

    /// <param name="pedigree">Parsed pedigree, or null when it could not be read (pedigree checks are then skipped).</param>
    public static IEnumerable<ParseIssue> Validate(CatRecord cat, PedigreeData? pedigree)
    {
        ArgumentNullException.ThrowIfNull(cat);
        var key = cat.Id.ToString();
        ParseIssue W(string msg) => new(ParseSeverity.Warning, "cat", key, msg);

        if (cat.RawSex > (uint)Sex.Neutral)
        {
            yield return W($"unknown sex value {cat.RawSex}");
        }

        if (cat.RawSex != cat.RawSexDuplicate)
        {
            yield return W($"sex ({cat.RawSex}) and its duplicate ({cat.RawSexDuplicate}) differ");
        }

        var unknownBits = (ulong)cat.Flags & ~(ulong)CatStatusBits.KnownBits;
        if (unknownBits != 0)
        {
            yield return W($"unknown status bits set: 0x{unknownBits:X}");
        }

        if (cat.Flags.HasFlag(CatStatusBits.Dead) != cat.Campaign.Dead)
        {
            yield return W("dead status flag and campaign dead flag disagree");
        }

        if (cat.RawLifestage > (uint)Lifestage.Old)
        {
            yield return W($"unknown lifestage {cat.RawLifestage}");
        }

        if (cat.Unknown.Unknown2String != "None" || cat.Unknown.Unknown3 != 1)
        {
            yield return W($"unknown_2/unknown_3 = ('{cat.Unknown.Unknown2String}', {cat.Unknown.Unknown3}), expected ('None', 1)");
        }

        foreach (var kind in Enum.GetValues<StatKind>())
        {
            var v = cat.Stats.Heritable[kind];
            if (v is < 3 or > 7)
            {
                yield return W($"heritable {kind} = {v} is outside the range seen so far (3..7)");
            }
        }

        for (var s = 0; s < StatBlock.Count; s++)
        {
            var predicted = 0;
            for (var i = 0; i < InjuryDebuffs.Length && i < cat.Injuries.Counts.Count; i++)
            {
                predicted += InjuryDebuffs[i][s] * cat.Injuries.Counts[i];
            }

            var actual = cat.Stats.Injuries[(StatKind)s];
            if (actual != predicted)
            {
                yield return W($"injury stat delta for {(StatKind)s} is {actual}, injury counters predict {predicted}");
            }
        }

        if (pedigree is null)
        {
            yield break;
        }

        if (!pedigree.Entries.TryGetValue(cat.Id, out var entry))
        {
            yield return W("cat has no entry in files/pedigree");
        }
        else if (Math.Abs(entry.CoefficientOfInbreeding - cat.CoefficientOfInbreeding) > 1e-12)
        {
            yield return W($"COI on the cat ({cat.CoefficientOfInbreeding}) differs from files/pedigree ({entry.CoefficientOfInbreeding})");
        }
    }
}
