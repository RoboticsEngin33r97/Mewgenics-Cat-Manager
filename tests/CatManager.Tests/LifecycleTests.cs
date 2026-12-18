using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CatManager.Core.Models;
using CatManager.Core.Save;
using Xunit;

namespace CatManager.Tests;

/// <summary>
/// Life cycles from a made-up colony (current day 30):
///   1 × 2 (founders, day -2) → 3, 4 on day 5;  3 × 5 (a stray, day 3) → 6 on day 12;
///   3 died on day 20 of old age; 4 was given to Tink; 7 lives in the house.
/// </summary>
public class LifecycleTests
{
    private const ulong Owned = (ulong)CatStatusBits.Owned;

    private static ColonyModel Colony()
    {
        var cats = new[]
        {
            ColonyTests.Cat(1, b => { b.Birthday = -2; b.Collar = "Fighter"; b.Flags = Owned | (ulong)CatStatusBits.Retired; }),
            ColonyTests.Cat(2, b => b.Birthday = -2),
            ColonyTests.Cat(3, b => { b.Birthday = 5; b.Deathday = 20; b.Flags = Owned | (ulong)(CatStatusBits.Dead | CatStatusBits.DiedOfOldAge); }),
            ColonyTests.Cat(4, b => { b.Birthday = 5; b.Flags = Owned | (ulong)CatStatusBits.DonatedToTink; }),
            ColonyTests.Cat(5, b => b.Birthday = 3),
            ColonyTests.Cat(6, b => b.Birthday = 12),
            ColonyTests.Cat(7, b => { b.Birthday = 25; b.Injuries = [2, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]; }),
        };
        static PedigreeEntry P(long c, long? a, long? b) => new(new CatId(c), a is null ? null : new CatId(a.Value), b is null ? null : new CatId(b.Value), 0);
        var pedigree = new[] { P(1, null, null), P(2, null, null), P(3, 1, 2), P(4, 1, 2), P(5, null, null), P(6, 3, 5), P(7, null, null) };
        var house = new[] { new HouseAssignment(new CatId(7), "Floor1_Large", 0, 0, 0), new HouseAssignment(new CatId(6), "Floor1_Small", 0, 0, 0) };
        return ColonyModel.Build(ColonyTests.Snapshot(cats, pedigree, house), new EmptyGameCatalog("test"));
    }

    [Fact]
    public void A_founder_is_born_with_the_colony_and_its_litters_are_dated_by_the_kittens_birthdays()
    {
        var life = Lifecycle.Of(Colony(), new CatId(1));

        var born = life.Events[0];
        Assert.Equal(LifeEventKind.Born, born.Kind);
        Assert.Equal(-2, born.Day);
        Assert.Contains("first cats", born.Detail, StringComparison.Ordinal);

        var litter = Assert.Single(life.Events, e => e.Kind == LifeEventKind.Litter);
        Assert.Equal(5, litter.Day);
        Assert.Equal("Had 2 kittens with Cat2", litter.Title);
        Assert.Equal([new CatId(2), new CatId(3), new CatId(4)], litter.Cats);

        Assert.Contains(life.Events, e => e is { Kind: LifeEventKind.Class, Day: null });
        Assert.Contains(life.Events, e => e is { Kind: LifeEventKind.Adventure, Title: "Came back from an expedition" });
    }

    [Fact]
    public void A_dead_cat_ends_on_its_recorded_death_day_with_its_litter_mates_and_kittens()
    {
        var life = Lifecycle.Of(Colony(), new CatId(3));

        Assert.Contains("Litter-mates: Cat4", life.Events[0].Detail, StringComparison.Ordinal);
        Assert.Contains(new CatId(4), life.Events[0].Cats);
        var litter = Assert.Single(life.Events, e => e.Kind == LifeEventKind.Litter);
        Assert.Equal((12, "Had a kitten with Cat5"), (litter.Day!.Value, litter.Title));

        var end = life.Events[^1];
        Assert.Equal((LifeEventKind.Died, 20L, "Died of old age"), (end.Kind, end.Day!.Value, end.Title));
        Assert.Equal(15, life.Days);
        Assert.True(life.EndKnown);
    }

    [Fact]
    public void Undated_ends_stay_undated_and_strays_are_not_called_born()
    {
        var colony = Colony();

        var given = Lifecycle.Of(colony, new CatId(4));
        Assert.Equal((LifeEventKind.Departed, "Given to Tink"), (given.Events[^1].Kind, given.Events[^1].Title));
        Assert.Null(given.Events[^1].Day);
        Assert.Null(given.End);
        Assert.False(given.EndKnown);

        var stray = Lifecycle.Of(colony, new CatId(5));
        Assert.Equal("Joined the colony as a stray", stray.Events[0].Title);
    }

    [Fact]
    public void A_living_cat_runs_to_today_and_lists_its_injuries()
    {
        var life = Lifecycle.Of(Colony(), new CatId(7));

        Assert.Equal((LifeEventKind.Alive, 30L), (life.Events[^1].Kind, life.Events[^1].Day!.Value));
        Assert.Equal(5, life.Days);
        var injury = Assert.Single(life.Events, e => e.Kind == LifeEventKind.Injury);
        Assert.Equal("Was injured 3 times", injury.Title);
        Assert.Equal("Broken paw ×2, Concussion", injury.Detail);
    }

    [Fact]
    public void Lifelines_run_oldest_first_with_each_cats_litter_days()
    {
        var lines = Lifecycle.Lifelines(Colony());

        Assert.Equal([1L, 2, 5, 3, 4, 6, 7], lines.Select(l => l.Cat.Value));
        Assert.Equal([5L], lines[0].LitterDays);
        Assert.Equal(20, lines.Single(l => l.Cat.Value == 3).End);
        Assert.Null(lines.Single(l => l.Cat.Value == 4).End);
        Assert.Equal(30, lines.Single(l => l.Cat.Value == 7).End);
    }
}

public class ParseIssueGroupTests
{
    [Fact]
    public void Repeated_parser_messages_become_one_line_with_the_first_keys()
    {
        var issues = Enumerable.Range(1, 3000).Select(i => new ParseIssue(ParseSeverity.Warning, "cat", i.ToString(System.Globalization.CultureInfo.InvariantCulture), "cat has no entry in files/pedigree"))
            .Append(new ParseIssue(ParseSeverity.Error, "files", null, "pedigree could not be read"))
            .ToList();

        var groups = ParseIssueGroup.Of(issues);

        Assert.Equal(2, groups.Count);
        Assert.Equal((ParseSeverity.Error, "files"), (groups[0].Severity, groups[0].Where));
        Assert.Equal(3000, groups[1].Count);
        Assert.Equal("cat 1, 2, 3, 4, 5 and 2,995 more", groups[1].Where);
    }
}
