using CatManager.Analytics;
using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CatManager.Core.Models;
using CatManager.Core.Save;
using CatManager.Infrastructure;
using CatManager.Tests.Support;

namespace CatManager.Tests;

/// <summary>Weak teams and which pair to breed first (BREEDING_FORMULAS.md §28).</summary>
public class BreedingAdvisorTests
{
    private const ulong Owned = (ulong)CatStatusBits.Owned;
    private static readonly ClassInfo Fighter = new("Fighter", "Fighter", new Dictionary<StatKind, int>(), [], false);

    private static CatRecord Cat(long id, int[] stats, uint sex, long birthday = 5, double sexuality = 0) =>
        ColonyTests.Cat(id, b =>
        {
            b.Name = $"Cat{id}";
            b.Flags = Owned;
            b.Sex = sex;
            b.Collar = "Colorless";
            b.Birthday = birthday;
            b.Heritable = stats;
            b.Modifiers = [];
            b.Levelling = new int[7];
            b.InjuryStats = new int[7];
            b.PartIndices = [1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1];
        }) is var r ? r with { Personality = r.Personality with { Sexuality = sexuality } } : throw new InvalidOperationException();

    private static ColonyModel Colony(PedigreeEntry[] parents, params CatRecord[] cats) =>
        ColonyModel.Build(ColonyTests.Snapshot(cats, [.. parents, .. cats.Where(c => parents.All(p => p.Child != c.Id)).Select(c => new PedigreeEntry(c.Id, null, null, 0))],
            cats.Select(c => new HouseAssignment(c.Id, "Floor1_Large", 0, 0, 0))), new EmptyGameCatalog("test"));

    private static TeamSuggestion Team(ColonyModel colony) =>
        new([.. colony.Cats.Values.Select(c => new TeamMember(c, Fighter, null!, null!, 1, 1, [], [], null!))], 0);

    [Fact]
    public void The_pair_whose_kittens_can_expect_the_most_comes_first()
    {
        var colony = Colony([],
            Cat(1, [7, 7, 7, 5, 5, 5, 5], 0), Cat(2, [5, 5, 5, 7, 7, 5, 5], 1), Cat(3, [6, 5, 5, 5, 5, 5, 5], 1), Cat(4, [5, 5, 5, 5, 5, 5, 5], 0),
            Cat(5, [9, 9, 9, 9, 9, 9, 9], 1, sexuality: 1), // only likes its own sex
            Cat(6, [9, 9, 9, 9, 9, 9, 9], 1, birthday: 30)); // a kitten

        var pairs = BreedingAdvisor.BestPairs(colony);

        Assert.Equal([(1L, 2L), (3L, 4L)], pairs.Select(p => (p.A.Id.Value, p.B.Id.Value)));
        Assert.Equal(40, pairs[0].Expected, 9); // (41 + 39) / 2: no Stimulation, the better stat half the time
        Assert.Equal(45, pairs[0].Best);
        Assert.Equal([1L, 2L, 3L, 4L], BreedingAdvisor.KeepHome(colony).Select(i => i.Value).Order());
        Assert.Contains(5L, BreedingAdvisor.KeepHome(colony, isFavourite: id => id.Value == 5).Select(i => i.Value));
    }

    [Fact]
    public void Brother_and_sister_are_no_pair()
    {
        var cats = new[] { Cat(1, [5, 5, 5, 5, 5, 5, 5], 0), Cat(2, [5, 5, 5, 5, 5, 5, 5], 1), Cat(3, [8, 8, 8, 8, 8, 8, 8], 0), Cat(4, [8, 8, 8, 8, 8, 8, 8], 1) };
        var colony = Colony([new(cats[2].Id, cats[0].Id, cats[1].Id, 0), new(cats[3].Id, cats[0].Id, cats[1].Id, 0)], cats);
        Assert.Equal([(1L, 2L)], BreedingAdvisor.BestPairs(colony).Select(p => (p.A.Id.Value, p.B.Id.Value)));
    }

    [Fact]
    public void A_weak_team_is_warned_and_told_what_to_breed_a_strong_one_is_not()
    {
        var weak = Colony([], Cat(1, [6, 6, 6, 5, 5, 5, 5], 0), Cat(2, [5, 5, 5, 5, 5, 5, 5], 1));
        var warnings = BreedingAdvisor.Warnings(Team(weak), BreedingAdvisor.BestPair(weak));
        Assert.Equal(["Weak cats", "Breed first"], warnings.Select(w => w.Brief));
        Assert.Equal(ReasonKind.Bad, warnings[0].Kind);
        Assert.Contains("36.5 on average", warnings[0].Text, StringComparison.Ordinal);
        Assert.Contains("Cat1 and Cat2", warnings[1].Text, StringComparison.Ordinal);

        var modest = Colony([], Cat(1, [6, 6, 6, 6, 6, 5, 5], 0));
        Assert.Equal(ReasonKind.Mixed, Assert.Single(BreedingAdvisor.Warnings(Team(modest), BreedingAdvisor.BestPair(modest))).Kind); // nobody to breed with
        Assert.Empty(BreedingAdvisor.Warnings(Team(Colony([], Cat(1, [6, 6, 6, 6, 6, 6, 6], 0))), null));
    }

    [Fact]
    public void Cats_of_the_best_pairs_are_never_given_away()
    {
        var cats = Enumerable.Range(1, 8).Select(i => Cat(i, [7, 7, 7, 7, 7, 7, 7], 0)).Append(Cat(9, [4, 4, 4, 4, 4, 4, 4], 1)).ToArray(); // the only female, last in rank
        var advice = KeepOrGiveAdvisor.Advise(Colony([], cats), null).Cats.Single(a => a.Cat.Id.Value == 9);
        Assert.Equal(KeepVerdict.Keep, advice.Verdict);
        Assert.Contains(advice.Reasons, r => r.Brief == "Best pair");
    }

    [Fact]
    public void The_best_pairs_stay_home_unless_the_player_says_otherwise() => Assert.True(new AppSettings().TeamKeepBestPairs);
}
