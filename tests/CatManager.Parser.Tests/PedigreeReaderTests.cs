using CatManager.Core.Models;
using CatManager.Core.Save;
using CatManager.Parser.Tests.Support;
using CatManager.SaveParser.Binary;
using CatManager.SaveParser.Records;

namespace CatManager.Parser.Tests;

public class PedigreeReaderTests
{
    private const ulong MapVersion = 0xFFFFFFFFFFFFFFF5;

    /// <summary>One phmap dump with capacity 7; <paramref name="slots"/> maps slot index to slot bytes.</summary>
    private static void Map(LeWriter w, int slotSize, IReadOnlyDictionary<int, byte[]> slots, ulong? declaredSize = null, ulong capacity = 7)
    {
        w.U64(MapVersion).U64(declaredSize ?? (ulong)slots.Count).U64(capacity);
        for (var i = 0; i < (int)capacity; i++)
        {
            w.U8(slots.ContainsKey(i) ? (byte)0x12 : (byte)0x80);
        }

        w.U8(0xFF);
        for (var i = 0; i < 16; i++)
        {
            w.U8(0x80);
        }

        for (var i = 0; i < (int)capacity; i++)
        {
            // Empty slots hold stale memory in real saves: fill them with junk that must be ignored.
            w.Bytes(slots.TryGetValue(i, out var s) ? s : Enumerable.Repeat((byte)0xAB, slotSize).ToArray());
        }

        w.U64(3);
    }

    private static byte[] Child(long child, long a, long b, double coi) => new LeWriter().I64(child).I64(a).I64(b).F64(coi).ToArray();

    private static byte[] Build(Dictionary<int, byte[]> children, ulong? declared = null)
    {
        var w = new LeWriter();
        Map(w, 32, children, declared);
        Map(w, 24, new Dictionary<int, byte[]> { [0] = new LeWriter().I64(1).I64(2).F64(0.25).ToArray() });
        Map(w, 8, new Dictionary<int, byte[]> { [5] = new LeWriter().I64(3).ToArray() });
        return w.ToArray();
    }

    [Fact]
    public void Reads_only_occupied_slots_and_maps_minus_one_to_no_parent()
    {
        var issues = new List<ParseIssue>();
        var p = PedigreeReader.Read(Build(new() { [1] = Child(1, -1, -1, 0), [4] = Child(3, 1, 2, 0.25) }), issues);

        Assert.Empty(issues);
        Assert.Equal(2, p.Entries.Count);
        Assert.True(p.Entries[new CatId(1)].IsFounder);
        var kit = p.Entries[new CatId(3)];
        Assert.Equal(new CatId(1), kit.ParentA);
        Assert.Equal(new CatId(2), kit.ParentB);
        Assert.Equal(0.25, kit.CoefficientOfInbreeding);
        Assert.Single(p.PairMemo);
        Assert.Contains(new CatId(3), p.AccessibleCats);
    }

    [Fact]
    public void Size_mismatch_is_reported_as_a_warning()
    {
        var issues = new List<ParseIssue>();
        PedigreeReader.Read(Build(new() { [1] = Child(1, -1, -1, 0) }, declared: 2), issues);
        Assert.Contains(issues, i => i.Severity == ParseSeverity.Warning && i.Message.Contains("2 entries", StringComparison.Ordinal));
    }

    [Fact]
    public void Wrong_map_version_is_rejected()
    {
        var bytes = Build(new() { [1] = Child(1, -1, -1, 0) });
        bytes[0] = 0;
        Assert.Throws<SaveFormatException>(() => PedigreeReader.Read(bytes, new List<ParseIssue>()));
    }

    [Fact]
    public void Capacity_that_is_not_two_to_the_n_minus_one_is_rejected()
    {
        var w = new LeWriter();
        Map(w, 32, new Dictionary<int, byte[]>(), capacity: 6);
        Assert.Throws<SaveFormatException>(() => PedigreeReader.Read(w.ToArray(), new List<ParseIssue>()));
    }
}
