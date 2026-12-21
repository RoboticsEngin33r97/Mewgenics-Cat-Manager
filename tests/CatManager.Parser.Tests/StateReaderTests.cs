using CatManager.Core.Models;
using CatManager.Parser.Tests.Support;
using CatManager.SaveParser.Binary;
using CatManager.SaveParser.Records;

namespace CatManager.Parser.Tests;

public class StateReaderTests
{
    [Fact]
    public void House_state_lists_cats_with_their_rooms()
    {
        var bytes = new LeWriter().U32(0).U32(2)
            .I64(23).Str("Floor1_Large").F64(1).F64(2).F64(3)
            .I64(24).Str("Attic").F64(0).F64(0).F64(0).ToArray();
        var (version, cats) = HouseStateReader.Read(bytes);
        Assert.Equal(0u, version);
        Assert.Equal(["Floor1_Large", "Attic"], cats.Select(c => c.Room));
        Assert.Equal(new CatId(24), cats[1].Cat);
    }

    [Fact]
    public void Unlocks_are_lists_of_ids_with_classes_first_and_bosses_fifth()
    {
        var w = new LeWriter().U32(3).U64(2).Str("Fighter").Str("Medic").U64(0).U64(0).U64(0).U64(2).Str("queenhippo").Str("gambit").U64(0).U64(0);
        var unlocks = UnlocksReader.Read(w.ToArray());
        Assert.Equal(7, unlocks.Lists.Count);
        Assert.Equal(["Fighter", "Medic"], unlocks.Classes);
        Assert.Equal(["queenhippo", "gambit"], unlocks.Bosses);
        Assert.Throws<SaveFormatException>(() => UnlocksReader.Read(new LeWriter().U32(2).ToArray()));
    }

    [Fact]
    public void House_state_with_unknown_version_is_rejected()
    {
        Assert.Throws<SaveFormatException>(() => HouseStateReader.Read(new LeWriter().U32(1).U32(0).ToArray()));
    }

    [Fact]
    public void Adventure_state_reads_the_party_and_counts_the_rest()
    {
        var bytes = new LeWriter().U32(5).U64(2).I64(57).I64(54).Str("Hunter").ToArray();
        var party = AdventureStateReader.Read(bytes);
        Assert.Equal([new CatId(57), new CatId(54)], party.Members);
        Assert.Equal(14, party.UninterpretedBytes);
    }

    [Fact]
    public void Furniture_row_is_decoded()
    {
        var bytes = new LeWriter().U32(1).Str("object_box").Str("").Str("Floor1_Large").I32(-7).I32(-11).I32(0).I32(1).I32(1).ToArray();
        var f = FurnitureReader.Read(1, bytes);
        Assert.Equal("object_box", f.FurnitureId);
        Assert.Equal("Floor1_Large", f.Room);
        Assert.Equal((-7, -11), (f.X, f.Y));
        Assert.Equal([0, 1, 1], f.TrailingValues);
    }
}
