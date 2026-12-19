using CatManager.Core.Models;
using CatManager.Core.Save;
using CatManager.SaveParser.Binary;

namespace CatManager.SaveParser.Records;

/// <summary>
/// Reads <c>files/pedigree</c>: three parallel-hashmap dumps (phmap raw_hash_set) back to back.
/// Layout per map: u64 version (0xFFFFFFFFFFFFFFF5), u64 size, u64 capacity, capacity control bytes,
/// 1 end marker, 16 cloned control bytes, capacity slots, u64 growth_left.
/// A slot is filled only when its control byte is ≤ 0x7F; other slots hold stale memory and are never read.
/// Sources: p0lymeric/mewgenics_analysis files_pedigree.hexpat (MIT), MewTree mewsave.py (MIT).
/// </summary>
public static class PedigreeReader
{
    public const ulong SupportedMapVersion = 0xFFFFFFFFFFFFFFF5;
    private const int MaxCapacity = 1 << 24;

    /// <summary>Reads the three pedigree maps (child → parents and COI, parent pair → COI, accessible cats); inconsistencies are added to <paramref name="issues"/>.</summary>
    public static PedigreeData Read(byte[] data, ICollection<ParseIssue> issues)
    {
        ArgumentNullException.ThrowIfNull(issues);
        var r = new SaveByteReader(data);

        var entries = new Dictionary<CatId, PedigreeEntry>();
        ReadMap(r, "pedigree.child_to_parents", 32, issues, (rr, f) =>
        {
            var child = new CatId(rr.ReadInt64(f));
            var a = CatId.FromRaw(rr.ReadInt64(f));
            var b = CatId.FromRaw(rr.ReadInt64(f));
            var coi = rr.ReadDouble(f);
            if (!entries.TryAdd(child, new PedigreeEntry(child, a, b, coi)))
            {
                issues.Add(new ParseIssue(ParseSeverity.Warning, "pedigree", child.ToString(), "duplicate child entry; first kept"));
            }
        });

        var memo = new List<ParentPairCoi>();
        ReadMap(r, "pedigree.parents_to_coi", 24, issues, (rr, f) =>
            memo.Add(new ParentPairCoi(new CatId(rr.ReadInt64(f)), new CatId(rr.ReadInt64(f)), rr.ReadDouble(f))));

        var accessible = new HashSet<CatId>();
        ReadMap(r, "pedigree.accessible_cats", 8, issues, (rr, f) => accessible.Add(new CatId(rr.ReadInt64(f))));

        if (!r.AtEnd)
        {
            issues.Add(new ParseIssue(ParseSeverity.Warning, "pedigree", null, $"{r.Remaining} bytes after the third map were not interpreted"));
        }

        return new PedigreeData(entries, memo, accessible);
    }

    private static void ReadMap(SaveByteReader r, string name, int slotSize, ICollection<ParseIssue> issues, Action<SaveByteReader, string> readSlot)
    {
        var start = r.Position;
        var version = r.ReadUInt64(name + ".version");
        if (version != SupportedMapVersion)
        {
            throw new SaveFormatException(name + ".version", start, $"unsupported map version 0x{version:X}");
        }

        var size = r.ReadUInt64(name + ".size");
        var capAt = r.Position;
        var capacity = r.ReadUInt64(name + ".capacity");
        if (capacity > MaxCapacity || (capacity != 0 && ((capacity + 1) & capacity) != 0))
        {
            throw new SaveFormatException(name + ".capacity", capAt, $"capacity {capacity} is not 2^n-1");
        }

        var cap = (int)capacity;
        var control = r.ReadBytes(cap, name + ".control");
        r.Skip(1 + 16, name + ".control_tail");
        var slots = new SaveByteReader(r.ReadBytes(cap * slotSize, name + ".slots"));

        var filled = 0;
        for (var i = 0; i < cap; i++)
        {
            if (control[i] <= 0x7F)
            {
                slots.Seek(i * slotSize);
                readSlot(slots, name + ".slot");
                filled++;
            }
        }

        _ = r.ReadUInt64(name + ".growth_left");
        if ((ulong)filled != size)
        {
            issues.Add(new ParseIssue(ParseSeverity.Warning, "pedigree", name, $"map says {size} entries, {filled} occupied slots found"));
        }
    }
}
