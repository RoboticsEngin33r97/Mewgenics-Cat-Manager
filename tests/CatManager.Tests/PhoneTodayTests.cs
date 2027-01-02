using CatManager.Analytics;
using CatManager.Breeding.Genetics;
using CatManager.Core.Colony;
using CatManager.Core.Models;
using CatManager.GameData;
using CatManager.SaveParser;
using CatManager.Skia;
using CatManager.Sync;
using CatManager.Tests.Support;

namespace CatManager.Tests;

public class PhoneTodayTests
{
    /// <summary>With only the files the phone keeps, the Today page says what the desktop's says, for every goal.</summary>
    [GameInstalledFact]
    public async Task The_phone_gives_the_same_advice_as_the_desktop()
    {
        var full = GpakArchive.Open(GameInstall.Package!);
        var snapshot = await new SaveFileReader().ReadAsync(GameInstall.Save("steamcampaign01.sav")!);
        var small = GpakArchive.Over("phone", PhoneGameData.Select(full, snapshot.Cats.Values.Select(c => c.Appearance.Voice)), full.Read);
        var phone = ColonyModel.Build(snapshot, GameCatalog.Load(small, "en"));
        var desktop = ColonyModel.Build(snapshot, GameCatalog.Load(full, "en"));
        var kinship = new KinshipCalculator(snapshot.Pedigree);

        static IEnumerable<string> Lines(ColonyModel colony, KinshipCalculator kinship, GoalKind kind)
        {
            var sheet = TodaySheet.Of(colony, kinship, null, new DayWishes(CatsToKeep: 10) { Goal = BreedingGoal.Of(colony.Catalog, kind, ["Druid", "Tank"]) });
            return sheet.Parts.SelectMany(p => p.Cats.Select(c => $"{c.Cat.Id} {c.Label} {c.Advice} {c.Keep.Total} {TodaySheet.Partners(c)} {string.Join(" | ", c.Keep.Reasons)}").Prepend($"{p.Title} {p.Note} {p.IsWarning}"))
                .Concat([sheet.Title, .. sheet.Status, sheet.Headline.ToString(), sheet.GoalText, sheet.Progress]);
        }

        foreach (var goal in TodaySheet.Goals)
        {
            Assert.Equal(Lines(desktop, kinship, goal.Kind), Lines(phone, kinship, goal.Kind));
        }

        Assert.Contains("Druid", TodaySheet.Of(phone, kinship, null, new DayWishes { Goal = BreedingGoal.Of(phone.Catalog, GoalKind.Classes, ["Druid"]) }).GoalText, StringComparison.Ordinal);
        Assert.NotNull(BossSheet.Of(phone, kinship, _ => false, null, true, BreedingGoal.Default, 8));
    }
}
