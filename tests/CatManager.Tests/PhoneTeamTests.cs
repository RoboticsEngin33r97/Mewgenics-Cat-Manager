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

public class PhoneTeamTests
{
    /// <summary>With only the files the phone keeps, the teams, scores and reasons are those the desktop finds in the full game.</summary>
    [GameInstalledFact]
    public async Task The_phone_suggests_the_same_teams_as_the_desktop()
    {
        var full = GpakArchive.Open(GameInstall.Package!);
        var snapshot = await new SaveFileReader().ReadAsync(GameInstall.Save("steamcampaign01.sav")!);
        var small = GpakArchive.Over("phone", PhoneGameData.Select(full, snapshot.Cats.Values.Select(c => c.Appearance.Voice)), full.Read);
        var phone = ColonyModel.Build(snapshot, GameCatalog.Load(small, "en"));
        var desktop = ColonyModel.Build(snapshot, GameCatalog.Load(full, "en"));
        var kinship = new KinshipCalculator(snapshot.Pedigree);
        var basic = desktop.Catalog.Classes.Where(c => !c.Advanced && !ClassAdvisor.IsCollarless(c.Id)).Select(c => c.Id).ToHashSet();
        var all = desktop.Catalog.Classes.Select(c => c.Id).ToHashSet();
        var favourite = desktop.Cats.Values.First(TeamPlanner.CanGo).Id;
        var breeders = KeepOrGiveAdvisor.Breeders(desktop, kinship, id => id == favourite);

        TeamWishes[] asked = [new(), new(all, 3), new(all, LeaveBreeders: true), new(Size: 2, WeighAbilities: false)];
        foreach (var wishes in asked)
        {
            var sheet = TeamSheet.Of(phone, kinship, id => id == favourite, wishes);
            var expected = TeamPlanner.Suggest(desktop, new TeamOptions(wishes.Classes ?? basic, wishes.Size, 2, wishes.LeaveBreeders ? breeders : null, breeders,
                TeamAbilityWeights.Default with { WeighAbilities = wishes.WeighAbilities }));
            static IEnumerable<string> Lines(IEnumerable<TeamSuggestion> teams) =>
                teams.SelectMany(t => t.Members.Select(m => $"{t.Score:0.000} {m.Cat.Id} {m.Class.Id} {m.Rank}/{m.Candidates} {m.Explain()} | {string.Join(" | ", m.Notes)}"));
            Assert.Equal(Lines(expected.Teams), Lines(sheet.Teams));
            Assert.All(sheet.Teams, t => Assert.InRange(t.Members.Count, 1, wishes.Size));
        }

        Assert.NotEmpty(TeamSheet.Of(phone, kinship, _ => false, new()).Teams);
        var none = TeamSheet.Of(phone, kinship, _ => false, new(new HashSet<string>()));
        Assert.Empty(none.Teams);
        Assert.EndsWith("Tick the classes you have unlocked.", none.Summary, StringComparison.Ordinal);

        var drawings = CatDrawings.Load(small);
        Assert.All(TeamSheet.Classes(phone.Catalog), c => Assert.NotNull(drawings.Icon(TeamSheet.Collar(c.Id), phone.Cats.Values.First().Record.Appearance)));
    }
}
