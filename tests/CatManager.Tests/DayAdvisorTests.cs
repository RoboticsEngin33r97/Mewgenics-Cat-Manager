using CatManager.Analytics;
using CatManager.Breeding.Genetics;
using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CatManager.Core.Models;
using CatManager.Core.Save;
using CatManager.GameData;
using CatManager.SaveParser;
using CatManager.Tests.Support;

namespace CatManager.Tests;

/// <summary>The value of a litter and the plan for the day (BREEDING_FORMULAS.md §31).</summary>
public class DayAdvisorTests
{
    private const ulong Owned = (ulong)CatStatusBits.Owned;
    private const long Today = 30; // ColonyTests.Snapshot

    private static CatRecord Cat(long id, int stat, uint sex, long birthday = 5, double sexuality = 0)
    {
        var r = ColonyTests.Cat(id, b =>
        {
            b.Name = $"Cat{id}";
            b.Flags = Owned;
            b.Sex = sex;
            b.Collar = "Colorless";
            b.Birthday = birthday;
            b.Heritable = [.. Enumerable.Repeat(stat, 7)];
            b.Modifiers = [];
            b.Levelling = new int[7];
            b.InjuryStats = new int[7];
            b.Disorders = [("None", 1), ("None", 1)];
            b.PartIndices = [1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1];
        });
        return r with { Personality = r.Personality with { Sexuality = sexuality } };
    }

    private static ColonyModel Colony(PedigreeEntry[] parents, Func<CatRecord, string> room, long food, params CatRecord[] cats) =>
        ColonyModel.Build(ColonyTests.Snapshot(cats, [.. parents, .. cats.Where(c => parents.All(p => p.Child != c.Id)).Select(c => new PedigreeEntry(c.Id, null, null, 0))],
            cats.Select(c => new HouseAssignment(c.Id, room(c), 0, 0, 0))) with
        {
            Properties = new Dictionary<string, SaveProperty> { [DayAdvisor.FoodKey] = new(DayAdvisor.FoodKey, food, null, null, null) },
        }, new EmptyGameCatalog("test"));

    private static ColonyModel Colony(params CatRecord[] cats) => Colony([], _ => "Floor1_Large", 100, cats);

    [Fact]
    public void A_litter_is_worth_less_the_closer_the_parents_are()
    {
        var cats = Colony(Cat(1, 7, 0), Cat(2, 5, 1)).Cats;
        var (a, b) = (cats[new CatId(1)], cats[new CatId(2)]);
        var strangers = LitterOutlook.Of(a, b, 0, 0);
        var cousins = LitterOutlook.Of(a, b, 0.1, 0);

        Assert.Equal(42, strangers.Expected, 9);
        Assert.Equal(49, strangers.Best);
        Assert.Equal(42 + 1.54 * Math.Sqrt(7), strangers.Good, 9); // seven coin flips between 7 and 5: variance 1 each
        Assert.Equal(strangers.Good, strangers.Value, 9);
        Assert.Equal(0.15, cousins.DefectChance, 9);
        Assert.True(cousins.Value < strangers.Value - 1);
        Assert.False(cousins.TooClose);
        Assert.True(LitterOutlook.Of(a, b, 0.25, 0).TooClose);
    }

    [Fact]
    public void A_neutral_cat_pairs_with_every_cat_whatever_they_like()
    {
        var c = Colony(Cat(1, 5, 0, sexuality: 1), Cat(2, 5, 1), Cat(3, 5, (uint)Sex.Neutral), Cat(4, 5, 0)).Cats;
        bool Pair(long x, long y) => LitterOutlook.CanPair(c[new CatId(x)], c[new CatId(y)]);
        Assert.True(Pair(1, 3));
        Assert.True(Pair(3, 1));
        Assert.True(Pair(4, 2));
        Assert.False(Pair(1, 2)); // likes only its own sex
        Assert.False(Pair(1, 4)); // same sex
        Assert.False(Pair(3, 3));
    }

    [Fact]
    public void The_weakest_cats_above_the_places_are_given_away_and_every_other_cat_has_one_room()
    {
        var colony = Colony([.. Enumerable.Range(1, 6).Select(i => Cat(i, i <= 4 ? 6 : 5, (uint)(i % 2)))]);
        var plan = DayAdvisor.Plan(colony);

        Assert.Equal(4, plan.Keep.Capacity);
        Assert.Equal([5L, 6L], plan.GiveAway.Select(a => a.Cat.Id.Value).Order());
        Assert.Equal([1L, 2L, 3L, 4L], plan.Rooms.SelectMany(r => r.Cats).Select(a => a.Cat.Id.Value).Order());
        Assert.Equal("Make room first", plan.Headline.Title);
        Assert.Empty(DayAdvisor.Plan(colony, wishes: new DayWishes(CatsToKeep: 6)).GiveAway);
    }

    [Fact]
    public void Brother_and_sister_get_different_rooms()
    {
        // 3 and 4 are brother and sister; 5 and 6 are strangers. Brother and sister start together.
        var cats = new[] { Cat(1, 5, 0), Cat(2, 5, 1), Cat(3, 7, 0), Cat(4, 7, 1), Cat(5, 7, 0), Cat(6, 7, 1) };
        var colony = Colony([new(cats[2].Id, cats[0].Id, cats[1].Id, 0), new(cats[3].Id, cats[0].Id, cats[1].Id, 0)],
            c => c.Id.Value is 3 or 4 ? "Attic" : "Floor1_Large", 100, cats);

        var rooms = DayAdvisor.Plan(colony).Rooms;

        Assert.DoesNotContain(rooms, r => r.Cats.Count(c => c.Cat.Id.Value is 3 or 4) == 2);
        Assert.All(rooms, r => Assert.InRange(r.Cats.Count, 1, 4));
        Assert.All(rooms, r => Assert.False(r.Risky));
        Assert.Equal(6, rooms.Sum(r => r.Cats.Count));
    }

    [Fact]
    public void A_stray_is_told_apart_and_taken_in_only_when_it_is_better()
    {
        // Strays: in the house, without a room.
        string Room(CatRecord c) => c.Id.Value >= 10 ? "" : "Floor1_Large";
        var cats = Enumerable.Range(1, 4).Select(i => Cat(i, 6, (uint)(i % 2))).ToList();

        var plan = DayAdvisor.Plan(Colony([], Room, 100, [.. cats, Cat(10, 5, 1), Cat(11, 7, 0)]), wishes: new DayWishes(CatsToKeep: 5));

        Assert.Equal([10L, 11L], plan.Strays.Select(s => s.Cat.Id.Value).Order());
        Assert.StartsWith("Take it in", plan.Strays.Single(s => s.Cat.Id.Value == 11).Advice, StringComparison.Ordinal);
        Assert.DoesNotContain("Take it in", plan.Strays.Single(s => s.Cat.Id.Value == 10).Advice, StringComparison.Ordinal);
        Assert.DoesNotContain(plan.Rooms.SelectMany(r => r.Cats), c => c.Cat.Id.Value >= 10);
        Assert.Equal(4, plan.CatsAtHome);
    }

    [Fact]
    public void Food_that_is_running_out_comes_first()
    {
        var cats = Enumerable.Range(1, 4).Select(i => Cat(i, 6, (uint)(i % 2))).ToArray();
        var hungry = DayAdvisor.Plan(Colony([], _ => "Attic", 7, cats));
        Assert.Equal(1, hungry.Nights);
        Assert.Equal("The food is running out", hungry.Headline.Title);
        Assert.True(hungry.Headline.Urgent);
        Assert.Equal(2, DayAdvisor.Plan(Colony([], _ => "Attic", 8, cats)).Nights);
        Assert.Null(DayAdvisor.Plan(ColonyModel.Build(ColonyTests.Snapshot(cats, []), new EmptyGameCatalog("test"))).Nights); // the save does not say
    }

    [Fact]
    public void A_kitten_rests_and_is_kept_for_tomorrow()
    {
        var plan = DayAdvisor.Plan(Colony(Cat(1, 6, 0), Cat(2, 6, 1), Cat(3, 7, 1, birthday: Today)));
        var kitten = plan.Rooms.SelectMany(r => r.Cats).Single(c => c.Cat.Id.Value == 3);
        Assert.Equal("Kitten", kitten.Label);
        Assert.Contains("grown up tomorrow", kitten.Advice, StringComparison.Ordinal);
        Assert.DoesNotContain(plan.Rooms, r => r.Best is { } b && (b.A.Id.Value == 3 || b.B.Id.Value == 3));
    }

    private sealed class Classes(params ClassInfo[] classes) : IGameCatalog
    {
        private readonly EmptyGameCatalog _empty = new("test");
        IReadOnlyList<ClassInfo> IGameCatalog.Classes => classes;
        public bool IsAvailable => true;
        public string? UnavailableReason => null;
        public string? Language => "en";
        public string? ClassName(string classId) => _empty.ClassName(classId);
        public AbilityInfo? Ability(string id) => null;
        public PassiveInfo? Passive(string id) => null;
        public ItemInfo? Item(string id) => null;
        public MutationInfo? Mutation(MutationGroup group, int index) => null;
    }

    private static readonly Classes Catalog = new(
        new ClassInfo("Druid", "Druid", new Dictionary<StatKind, int> { [StatKind.Charisma] = 3 }, [StatKind.Charisma], true),
        new ClassInfo("Tinkerer", "Tinkerer", new Dictionary<StatKind, int> { [StatKind.Intelligence] = 3 }, [StatKind.Intelligence], true));

    private static CatRecord Cat(long id, uint sex, params int[] stats)
    {
        var r = Cat(id, 5, sex);
        return r with { Stats = r.Stats with { Heritable = new StatBlock(stats[0], stats[1], stats[2], stats[3], stats[4], stats[5], stats[6]) } };
    }

    private static ColonyModel Of(params CatRecord[] cats) => ColonyModel.Build(Colony(cats).Snapshot, Catalog);

    [Fact]
    public void The_best_cat_for_each_class_the_player_wants_is_kept()
    {
        // The Druid uses CHA, the Tinkerer INT. Both specialists are weaker than the all-round cats.
        var colony = Of(Cat(1, 0, 6, 6, 6, 5, 6, 5, 6), Cat(2, 1, 6, 6, 6, 5, 6, 5, 6), Cat(3, 0, 6, 6, 6, 5, 6, 5, 6), Cat(4, 1, 6, 6, 6, 5, 6, 5, 6),
            Cat(5, 0, 4, 4, 4, 4, 4, 7, 4), Cat(6, 0, 4, 4, 4, 7, 4, 4, 4));
        KeepAdvice Of5(KeepOrGiveResult r, long id) => r.Cats.Single(a => a.Cat.Id.Value == id);

        var none = KeepOrGiveAdvisor.Advise(colony, null, capacity: 4, goal: BreedingGoal.Of(Catalog, GoalKind.Strong, []));
        Assert.Equal(KeepVerdict.GiveAway, Of5(none, 5).Verdict);
        Assert.Equal(KeepVerdict.GiveAway, Of5(none, 6).Verdict);

        var wanted = KeepOrGiveAdvisor.Advise(colony, null, capacity: 4, goal: BreedingGoal.Of(Catalog, GoalKind.Strong, ["Druid", "Tinkerer"]));
        Assert.Equal(("Druid", KeepVerdict.Keep), (Of5(wanted, 5).BestAt, Of5(wanted, 5).Verdict));
        Assert.Equal(("Tinkerer", KeepVerdict.Keep), (Of5(wanted, 6).BestAt, Of5(wanted, 6).Verdict));
    }

    [Fact]
    public void Breeding_for_a_class_prefers_the_pair_with_its_stats()
    {
        // One male: 2 has the higher total, 3 the CHA a Druid needs.
        var colony = Of(Cat(1, 0, 6, 6, 6, 6, 6, 6, 6), Cat(2, 1, 7, 7, 6, 6, 6, 4, 6), Cat(3, 1, 5, 5, 5, 5, 5, 7, 5));
        var goal = BreedingGoal.Of(Catalog, GoalKind.Classes, ["Druid"]);
        long[] Best(BreedingGoal? g) => BreedingAdvisor.BestPairs(colony, count: 1, goal: g) is [var p] ? [p.A.Id.Value, p.B.Id.Value] : [];

        Assert.Equal([1L, 2L], Best(null));
        Assert.Equal([1L, 3L], Best(goal));
        Assert.Equal(7, Enum.GetValues<StatKind>().Sum(k => goal.Lenses[0].Value(k, 1)), 9); // still stat points
        Assert.Equal([GoalLens.Plain], BreedingGoal.Of(Catalog, GoalKind.Classes, []).Lenses); // no class chosen
    }

    [Fact]
    public void Breeding_for_perfect_cats_counts_sevens_and_keeps_every_one()
    {
        var goal = BreedingGoal.Of(Catalog, GoalKind.Perfect, []);
        // 9 is the weakest cat and the only one with LCK 7.
        var cats = Enumerable.Range(1, 8).Select(i => Cat(i, (uint)(i % 2), 7, 6, 6, 6, 6, 6, 6)).Append(Cat(9, 0, 4, 4, 4, 4, 4, 4, 7)).ToArray();
        var colony = Of(cats);

        Assert.Equal(KeepVerdict.GiveAway, KeepOrGiveAdvisor.Advise(colony, null, capacity: 4, goal: BreedingGoal.Of(Catalog, GoalKind.Strong, [])).Cats.Single(a => a.Cat.Id.Value == 9).Verdict);
        var lucky = KeepOrGiveAdvisor.Advise(colony, null, capacity: 4, goal: goal).Cats.Single(a => a.Cat.Id.Value == 9);
        Assert.Equal(("LCK 7", true, KeepVerdict.Keep), (lucky.Carries, lucky.OnlyCarrier, lucky.Verdict));

        var litter = LitterOutlook.Of(colony.Cats[new CatId(2)], colony.Cats[new CatId(9)], 0, 0, goal);
        Assert.Equal(2, litter.Sevens);
        Assert.Equal(0.25, litter.SevensChance, 9); // STR from one parent, LCK from the other

        var progress = DayAdvisor.Plan(colony, wishes: new DayWishes { Goal = goal }).Perfect!;
        Assert.Equal(1, progress.ClosestCount);
        Assert.Equal([StatKind.Strength, StatKind.Luck], progress.Present);
        Assert.Equal(5, progress.Missing.Count);
        Assert.All(progress.Missing, m => Assert.Equal(6, m.Highest));
        Assert.Null(DayAdvisor.Plan(colony).Perfect);
    }

    [Fact]
    public void A_stray_with_a_missing_seven_is_taken_in()
    {
        var cats = Enumerable.Range(1, 4).Select(i => Cat(i, (uint)(i % 2), 7, 6, 6, 6, 6, 6, 6)).Append(Cat(10, 0, 4, 4, 4, 4, 7, 4, 4)).ToArray();
        var colony = ColonyModel.Build(Colony([], c => c.Id.Value == 10 ? "" : "Attic", 100, cats).Snapshot, Catalog);

        Assert.DoesNotContain("Take it in", DayAdvisor.Plan(colony).Strays.Single().Advice, StringComparison.Ordinal);
        Assert.Contains("SPD 7", DayAdvisor.Plan(colony, wishes: new DayWishes { Goal = BreedingGoal.Of(Catalog, GoalKind.Perfect, []) }).Strays.Single().Advice, StringComparison.Ordinal);
    }

    [GameInstalledFact]
    public async Task Every_cat_of_the_real_save_gets_one_place_in_the_plan()
    {
        var snapshot = await new SaveFileReader().ReadAsync(GameInstall.Save("steamcampaign01.sav")!);
        var colony = ColonyModel.Build(snapshot, GameCatalog.Load(GpakArchive.Open(GameInstall.Package!)));
        var all = colony.Catalog.Classes.Select(c => c.Id).ToList();
        foreach (var kind in Enum.GetValues<GoalKind>())
        {
            Check(DayAdvisor.Plan(colony, new KinshipCalculator(snapshot.Pedigree), wishes: new DayWishes { Goal = BreedingGoal.Of(colony.Catalog, kind, kind == GoalKind.Classes ? all : null) }), colony);
        }
    }

    private static void Check(DayPlan plan, ColonyModel colony)
    {
        var placed = plan.Rooms.SelectMany(r => r.Cats).Concat(plan.GiveAway).Concat(plan.Strays).Concat(plan.TeamIsOut ? plan.Team : []).Select(c => c.Cat.Id).ToList();
        Assert.Equal(colony.Cats.Values.Where(c => c.Whereabouts.Status is CatStatus.InHouse or CatStatus.OnAdventure).Select(c => c.Id).Order(), placed.Order());
        Assert.All(plan.Keep.Cats, a => Assert.InRange(a.Points, 0, 65));
        Assert.NotEmpty(plan.Headline.Text);
        Assert.All(plan.Team, m => Assert.NotEmpty(m.Advice));
    }
}
