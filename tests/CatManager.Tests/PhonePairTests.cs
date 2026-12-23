using System.Globalization;
using CatManager.Analytics;
using CatManager.Breeding.Genetics;
using CatManager.Breeding.Inheritance;
using CatManager.Breeding.Rooms;
using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CatManager.Core.Models;
using CatManager.GameData;
using CatManager.SaveParser;
using CatManager.Skia;
using CatManager.Sync;
using CatManager.Tests.Support;

namespace CatManager.Tests;

public class PhonePairTests
{
    /// <summary>With only the files the phone keeps, every pair of living cats gets the figures the desktop gets from the full game.</summary>
    [GameInstalledFact]
    public async Task The_phone_and_the_desktop_predict_the_same_kittens()
    {
        var full = GpakArchive.Open(GameInstall.Package!);
        var snapshot = await new SaveFileReader().ReadAsync(GameInstall.Save("steamcampaign01.sav")!);
        var small = GpakArchive.Over("phone", PhoneGameData.Select(full, snapshot.Cats.Values.Select(c => c.Appearance.Voice)), full.Read);
        var phone = ColonyModel.Build(snapshot, GameCatalog.Load(small, "en"));
        var desktop = ColonyModel.Build(snapshot, GameCatalog.Load(full, "en"));
        var planner = new PairPlanner(phone);
        var kinship = new KinshipCalculator(snapshot.Pedigree);
        var pool = ParentGenetics.InbreedingDisorderPool(desktop.Catalog);

        var rooms = RoomCalculator.Compute(snapshot, desktop.Catalog).Rooms;
        Assert.Equal(rooms.Select(r => (r.Room, r.Stimulation, r.IsComplete)), planner.Rooms.Select(r => (r.Room, r.Stimulation, r.IsComplete)));

        var pairs = 0;
        foreach (var a in planner.Candidates(null, null, true))
        {
            foreach (var b in planner.Candidates(a, null, true))
            {
                pairs++;
                Assert.True(PairPlanner.SexesMatch(a, b));
                var expected = InheritanceCalculator.Predict(ParentGenetics.From(desktop.Cats[a.Id].Record, desktop.Catalog), ParentGenetics.From(desktop.Cats[b.Id].Record, desktop.Catalog),
                    new BreedingConditions(12, kinship.Kinship(a.Id, b.Id), pool));
                var got = planner.Predict(a, b, 12);
                Assert.Equal(expected.Stats, got.Stats);
                Assert.Equal(expected.Actives, got.Actives);
                Assert.Equal(expected.Passives, got.Passives);
                Assert.Equal(expected.Disorders, got.Disorders);
                Assert.Equal(expected.AnyDisorderChance, got.AnyDisorderChance);
                Assert.Equal(expected.Parts.SelectMany(p => p.Outcomes), got.Parts.SelectMany(p => p.Outcomes));
                Assert.Equal(expected.TwinChance, got.TwinChance);
            }
        }

        Assert.True(pairs > 0);
    }

    [GameInstalledFact]
    public async Task The_phone_ranks_pairs_like_the_desktop_and_explains_the_points()
    {
        var snapshot = await new SaveFileReader().ReadAsync(GameInstall.Save("steamcampaign01.sav")!);
        var colony = ColonyModel.Build(snapshot, GameCatalog.Load(GpakArchive.Open(GameInstall.Package!), "en"));
        var planner = new PairPlanner(colony);
        var traits = RankingGoals.Traits(colony);
        Assert.Equal(traits.Count, traits.Select(t => t.Label).Distinct().Count());
        var titles = RankingGoals.Standard.Select(o => o.Objective.Title).ToHashSet();
        Assert.All(RankingGoals.Presets, p => Assert.All(p.Weights.Keys, k => Assert.Contains(k, titles)));

        List<PairObjective> objectives = [.. RankingGoals.Standard.Select(o => o.Objective).Where(o => o.Weight > 0), traits[0].Objective with { Weight = RankingGoals.TraitWeight }];
        var desktop = PairRanker.Rank(colony, new KinshipCalculator(snapshot.Pedigree), RoomCalculator.Compute(snapshot, colony.Catalog), objectives, new PairRankingOptions());
        var phone = planner.Rank(objectives, null, 5);
        Assert.Equal(desktop.Pairs.Take(5).Select(p => (p.A.Id, p.B.Id, p.Score, p.Stimulation)), phone.Pairs.Select(p => (p.A.Id, p.B.Id, p.Score, p.Stimulation)));
        Assert.Equal(desktop.SkippedNoStimulation > 0, PairPlanner.Summary(phone).Contains("left out", StringComparison.Ordinal));
        Assert.Equal(objectives.Count, PairPlanner.Why(phone.Pairs[0]).Split("Gives ").Length - 1);

        // Without the game's files no room has a known Stimulation, so nothing is ranked until the user enters one.
        var bare = new PairPlanner(ColonyModel.Build(snapshot, new EmptyGameCatalog("test")));
        Assert.Empty(bare.Rank(objectives, null, 5).Pairs);
        Assert.NotEmpty(bare.Rank(objectives, 5, 5).Pairs);
    }

    [GameInstalledFact]
    public async Task The_sheet_says_what_was_predicted_and_warns()
    {
        var snapshot = await new SaveFileReader().ReadAsync(GameInstall.Save("steamcampaign01.sav")!);
        var colony = ColonyModel.Build(snapshot, GameCatalog.Load(GpakArchive.Open(GameInstall.Package!), "en"));
        var planner = new PairPlanner(colony);
        var a = planner.Candidates(null, null, true).First(c => c.Record.Sex == Sex.Male);
        var b = planner.Candidates(a, null, true)[0];
        var p = planner.Predict(a, b, 20);
        var sheet = planner.Of(a, b, 20, null, 7);
        Assert.Null(sheet.Warning);
        Assert.Equal(7, sheet.Stats.Count);
        Assert.All(p.Stats.Zip(sheet.Stats), x => Assert.Equal((x.First.FromA, x.First.FromB), (x.Second.A, x.Second.B)));
        Assert.Contains((p.AnyDisorderChance * 100).ToString("0.0", CultureInfo.InvariantCulture) + " %", sheet.Sections.Single(s => s.Title == "The kitten").Lines.Single(l => l.Title == "Any disorder").Detail, StringComparison.Ordinal);
        Assert.Equal(10, sheet.Sections.Single(s => s.Title == "Body parts").Lines.Count);

        var same = planner.Candidates(a, null, false).First(c => c.Record.Sex == Sex.Male);
        Assert.DoesNotContain(same.Id, planner.Candidates(a, null, true).Select(c => c.Id));
        Assert.Contains("same sex", planner.Of(a, same, 20, null, 7).Warning, StringComparison.Ordinal);
        Assert.DoesNotContain(a.Id, planner.Candidates(a, null, false).Select(c => c.Id));

        // A parent and its kitten share the parent as ancestor.
        var kitten = colony.Cats.Values.First(c => c.Parents.Any(colony.Cats.ContainsKey));
        var parent = colony.Cats[kitten.Parents.First(colony.Cats.ContainsKey)];
        Assert.Contains(planner.Of(parent, kitten, 0, null, 7).Sections.Single(s => s.Title == "Shared ancestors").Lines, l => l.Title == parent.Name);

        if (planner.Rooms.FirstOrDefault(r => r.Cats.Count > 1) is { } room)
        {
            Assert.Equal(room, planner.SharedRoom(room.Cats[0], room.Cats[1]));
        }

        // Without the game's files the furniture is unknown, and no room may pretend to have Stimulation 0.
        Assert.Empty(new PairPlanner(ColonyModel.Build(snapshot, new EmptyGameCatalog("test"))).Rooms);
    }
}
