using CatManager.Analytics;
using CatManager.Breeding.Genetics;
using CatManager.Core.Colony;
using CatManager.GameData;
using CatManager.SaveParser;
using CatManager.Skia;
using CatManager.Sync;
using CatManager.Tests.Support;

namespace CatManager.Tests;

public class PhoneBossTests
{
    [Fact]
    public void The_button_counts_down_to_the_boss()
    {
        var coming = new HouseBossSchedule("Guillotina", HouseBosses.All[0], 34, 7, 0, 0);
        Assert.Equal("House Boss", BossSheet.Button(HouseBossSchedule.None));
        Assert.Equal("Boss: 7 days", BossSheet.Button(coming));
        Assert.Equal("Boss: 1 day", BossSheet.Button(coming with { DaysLeft = 1 }));
        Assert.Equal("Boss: here", BossSheet.Button(coming with { DaysLeft = 0 }));
        Assert.Equal("Boss: coming", BossSheet.Button(coming with { DaysLeft = null }));
    }

    /// <summary>With only the files the phone keeps, the team against every boss is the one the desktop finds in the full game.</summary>
    [GameInstalledFact]
    public async Task The_phone_sends_the_same_cats_as_the_desktop()
    {
        var full = GpakArchive.Open(GameInstall.Package!);
        var snapshot = await new SaveFileReader().ReadAsync(GameInstall.Save("steamcampaign01.sav")!);
        var small = GpakArchive.Over("phone", PhoneGameData.Select(full, snapshot.Cats.Values.Select(c => c.Appearance.Voice)), full.Read);
        var phone = ColonyModel.Build(snapshot, GameCatalog.Load(small, "en"));
        var desktop = ColonyModel.Build(snapshot, GameCatalog.Load(full, "en"));
        var kinship = new KinshipCalculator(snapshot.Pedigree);
        var breeders = KeepOrGiveAdvisor.Breeders(desktop, kinship);
        static IEnumerable<string> Lines(HouseDefenceResult r) =>
            r.Defenders.Concat(r.Reserves).Select(d => $"{d.Cat.Id} {d.Rank} {d.Explain()} | {string.Join(" | ", d.Notes)}").Append($"{r.Score:0.00} {r.Candidates} {r.Covered}");

        foreach (var boss in BossSheet.Choices)
        {
            foreach (var weigh in new[] { true, false })
            {
                var sheet = BossSheet.Of(phone, kinship, _ => false, boss, weigh);
                var expected = HouseDefence.Suggest(desktop, breeders, HouseDefenceWeights.Default with { WeighAbilities = weigh }, boss);
                Assert.Same(boss, sheet.Boss);
                Assert.Equal(Lines(expected), Lines(sheet.Team));
                Assert.NotEmpty(sheet.Summary);
            }
        }

        var first = BossSheet.Of(phone, kinship, _ => false, null, true);
        Assert.Same(first.Schedule.Boss ?? HouseBosses.Any, first.Boss);
        Assert.Equal(first.Schedule.Announced, first.Tips.Count > 0);

        var drawings = CatDrawings.Load(small);
        var look = phone.Cats.Values.First().Record.Appearance;
        Assert.True(drawings.HasPortraits);
        Assert.All(HouseBosses.All.SelectMany(b => b.Portraits), p => Assert.NotNull(drawings.Icon(BossSheet.Portrait(p), look)));
    }
}
