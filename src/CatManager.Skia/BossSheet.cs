using CatManager.Analytics;
using CatManager.Breeding.Genetics;
using CatManager.Core.Colony;
using CatManager.Core.Models;
using CatManager.GameData.CatArt;

namespace CatManager.Skia;

/// <summary>The phone's House Boss page: the boss the save announces, and the retired cats to send, as the desktop suggests them (<see cref="HouseDefence"/>).</summary>
/// <param name="Tips">How to prepare for the coming boss.</param>
/// <param name="Boss">The boss the team is for; <see cref="HouseBosses.Any"/> for none in particular.</param>
/// <param name="Team">The team against <paramref name="Boss"/>, and the reserves.</param>
public sealed record BossSheet(HouseBossSchedule Schedule, IReadOnlyList<PairReason> Tips, HouseBossProfile Boss, HouseDefenceResult Team, string Summary)
{
    /// <summary>"Any boss" first, then every boss.</summary>
    public static IReadOnlyList<HouseBossProfile> Choices { get; } = [HouseBosses.Any, .. HouseBosses.All];

    /// <param name="chosen">The boss the user picked; null for the coming one, or any when none is announced.</param>
    public static BossSheet Of(ColonyModel colony, KinshipCalculator kinship, Func<CatId, bool> isFavourite, HouseBossProfile? chosen, bool weighAbilities,
        BreedingGoal? goal = null, int? catsToKeep = null)
    {
        ArgumentNullException.ThrowIfNull(colony);
        var schedule = HouseBossSchedule.Read(colony.Snapshot);
        var boss = chosen ?? schedule.Boss ?? HouseBosses.Any;
        var breeders = KeepOrGiveAdvisor.Breeders(colony, kinship, isFavourite, catsToKeep, goal);
        var weights = HouseDefenceWeights.Default with { WeighAbilities = weighAbilities };
        var team = HouseDefence.Suggest(colony, breeders, weights, boss);
        var forComing = schedule.Boss is null ? null : schedule.Boss.Id == boss.Id ? team : HouseDefence.Suggest(colony, breeders, weights, schedule.Boss);
        return new BossSheet(schedule, HouseBossGuide.Tips(schedule, forComing), boss, team, HouseBossGuide.Summary(team, boss, weighAbilities));
    }

    /// <summary>The way to the page: "House Boss", with the days left while one is coming.</summary>
    public static string Button(HouseBossSchedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        return !schedule.Announced ? "House Boss" : schedule.Due ? "Boss: here" : schedule.DaysLeft switch { null => "Boss: coming", 1 => "Boss: 1 day", var d => $"Boss: {d} days" };
    }

    /// <summary>The game's portrait of a boss.</summary>
    public static SheetIcon Portrait(string name) => new(GameIconKind.Portrait, name);
}
