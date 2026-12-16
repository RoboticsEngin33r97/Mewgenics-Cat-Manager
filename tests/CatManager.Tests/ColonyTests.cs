using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CatManager.Core.Models;
using CatManager.Core.Save;
using CatManager.Parser.Tests.Support;
using CatManager.SaveParser.Records;

namespace CatManager.Tests;

internal sealed class FakeMetadata : ICatMetadataLookup
{
    public HashSet<CatId> Favorites { get; } = [];
    public Dictionary<CatId, string[]> Tags { get; } = [];
    public bool IsFavorite(CatId id) => Favorites.Contains(id);
    public IReadOnlyCollection<string> TagsOf(CatId id) => Tags.TryGetValue(id, out var t) ? t : [];
}

/// <summary>
/// Pedigree used below (ids):
///   1 × 2 → 3, 4      (1, 2 founders)
///   3 × 5 → 6         (5 founder)
///   6 × 4 → 7         (7 is inbred: parents share 1 and 2)
///   8: cat with no pedigree entry (parentage unknown)
///   9: pedigree-only ancestor without a cat record, parent of 10
/// </summary>
public class ColonyTests
{
    internal static CatRecord Cat(long id, Action<CatRecordBuilder>? setup = null)
    {
        var b = new CatRecordBuilder { Name = $"Cat{id}", Rival = -1, Lover = -1 };
        setup?.Invoke(b);
        var (data, framing) = CatBlobDecoder.Decode(CatRecordBuilder.Compress(b.Build()));
        return CatRecordReader.Read(new CatId(id), data, framing);
    }

    private static PedigreeEntry P(long child, long? a, long? b) =>
        new(new CatId(child), a is null ? null : new CatId(a.Value), b is null ? null : new CatId(b.Value), 0);

    internal static SaveSnapshot Snapshot(IEnumerable<CatRecord> cats, IEnumerable<PedigreeEntry> pedigree, IEnumerable<HouseAssignment>? house = null)
    {
        var entries = pedigree.ToDictionary(e => e.Child);
        return new SaveSnapshot
        {
            File = new SaveFileInfo("test.sav", 0, DateTimeOffset.UnixEpoch, ""),
            Version = new GameVersionInfo("1.1", null, [19], null, 0, 5, true),
            ReadAtUtc = DateTimeOffset.UnixEpoch,
            CurrentDay = 30,
            Cats = cats.ToDictionary(c => c.Id),
            Pedigree = new PedigreeData(entries, [], new HashSet<CatId>()),
            House = house?.ToList() ?? [],
            Adventure = null,
            Furniture = [],
            Properties = new Dictionary<string, SaveProperty>(),
            Issues = [],
        };
    }

    internal static ColonyModel Colony(IGameCatalog? catalog = null)
    {
        var cats = new[]
        {
            Cat(1, b => { b.Sex = 0; b.Collar = "Fighter"; b.Heritable = [7, 7, 7, 3, 3, 3, 3]; }),
            Cat(2, b => { b.Sex = 1; b.Collar = "Mage"; b.Disorders = [("None", 1), ("None", 1)]; }),
            Cat(3, b => { b.Flags = (ulong)(CatStatusBits.Owned | CatStatusBits.Dead); }),
            Cat(4, b => b.Flags = (ulong)(CatStatusBits.Owned | CatStatusBits.DonatedToTink)),
            Cat(5),
            Cat(6, b => b.Accessible = ["Surf", "None", "None", "None"]),
            Cat(7, b => { b.Name = "Inbred One"; b.Coi = 0.375; }),
            Cat(8),
            Cat(10),
        };
        var pedigree = new[] { P(1, null, null), P(2, null, null), P(3, 1, 2), P(4, 1, 2), P(5, null, null), P(6, 3, 5), P(7, 6, 4), P(9, null, null), P(10, 9, null) };
        var house = new[] { new HouseAssignment(new CatId(7), "Floor1_Large", 0, 0, 0) };
        return ColonyModel.Build(Snapshot(cats, pedigree, house), catalog ?? new EmptyGameCatalog("test"));
    }

    private static CatId Id(long v) => new(v);

    [Fact]
    public void Generation_comes_from_recorded_parents()
    {
        var g = Colony().Graph;
        Assert.Equal(0, g.GenerationOf(Id(1)));
        Assert.Equal(1, g.GenerationOf(Id(3)));
        Assert.Equal(2, g.GenerationOf(Id(6)));
        Assert.Equal(3, g.GenerationOf(Id(7)));
        Assert.Null(g.GenerationOf(Id(8)));
        Assert.Equal(1, g.GenerationOf(Id(10)));
    }

    [Fact]
    public void Unknown_parentage_is_not_a_founder()
    {
        var g = Colony().Graph;
        Assert.True(g.IsFounder(Id(1)));
        Assert.False(g.HasPedigree(Id(8)));
        Assert.False(g.IsFounder(Id(8)));
        Assert.Empty(g.ParentsOf(Id(8)));
    }

    [Fact]
    public void Ancestors_descendants_and_siblings()
    {
        var g = Colony().Graph;
        Assert.Equal([1, 2, 3, 4, 5, 6], g.AncestorsOf(Id(7)).Select(i => i.Value).Order());
        Assert.Equal([3, 4, 6, 7], g.DescendantsOf(Id(1)).Select(i => i.Value).Order());
        Assert.Equal([4], g.SiblingsOf(Id(3)).Select(i => i.Value));
        Assert.Equal(3, g.PedigreeDepth(Id(7)));
        Assert.Contains(Id(9), g.AncestorsOf(Id(10)));
    }

    [Fact]
    public void Graph_survives_a_cycle_in_corrupt_data()
    {
        var g = new PedigreeGraph(new PedigreeData(new Dictionary<CatId, PedigreeEntry>
        {
            [Id(1)] = P(1, 2, null),
            [Id(2)] = P(2, 1, null),
        }, [], new HashSet<CatId>()), [Id(1), Id(2)]);
        Assert.NotNull(g.GenerationOf(Id(1)));
        Assert.Equal([2], g.AncestorsOf(Id(1)).Select(i => i.Value));
    }

    [Fact]
    public void Overview_has_status_room_age_and_relations()
    {
        var c = Colony();
        var seven = c.Cats[Id(7)];
        Assert.Equal(CatStatus.InHouse, seven.Whereabouts.Status);
        Assert.Equal("Floor1_Large", seven.Whereabouts.Room);
        Assert.Equal(32, seven.AgeDays); // day 30, birthday -2
        Assert.Equal([6, 4], seven.Parents.Select(p => p.Value));
        Assert.Equal(CatStatus.Dead, c.Cats[Id(3)].Whereabouts.Status);
        Assert.Equal(CatStatus.Departed, c.Cats[Id(4)].Whereabouts.Status);
    }

    [Fact]
    public void Mutations_without_game_data_are_listed_with_unknown_kind_except_missing_parts()
    {
        var muts = Colony().Cats[Id(1)].Mutations;
        // Builder parts: one 301 entry and one -2 (missing) entry.
        Assert.Equal(2, muts.Count);
        Assert.Null(muts.Single(m => m.Index == 301).IsBirthDefect);
        Assert.True(muts.Single(m => m.Index == -2).IsBirthDefect);
    }

    private static List<long> Filter(CatFilterCriteria f, ICatMetadataLookup? meta = null)
    {
        var c = Colony();
        return c.Cats.Values.Where(x => CatFilter.Matches(x, f, c, meta)).Select(x => x.Id.Value).Order().ToList();
    }

    [Fact]
    public void Filter_none_keeps_everything() => Assert.Equal(9, Filter(CatFilterCriteria.None).Count);

    [Fact]
    public void Filter_by_name_class_sex_and_status()
    {
        Assert.Equal([7], Filter(new() { NameContains = "inbred" }));
        Assert.Equal([1], Filter(new() { Classes = new HashSet<string> { "Fighter" } }));
        Assert.Equal([1], Filter(new() { Sexes = new HashSet<Sex> { Sex.Male } }));
        Assert.Equal([3], Filter(new() { Statuses = new HashSet<CatStatus> { CatStatus.Dead } }));
    }

    [Fact]
    public void Filter_generation_excludes_unknown_generation()
    {
        Assert.Equal([1, 2, 5], Filter(new() { MaxGeneration = 0 }));
        Assert.DoesNotContain(8L, Filter(new() { MinGeneration = 0 }));
    }

    [Fact]
    public void Filter_by_stats_and_inbreeding()
    {
        Assert.Equal([1], Filter(new() { MinBaseStats = new Dictionary<StatKind, int> { [StatKind.Strength] = 7, [StatKind.Constitution] = 6 } }));
        Assert.Equal([7], Filter(new() { MinInbreeding = 0.25 }));
        Assert.DoesNotContain(7L, Filter(new() { MaxInbreeding = 0.2 }));
    }

    [Fact]
    public void Filter_by_traits()
    {
        Assert.Equal([6], Filter(new() { AbilityContains = "surf" }));
        Assert.DoesNotContain(2L, Filter(new() { HasDisorder = true }));
        Assert.Equal([2], Filter(new() { HasDisorder = false }));
        Assert.Equal(9, Filter(new() { PassiveContains = "hotblooded" }).Count);
        Assert.Empty(Filter(new() { PassiveContains = "nonexistent" }));
    }

    [Fact]
    public void Filter_by_relation()
    {
        Assert.Equal([1, 2, 3, 4, 5, 6], Filter(new() { Relation = new CatRelationFilter(RelationKind.AncestorOf, Id(7)) }));
        Assert.Equal([3, 4, 6, 7], Filter(new() { Relation = new CatRelationFilter(RelationKind.DescendantOf, Id(1)) }));
        Assert.Equal([4, 6], Filter(new() { Relation = new CatRelationFilter(RelationKind.ParentOf, Id(7)) }));
        Assert.Equal([3, 4], Filter(new() { Relation = new CatRelationFilter(RelationKind.ChildOf, Id(2)) }));
    }

    [Fact]
    public void Filter_by_user_metadata()
    {
        var meta = new FakeMetadata();
        meta.Favorites.Add(Id(5));
        meta.Tags[Id(6)] = ["Breeder"];
        Assert.Equal([5], Filter(new() { FavoritesOnly = true }, meta));
        Assert.Equal([6], Filter(new() { Tag = "breeder" }, meta));
        Assert.Empty(Filter(new() { FavoritesOnly = true }));
    }

    [Theory]
    [InlineData(0.0, InbreedingCategory.NotInbred)]
    [InlineData(0.0999, InbreedingCategory.NotInbred)]
    [InlineData(0.10, InbreedingCategory.SlightlyInbred)]
    [InlineData(0.25, InbreedingCategory.ModeratelyInbred)]
    [InlineData(0.5, InbreedingCategory.HighlyInbred)]
    [InlineData(0.81, InbreedingCategory.ExtremelyInbred)]
    public void Inbreeding_labels(double coi, InbreedingCategory expected) => Assert.Equal(expected, Descriptors.Inbreeding(coi));
}
