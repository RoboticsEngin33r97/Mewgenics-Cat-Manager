using CatManager.Breeding.Inheritance;
using CatManager.Breeding.Rooms;
using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CatManager.Core.Models;
using CatManager.Core.Save;
using CatManager.SaveParser;
using CatManager.Tests.Support;

namespace CatManager.Tests;

/// <summary>A catalog with only furniture and disorder pools, for room and pool tests.</summary>
internal sealed class FurnitureCatalog(Dictionary<string, FurnitureInfo> furniture, Dictionary<string, IReadOnlyList<string>>? pools = null) : IGameCatalog
{
    public bool IsAvailable => true;
    public string? UnavailableReason => null;
    public string? Language => "en";
    public string? ClassName(string classId) => null;
    public AbilityInfo? Ability(string id) => null;
    public PassiveInfo? Passive(string id) => null;
    public ItemInfo? Item(string id) => null;
    public MutationInfo? Mutation(MutationGroup group, int index) => null;
    public FurnitureInfo? Furniture(string id) => furniture.GetValueOrDefault(id);
    public IReadOnlyList<string>? DisorderPool(string name) => pools?.GetValueOrDefault(name);

    public static FurnitureInfo Piece(string id, int stimulation = 0, int comfort = 0, int appeal = 0, bool suppress = false) =>
        new(id, id, null, true, false,
            new Dictionary<RoomStat, int> { [RoomStat.Stimulation] = stimulation, [RoomStat.Comfort] = comfort, [RoomStat.Appeal] = appeal },
            suppress ? new Dictionary<string, double> { ["BreedSuppression"] = 1 } : []);
}

public sealed class RoomAndPoolTests
{
    private static FurniturePlacement Place(long key, string id, string room, params int[] trailing) =>
        new(key, 1, id, "", room, 0, 0, trailing.Length == 0 ? [(int)key, 1, 1] : trailing);

    private static HouseAssignment In(long cat, string room) => new(new CatId(cat), room, 0, 0, 0);

    private static readonly FurnitureCatalog Catalog = new(new()
    {
        ["tree"] = FurnitureCatalog.Piece("tree", stimulation: 1),
        ["desk"] = FurnitureCatalog.Piece("desk", stimulation: 3, comfort: -1),
        ["bed"] = FurnitureCatalog.Piece("bed", comfort: 1, appeal: 2),
        ["idol"] = FurnitureCatalog.Piece("idol", comfort: 5, suppress: true),
    });

    // ---- Rooms --------------------------------------------------------------------------------------------------

    [Fact]
    public void Room_stats_are_sums_of_the_furniture_in_the_room_and_appeal_is_house_wide()
    {
        var snap = ColonyTests.Snapshot([], [], [In(1, "Floor1_Large"), In(2, "Attic")]) with
        {
            Furniture = [Place(1, "tree", "Floor1_Large"), Place(2, "desk", "Floor1_Large"), Place(3, "bed", "Attic"), Place(4, "bed", "")],
        };
        var house = RoomCalculator.Compute(snap, Catalog);

        var f1 = house.Find("Floor1_Large")!;
        Assert.Equal(4, f1.Stimulation);
        Assert.Equal(-1, f1.Comfort);
        Assert.Equal("Left room", f1.DisplayName);
        Assert.Equal("Right room", Formatting.Room("Floor1_Small"));
        Assert.Equal("Left room, 2nd floor", Formatting.Room("Floor2_Large"));
        Assert.True(f1.IsComplete);
        Assert.Equal(1, house.Find("Attic")!.Comfort);
        Assert.Equal(2, house.HouseAppeal); // the bed in storage does not count
        Assert.Equal(1, house.StoredFurniture);
        Assert.Same(f1, house.RoomOf(new CatId(1)));
    }

    [Fact]
    public void Crowding_lowers_comfort_by_one_per_cat_above_four()
    {
        var snap = ColonyTests.Snapshot([], [], Enumerable.Range(1, 7).Select(i => In(i, "Attic")));
        Assert.Equal(-3, RoomCalculator.Compute(snap, Catalog).Find("Attic")!.Comfort);
    }

    [Fact]
    public void Unknown_furniture_and_unrecognised_flags_are_reported_not_guessed()
    {
        var snap = ColonyTests.Snapshot([], []) with
        {
            Furniture = [Place(1, "mystery", "Attic"), Place(2, "tree", "Attic", 2, 2, 1), Place(3, "idol", "Attic")],
        };
        var attic = RoomCalculator.Compute(snap, Catalog).Find("Attic")!;
        Assert.Equal(["mystery"], attic.UnknownFurniture);
        Assert.Single(attic.UnrecognisedFlags);
        Assert.False(attic.IsComplete);
        Assert.True(attic.BreedingSuppressed);
        Assert.Equal(1, attic.Stimulation); // the unknown piece adds nothing it is not known to add
    }

    [Fact]
    public void Stimulation_evidence_pairs_kittens_with_their_parents_room_on_the_earlier_save()
    {
        var mom = ColonyTests.Cat(1, b => { b.Sex = 1; b.Heritable = [7, 3, 5, 5, 5, 5, 5]; });
        var dad = ColonyTests.Cat(2, b => { b.Sex = 0; b.Heritable = [4, 6, 5, 5, 5, 5, 5]; });
        var kit = ColonyTests.Cat(3, b => b.Heritable = [7, 6, 5, 5, 5, 5, 5]);
        var furniture = new[] { Place(1, "desk", "Floor1_Large") };
        var before = ColonyTests.Snapshot([mom, dad], [], [In(1, "Floor1_Large"), In(2, "Floor1_Large")]) with { CurrentDay = 4, Furniture = furniture };
        var after = ColonyTests.Snapshot([mom, dad, kit], [new PedigreeEntry(new CatId(3), new CatId(1), new CatId(2), 0)]) with { CurrentDay = 5, Furniture = furniture };

        var report = StimulationEvidence.Analyse([after, before], Catalog);

        var k = Assert.Single(report.Kittens);
        Assert.Equal(3, k.Stimulation);
        Assert.Equal("Floor1_Large", k.Room);
        Assert.Equal([true, true], k.HigherStatTaken);
        Assert.Equal(2, report.Stats.Trials);
        Assert.Equal(2, report.Stats.Observed);
        Assert.Equal(2 * BreedingRules.HigherStatChance(3), report.Stats.ExpectedByRule, 12);
        Assert.True(report.Stats.LogLikelihoodRatio > 0);
    }

    [RealSaveFact("steamcampaign01.sav")]
    public async Task Real_save_rooms_match_the_furniture_placed_in_them()
    {
        var path = GameInstall.Save("steamcampaign01.sav")!;
        var snap = await new SaveFileReader().ReadAsync(path);
        var gpak = GameInstall.Package;
        if (gpak is null)
        {
            return;
        }

        var catalog = CatManager.GameData.GameCatalog.Load(CatManager.GameData.GpakArchive.Open(gpak));
        var house = RoomCalculator.Compute(snap, catalog);
        Assert.All(house.Rooms, r => Assert.Empty(r.UnknownFurniture));
        Assert.Equal(snap.Furniture.Count(f => f.Room.Length > 0), house.Rooms.Sum(r => r.Furniture.Count));
        Assert.Equal(snap.House.Count, house.Rooms.Sum(r => r.Cats.Count));
    }

    // ---- Inbreeding disorder pool ---------------------------------------------------------------------------------

    private static HeritablePassive D(string id) => new(id, id, 1, false);

    private static ParentGenetics Parent(long id, params HeritablePassive[] disorders)
    {
        var parts = ParentGenetics.AllParts.ToDictionary(k => k, _ => new PartVersion(MutationGroup.Body, 10, PartKind.Ordinary, "o"));
        return new ParentGenetics(new CatId(id), $"Cat{id}", Sex.Female, new StatBlock(5, 5, 5, 5, 5, 5, 5), [], [], disorders, parts, 1);
    }

    [Fact]
    public void A_pool_entry_listed_twice_is_twice_as_likely()
    {
        var c = new BreedingConditions(0, 0.5, [D("X"), D("Y"), D("X")]);
        var p = InheritanceCalculator.Predict(Parent(1), Parent(2), c);
        Assert.Equal(0.14, p.InbreedingDisorderChance, 12);
        Assert.Equal(0.14 * 2 / 3, p.Disorders.Single(d => d.Id == "X").Chance, 12);
        Assert.Equal(0.14 / 3, p.Disorders.Single(d => d.Id == "Y").Chance, 12);
        Assert.All(p.Disorders, d => Assert.Equal(Origin.Random, d.Origin));
    }

    [Fact]
    public void A_pool_disorder_the_kitten_already_inherited_is_not_counted_twice()
    {
        var c = new BreedingConditions(0, 0, [D("D1")]);
        var p = InheritanceCalculator.Predict(Parent(1, D("D1")), Parent(2), c);
        // Inherited with 15 %; otherwise the 2 % inbreeding roll draws it.
        Assert.Equal(0.15 + 0.85 * 0.02, p.Disorders.Single().Chance, 12);
        Assert.Equal(1 - 0.85 * 0.98, p.AnyDisorderChance, 12);
    }

    [Fact]
    public void No_inbreeding_disorder_when_two_were_inherited()
    {
        var c = new BreedingConditions(0, 1, [D("Z")]);
        var p = InheritanceCalculator.Predict(Parent(1, D("A")), Parent(2, D("B")), c);
        // The roll needs fewer than two inherited: 1 − 0.15² of the time.
        Assert.Equal(0.34 * (1 - 0.15 * 0.15), p.InbreedingDisorderChance, 12);
        Assert.Equal(p.InbreedingDisorderChance, p.Disorders.Single(d => d.Id == "Z").Chance, 12);
    }

    [GameInstalledFact]
    public void The_game_pool_is_the_birth_defects_list()
    {
        var gpak = GameInstall.Package!;
        var catalog = CatManager.GameData.GameCatalog.Load(CatManager.GameData.GpakArchive.Open(gpak));
        var pool = ParentGenetics.InbreedingDisorderPool(catalog);
        Assert.NotNull(pool);
        Assert.Contains(pool, d => d.Id == "Autism");
        Assert.True(catalog.Furniture("object_cattree1")!.Effects[RoomStat.Stimulation] > 0);
    }

    // ---- Reroll and mutation count --------------------------------------------------------------------------------

    private static ParentGenetics AllMutated(long id) =>
        Parent(id) with { Parts = ParentGenetics.AllParts.ToDictionary(k => k, k => new PartVersion(MutationGroup.Body, 300 + (int)id, PartKind.Mutation, "m")) };

    [Fact]
    public void A_rerolled_part_is_an_ordinary_part()
    {
        var p = InheritanceCalculator.Predict(AllMutated(1), AllMutated(2), new BreedingConditions(0, 0));
        Assert.All(p.Parts, part => Assert.Equal(PartKind.Ordinary, part.Outcomes.Single(o => o.Key == PartPrediction.RerollKey).Kind));
        Assert.All(p.Parts, part => Assert.Equal(1 - 0.2 / 11, part.MutationChance, 12));
    }

    [Fact]
    public void Mutated_groups_never_exceed_ten_and_the_distribution_is_exact()
    {
        var p = InheritanceCalculator.Predict(AllMutated(1), AllMutated(2), new BreedingConditions(0, 0));
        Assert.Equal(1, p.MutatedGroups.Values.Sum(), 12);
        Assert.Equal(10, p.MaxMutatedGroups);
        // Only the reroll can remove a mutation: 10 groups unless one of the 10 part groups is rerolled.
        Assert.Equal(1 - 0.2 * 10 / 11, p.MutatedGroups[10], 12);
        Assert.Equal(0.2 * 10 / 11, p.MutatedGroups[9], 12);
    }

    [Theory]
    [InlineData(10, 0.3)]
    [InlineData(-5, 0.95)]
    public void Mutated_group_count_agrees_with_monte_carlo(int s, double coi)
    {
        var a = Parent(1) with { Parts = ParentGenetics.AllParts.ToDictionary(k => k, k => new PartVersion(MutationGroup.Body, (int)k.Group % 2 == 0 ? 320 : 10, (int)k.Group % 2 == 0 ? PartKind.Mutation : PartKind.Ordinary, "a")) };
        var b = AllMutated(2);
        var c = new BreedingConditions(s, coi, [D("X"), D("Y")]);
        var p = InheritanceCalculator.Predict(a, b, c);
        const int n = 200_000;
        var sim = KittenSimulator.Run(a, b, c, n, seed: 11);
        foreach (var (k, v) in p.MutatedGroups)
        {
            var tol = 5 * Math.Sqrt(Math.Max(v * (1 - v), 1e-6) / n);
            Assert.InRange(sim.MutatedGroups.GetValueOrDefault(k), v - tol, v + tol);
        }

        foreach (var d in p.Disorders)
        {
            var tol = 5 * Math.Sqrt(Math.Max(d.Chance * (1 - d.Chance), 1e-6) / n);
            Assert.InRange(sim.Disorders.GetValueOrDefault(d.Id), d.Chance - tol, d.Chance + tol);
        }
    }
}
