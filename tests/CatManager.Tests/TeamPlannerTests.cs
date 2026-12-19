using CatManager.Analytics;
using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CatManager.Core.Models;
using CatManager.Core.Save;
using CatManager.GameData;
using CatManager.SaveParser;
using CatManager.Tests.Support;
using Xunit;

namespace CatManager.Tests;

public class TeamPlannerTests
{
    private const ulong Owned = (ulong)CatStatusBits.Owned;

    private static readonly ClassInfo Fighter = new("Fighter", "Fighter", new Dictionary<StatKind, int> { [StatKind.Strength] = 2 }, [], false);
    private static readonly ClassInfo Mage = new("Mage", "Mage", new Dictionary<StatKind, int> { [StatKind.Intelligence] = 2 }, [], false);
    private static readonly ClassInfo Tank = new("Tank", "Tank", new Dictionary<StatKind, int> { [StatKind.Constitution] = 2 }, [], false);
    private static readonly ClassInfo Monk = new("Monk", "Monk", new Dictionary<StatKind, int> { [StatKind.Speed] = 2 }, [], true);
    private static readonly ClassInfo None = new("Colorless", "Collarless", new Dictionary<StatKind, int>(), [], false);

    private sealed class ClassCatalog(params ClassInfo[] classes) : IGameCatalog
    {
        public bool IsAvailable => true;
        public string? UnavailableReason => null;
        public string? Language => "en";
        public IReadOnlyList<ClassInfo> Classes => classes;
        public string? ClassName(string classId) => null;
        public AbilityInfo? Ability(string id) => null;
        public PassiveInfo? Passive(string id) => null;
        public ItemInfo? Item(string id) => null;
        public MutationInfo? Mutation(MutationGroup group, int index) => null;
        public FurnitureInfo? Furniture(string id) => null;
        public IReadOnlyList<string>? DisorderPool(string name) => null;
    }

    // Stats: STR, DEX, CON, INT, SPD, CHA, LCK.
    private static CatRecord Cat(long id, int[] stats, string collar = "Colorless", ulong extra = 0) =>
        ColonyTests.Cat(id, b =>
        {
            b.Name = $"Cat{id}";
            b.Flags = Owned | extra;
            b.Collar = collar;
            b.Heritable = stats;
            b.Modifiers = [];
            b.InjuryStats = new int[7];
            b.Injuries = new int[16];
            b.PartIndices = [1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1];
        });

    private static ColonyModel Colony(params CatRecord[] records)
    {
        var pedigree = records.Select(r => new PedigreeEntry(r.Id, null, null, 0)).ToList();
        var house = records.Select(r => new HouseAssignment(r.Id, "Floor1_Large", 0, 0, 0));
        return ColonyModel.Build(ColonyTests.Snapshot(records, pedigree, house), new ClassCatalog(Fighter, Mage, Tank, Monk, None));
    }

    private static HashSet<string> Basic => ["Fighter", "Mage", "Tank"];

    [Fact]
    public void The_best_team_is_the_best_sum_not_each_cats_best_class()
    {
        // Cat 1 is the best Fighter and the best Mage; cat 2 is a good Fighter only, cat 3 a good Mage only.
        // Giving cat 1 its best class first (Fighter 7) leaves Mage 3: 10. The best team is cat 2 Fighter 6 + cat 1 Mage 7 = 13.
        var colony = Colony(
            Cat(1, [7, 3, 3, 7, 3, 3, 3]),
            Cat(2, [6, 3, 3, 3, 3, 3, 3]),
            Cat(3, [3, 3, 3, 3, 3, 3, 3]));

        var result = TeamPlanner.Suggest(colony, new TeamOptions(new HashSet<string> { "Fighter", "Mage" }, Size: 2));

        var best = result.Teams[0];
        Assert.Equal(13, best.Score, 9);
        Assert.Equal([("Fighter", 2L), ("Mage", 1L)], best.Members.Select(m => (m.Class.Id, m.Cat.Id.Value)));
        var fighter = best.Members[0];
        Assert.Equal(2, fighter.Rank);
        Assert.Equal(["Cat1"], fighter.Better);
        Assert.Contains(fighter.Notes, n => n.Kind == ReasonKind.Mixed);
    }

    [Fact]
    public void Each_class_once_only_collarless_cats_at_home_and_only_ticked_classes()
    {
        var colony = Colony(
            Cat(1, [7, 3, 3, 3, 3, 3, 3]),
            Cat(2, [7, 3, 3, 3, 3, 3, 3]),
            Cat(3, [3, 3, 7, 3, 3, 3, 3]),
            Cat(4, [3, 3, 3, 3, 9, 3, 3]),                                     // a great Monk, but Monk is not ticked
            Cat(5, [9, 9, 9, 9, 9, 9, 9], collar: "Fighter"),                  // already has a class
            Cat(6, [9, 9, 9, 9, 9, 9, 9], extra: (ulong)CatStatusBits.Retired)); // retired

        var result = TeamPlanner.Suggest(colony, new TeamOptions(Basic));

        Assert.Equal([1L, 2L, 3L, 4L], result.Candidates.Select(c => c.Id.Value));
        var best = result.Teams[0];
        Assert.Equal(3, best.Members.Count); // three classes ticked: no class twice
        Assert.Equal(best.Members.Count, best.Members.Select(m => m.Class.Id).Distinct().Count());
        Assert.DoesNotContain(best.Members, m => m.Class.Id == "Monk");
        Assert.Equal(3, result.Teams.Count); // the best and two alternatives
        Assert.True(result.Teams[0].Score >= result.Teams[1].Score && result.Teams[1].Score >= result.Teams[2].Score);

        var withMonk = TeamPlanner.Suggest(colony, new TeamOptions(new HashSet<string>(Basic) { "Monk" }));
        Assert.Contains(withMonk.Teams[0].Members, m => m.Class.Id == "Monk" && m.Cat.Id.Value == 4);
        Assert.Equal(4, withMonk.Teams[0].Members.Count);
    }

    [Fact]
    public void Breeders_can_be_left_home_and_otherwise_get_a_note()
    {
        var colony = Colony(
            Cat(1, [7, 3, 3, 3, 3, 3, 3]),
            Cat(2, [5, 3, 3, 3, 3, 3, 3]));
        var breeders = new HashSet<CatId> { new(1) };

        var sent = TeamPlanner.Suggest(colony, new TeamOptions(new HashSet<string> { "Fighter" }, Breeders: breeders));
        var kept = TeamPlanner.Suggest(colony, new TeamOptions(new HashSet<string> { "Fighter" }, LeaveHome: breeders, Breeders: breeders));

        Assert.Equal(1, sent.Teams[0].Members.Single().Cat.Id.Value);
        Assert.Contains(sent.Teams[0].Members[0].Notes, n => n.Brief == "Good breeder");
        Assert.Equal((2L, 1), (kept.Teams[0].Members.Single().Cat.Id.Value, kept.LeftHome));
        Assert.Equal(["Cat1"], kept.Teams[0].Members[0].Better);
    }

    [Fact]
    public void Without_cats_or_classes_there_is_no_team()
    {
        var colony = Colony(Cat(1, [7, 3, 3, 3, 3, 3, 3], collar: "Mage"));
        Assert.Empty(TeamPlanner.Suggest(colony, new TeamOptions(Basic)).Teams);
        Assert.Empty(TeamPlanner.Suggest(Colony(Cat(1, [7, 3, 3, 3, 3, 3, 3])), new TeamOptions(new HashSet<string>())).Teams);
    }

    [GameInstalledFact]
    public async Task The_saves_team_uses_each_collarless_cat_at_home_once()
    {
        var snapshot = await new SaveFileReader().ReadAsync(GameInstall.Save("steamcampaign01.sav")!);
        var colony = ColonyModel.Build(snapshot, GameCatalog.Load(GpakArchive.Open(GameInstall.Package!)));
        var basic = colony.Catalog.Classes.Where(c => !c.Advanced).Select(c => c.Id).ToHashSet();

        var result = TeamPlanner.Suggest(colony, new TeamOptions(basic));

        var best = result.Teams[0];
        Assert.Equal(Math.Min(TeamPlanner.MaxTeamSize, result.Candidates.Count), best.Members.Count);
        Assert.Equal(best.Members.Count, best.Members.Select(m => m.Cat.Id).Distinct().Count());
        Assert.All(best.Members, m => Assert.True(ClassAdvisor.CanTakeClass(m.Cat)));
        Assert.All(best.Members, m => Assert.False(m.Class.Advanced));
    }
}
