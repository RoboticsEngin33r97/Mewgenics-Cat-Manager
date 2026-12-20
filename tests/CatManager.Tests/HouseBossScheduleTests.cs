using CatManager.Analytics;
using CatManager.Core.Save;

namespace CatManager.Tests;

public class HouseBossScheduleTests
{
    private static Dictionary<string, SaveProperty> Props(string? next, long? countdown, long fought = 0, long difficulty = -1)
    {
        var p = new Dictionary<string, SaveProperty>
        {
            [HouseBossSchedule.TimesFoughtKey] = new(HouseBossSchedule.TimesFoughtKey, fought, null, null, null),
            [HouseBossSchedule.DifficultyKey] = new(HouseBossSchedule.DifficultyKey, difficulty, null, null, null),
        };
        if (next is not null)
        {
            p[HouseBossSchedule.NextKey] = new(HouseBossSchedule.NextKey, null, null, next, null);
        }

        if (countdown is not null)
        {
            p[HouseBossSchedule.CountdownKey] = new(HouseBossSchedule.CountdownKey, countdown, null, null, null);
        }

        return p;
    }

    [Fact]
    public void No_boss_before_one_is_announced()
    {
        // As in every save of the campaign up to day 33: next_house_boss empty, countdown 0.
        var s = HouseBossSchedule.Read(Props("", 0), 33);
        Assert.False(s.Announced);
        Assert.Null(s.Boss);
        Assert.Null(s.ArrivalDay);
        Assert.Empty(HouseBossTips.For(s, null));
    }

    [Fact]
    public void Guillotina_announced_on_day_34_with_seven_days_left()
    {
        // The real save on day 34: next_house_boss = guillotina_1, house_boss_countdown = 7.
        var s = HouseBossSchedule.Read(Props("guillotina_1", 7), 34);
        Assert.True(s.Announced);
        Assert.Equal("guillotina_1", s.Boss?.Id);
        Assert.Equal(41, s.ArrivalDay);
        Assert.False(s.Due);
        Assert.Equal("in 7 days (around day 41)", s.When);
        Assert.Equal(-1, s.Difficulty);
    }

    [Fact]
    public void A_countdown_at_zero_means_the_boss_is_due()
    {
        var s = HouseBossSchedule.Read(Props("pyrophina", 0, fought: 1), 60);
        Assert.True(s.Due);
        Assert.Equal(1, s.TimesFought);
        var tips = HouseBossTips.For(s, null);
        Assert.Equal(BossTipKind.Warning, tips[0].Kind);
        Assert.Contains("due now", tips[0].Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Tips_name_what_helps_and_what_to_avoid_and_the_wiki_rules()
    {
        var s = HouseBossSchedule.Read(Props("pyrophina", 7), 50);
        var tips = HouseBossTips.For(s, null);
        Assert.Contains(tips, t => t.Kind == BossTipKind.Do && t.Text.StartsWith("Bring", StringComparison.Ordinal) && t.Text.Contains("Water", StringComparison.Ordinal));
        Assert.Contains(tips, t => t.Kind == BossTipKind.Warning && t.Text.StartsWith("Avoid", StringComparison.Ordinal) && t.Text.Contains("Fire", StringComparison.Ordinal));
        Assert.Contains(tips, t => t.Source == HouseBossTips.Wiki && t.Text.Contains("Losing kills every cat", StringComparison.Ordinal));
        Assert.All(tips, t => Assert.False(string.IsNullOrWhiteSpace(t.Source)));
    }

    [Fact]
    public void An_unknown_boss_id_is_reported_not_guessed()
    {
        var s = HouseBossSchedule.Read(Props("new_boss_from_a_patch", 5), 10);
        Assert.True(s.Announced);
        Assert.Null(s.Boss);
        var tip = Assert.Single(HouseBossTips.For(s, null));
        Assert.Equal(BossTipKind.Warning, tip.Kind);
        Assert.Contains("new_boss_from_a_patch", tip.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Missing_countdown_is_unknown_not_zero()
    {
        var s = HouseBossSchedule.Read(Props("zaratana", null), 70);
        Assert.Null(s.DaysLeft);
        Assert.Null(s.ArrivalDay);
        Assert.False(s.Due);
        Assert.Equal("on an unknown day", s.When);
    }

    [Fact]
    public void Too_few_retired_cats_is_a_warning()
    {
        var s = HouseBossSchedule.Read(Props("guillotina_1", 3), 34);
        var team = new HouseDefenceResult([], [], 2, TeamRole.None, 0, 0, 0);
        var tips = HouseBossTips.For(s, team);
        Assert.Contains(tips, t => t.Kind == BossTipKind.Warning && t.Text.StartsWith("Only 2 retired cats", StringComparison.Ordinal));
        Assert.Contains(tips, t => t.Kind == BossTipKind.Do && t.Text.StartsWith("A few days left", StringComparison.Ordinal));
    }

    [Fact]
    public void Super_retired_cats_are_named_in_the_tips()
    {
        var s = HouseBossSchedule.Read(Props("guillotina_1", 3), 34);
        var some = HouseBossTips.For(s, new HouseDefenceResult([], [], 2, TeamRole.None, 0, 0, 0, SuperRetired: 4));
        var none = HouseBossTips.For(s, new HouseDefenceResult([], [], 0, TeamRole.None, 0, 0, 0, SuperRetired: 4));
        Assert.Contains(some, t => t.Text.StartsWith("Only 2 retired cats in the house can fight (4 more are Super Retired)", StringComparison.Ordinal));
        Assert.Contains(none, t => t.Kind == BossTipKind.Warning && t.Text.Contains("Super Retired cats, which already beat a house boss, cannot defend it again", StringComparison.Ordinal));
    }
}
