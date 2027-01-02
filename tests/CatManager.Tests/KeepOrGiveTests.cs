using System.Text;
using CatManager.Analytics;
using CatManager.Breeding.Genetics;
using CatManager.Breeding.Inheritance;
using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CatManager.Core.Models;
using CatManager.Core.Save;
using CatManager.GameData;
using CatManager.SaveParser;
using CatManager.SaveParser.Records;
using CatManager.Tests.Support;
using Xunit;

namespace CatManager.Tests;

public class KeepOrGiveTests
{
    private const ulong Owned = (ulong)CatStatusBits.Owned;
    private const ulong Retired = (ulong)CatStatusBits.Retired;
    private static readonly int[] Plain = [1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1];
    private static readonly int[] NoInjuries = new int[16];

    private static ColonyModel Colony(params CatRecord[] records)
    {
        var pedigree = records.Select(r => new PedigreeEntry(r.Id, null, null, 0)).ToList();
        var house = records.Select(r => new HouseAssignment(r.Id, "Floor1_Large", 0, 0, 0));
        return ColonyModel.Build(ColonyTests.Snapshot(records, pedigree, house), new EmptyGameCatalog("test"));
    }

    private static GiftRecipient Recipient(DepartureRecipient npc, FavorStep? next = null) =>
        new(npc, npc.ToString(), "", "", FormulaConfidence.Documented, 0, null, next, true);

    [Fact]
    public void Each_character_takes_the_cats_it_asks_for()
    {
        // Day 30. A healthy kitten born yesterday, and a retired, injured ten-day-old cat with a disorder.
        var colony = Colony(
            ColonyTests.Cat(1, b => { b.Flags = Owned; b.Birthday = 29; b.Injuries = NoInjuries; b.InjuryStats = new int[7];
                b.Disorders = [("None", 1), ("None", 1)]; b.PartIndices = Plain; b.Lifestage = 0; }),
            ColonyTests.Cat(2, b => { b.Flags = Owned | Retired; b.Birthday = 20; b.Disorders = [("Paranoia", 1), ("None", 1)]; b.PartIndices = Plain; }));
        var kitten = colony.Cats[new CatId(1)];
        var veteran = colony.Cats[new CatId(2)];
        var butchStep = new FavorStep("upgrade_storage_x", 10, null, null, false, null, 1, 4, null);

        bool? Takes(DepartureRecipient npc, CatOverview cat, FavorStep? next = null) => KeepOrGiveAdvisor.Fit(Recipient(npc, next), cat).Fits;

        Assert.True(Takes(DepartureRecipient.Tink, kitten));
        Assert.False(Takes(DepartureRecipient.Tink, veteran));
        Assert.False(Takes(DepartureRecipient.Tracy, kitten));
        Assert.True(Takes(DepartureRecipient.Tracy, veteran));
        Assert.False(Takes(DepartureRecipient.BabyJack, kitten));
        Assert.True(Takes(DepartureRecipient.BabyJack, veteran));
        Assert.False(Takes(DepartureRecipient.DrBeanies, kitten));
        Assert.True(Takes(DepartureRecipient.DrBeanies, veteran));
        Assert.False(Takes(DepartureRecipient.Frank, kitten));
        Assert.True(Takes(DepartureRecipient.Frank, veteran));
        Assert.False(Takes(DepartureRecipient.Butch, kitten));
        Assert.True(Takes(DepartureRecipient.Butch, veteran));

        // The test cat has reached act 1, chapter 3; a step asking for chapter 4 is out of reach.
        var butch = KeepOrGiveAdvisor.Fit(Recipient(DepartureRecipient.Butch, butchStep), veteran);
        Assert.False(butch.Fits);
        Assert.Contains("act 1, chapter 4", butch.Why, StringComparison.Ordinal);

        // Tracy's age comes from her next step.
        var tracyStep = new FavorStep("tracy_blankcollar1", 10, null, null, false, 11, null, null, null);
        Assert.False(Takes(DepartureRecipient.Tracy, veteran, tracyStep));
    }

    [Fact]
    public void As_many_cats_are_kept_as_there_are_places_and_protected_cats_always()
    {
        var colony = Colony(ColonyTests.Cat(1));
        var advice = new KeepAdvice(colony.Cats[new CatId(1)], 0.5, KeepVerdict.Keep, [], [], null, true);

        Assert.Equal([KeepVerdict.Keep, KeepVerdict.Keep, KeepVerdict.GiveAway], Enumerable.Range(2, 3).Select(i => KeepOrGiveAdvisor.VerdictAt(i, 4, advice)));
        Assert.Equal(KeepVerdict.Keep, KeepOrGiveAdvisor.VerdictAt(7, 4, advice with { Favourite = true }));
        Assert.Equal(KeepVerdict.Keep, KeepOrGiveAdvisor.VerdictAt(7, 4, advice with { BestAt = "Tank" }));
        Assert.Equal(KeepVerdict.Consider, KeepOrGiveAdvisor.VerdictAt(7, 4, advice with { HasUniqueMutation = true }));
        Assert.Equal(KeepVerdict.Consider, KeepOrGiveAdvisor.VerdictAt(0, 4, advice with { Weak = true }));
        Assert.Equal(KeepVerdict.GiveAway, KeepOrGiveAdvisor.VerdictAt(4, 4, advice with { Weak = true }));
    }

    [Fact]
    public void A_cat_beaten_on_every_stat_scores_lower_and_says_by_whom()
    {
        var colony = Colony(
            ColonyTests.Cat(1, b => { b.Name = "Strong"; b.Sex = 0; b.Heritable = [7, 7, 7, 7, 7, 7, 7]; b.PartIndices = Plain; b.Passives = [("None", 1), ("None", 1)]; }),
            ColonyTests.Cat(2, b => { b.Name = "Weak"; b.Sex = 1; b.Heritable = [5, 5, 5, 5, 5, 5, 5]; b.PartIndices = Plain; b.Passives = [("None", 1), ("None", 1)]; }));

        var result = KeepOrGiveAdvisor.Advise(colony, new KinshipCalculator(colony.Snapshot.Pedigree));

        Assert.Equal(["Strong", "Weak"], result.Cats.Select(c => c.Cat.Name));
        var weak = result.Cats[1];
        Assert.Contains(weak.Reasons, r => r.Brief == "Outclassed" && r.Text.Contains("Strong", StringComparison.Ordinal));
        Assert.True(result.Cats[0].Score > weak.Score);
    }

    [Fact]
    public void Npc_progress_reads_each_characters_steps_and_stops_at_other_data()
    {
        static void Str(BinaryWriter w, string s)
        {
            w.Write((ulong)s.Length);
            w.Write(Encoding.ASCII.GetBytes(s));
        }

        static void Block(BinaryWriter w, string[] reached, string next, int progress, bool accepting, bool unlocked)
        {
            w.Write((ulong)reached.Length);
            foreach (var r in reached)
            {
                Str(w, r);
                w.Write(1u);
            }

            Str(w, next);
            w.Write(0u);
            w.Write(progress);
            w.Write(0u);
            w.Write((byte)0);
            w.Write(0u);
            w.Write(accepting);
            w.Write(unlocked);
            w.Write(new byte[36]);
        }

        using var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms, Encoding.ASCII, leaveOpen: true))
        {
            w.Write(38u);
            Block(w, [], "beanies_quests_intro", 0, false, false);
            Block(w, ["jack_shopupgrade1"], "jack_shopupgrade2", 2, true, true);
            w.Write(3UL); // other data: a count followed by something that is not a step id
            w.Write(0x0000000F00000004UL);
        }

        var npcs = NpcProgressReader.Read(ms.ToArray());

        Assert.Equal(2, npcs.Count);
        Assert.Equal(new NpcProgress([], "beanies_quests_intro", 0, false, false), npcs[0] with { ReachedSteps = [] });
        Assert.Equal(["jack_shopupgrade1"], npcs[1].ReachedSteps);
        Assert.Equal(("jack_shopupgrade2", 2, true, true), (npcs[1].NextStep, npcs[1].Progress, npcs[1].AcceptingCats, npcs[1].Unlocked));
    }

    [GameInstalledFact]
    public async Task The_saves_favor_counts_match_the_cats_given_to_each_character()
    {
        var catalog = GameCatalog.Load(GpakArchive.Open(GameInstall.Package!));
        var tink = catalog.FavorTables.Single(t => t.Npc == "Tink");
        Assert.Equal((1, 10), (tink.Steps[0].Favor, tink.Steps.Single(s => s.Id == "tink_basestats").Favor));
        Assert.All(catalog.FavorTables.Single(t => t.Npc == "Tracy").Steps, s => Assert.Equal(5, s.RequiredAge));
        var butch2 = catalog.FavorTables.Single(t => t.Npc == "Butch").Steps.Single(s => s.Id == "upgrade_storage_2");
        Assert.Equal((1, 2), (butch2.RequiredAct, butch2.RequiredChapter));
        Assert.Contains(tink.Steps, s => s.RepeatsForever);

        var snapshot = await new SaveFileReader().ReadAsync(GameInstall.Save("steamcampaign01.sav")!);
        var colony = ColonyModel.Build(snapshot, catalog);
        Assert.True(snapshot.NpcProgress.Count >= 7);

        foreach (var r in KeepOrGiveAdvisor.Recipients(colony).Where(r => r.TakesLivingCats))
        {
            Assert.NotNull(r.Progress);
            var table = catalog.FavorTables.Single(t => t.Steps.Any(s => s.Id == r.Progress!.NextStep));
            var counted = r.Progress!.ReachedSteps.Sum(id => table.Steps.First(s => s.Id == id).Favor) + r.Progress.Progress;
            Assert.True(counted == r.CatsSent, $"{r.Name}: npc_progress counts {counted}, the cats' flags {r.CatsSent}");
        }
    }

    [GameInstalledFact]
    public async Task Every_living_cat_gets_one_suggestion_and_only_cats_at_home_a_character()
    {
        var gpak = GpakArchive.Open(GameInstall.Package!);
        var snapshot = await new SaveFileReader().ReadAsync(GameInstall.Save("steamcampaign01.sav")!);
        var colony = ColonyModel.Build(snapshot, GameCatalog.Load(gpak));

        var result = KeepOrGiveAdvisor.Advise(colony, new KinshipCalculator(snapshot.Pedigree));

        var living = colony.Cats.Values.Count(c => c.Whereabouts.Status is CatStatus.InHouse or CatStatus.OnAdventure);
        Assert.Equal(living, result.Cats.Count);
        Assert.Equal(result.Cats.Count, result.Cats.Select(c => c.Cat.Id).Distinct().Count());
        Assert.All(result.Cats, a =>
        {
            Assert.InRange(a.Score, 0, 1);
            Assert.Equal(6, a.Gifts.Count);
            if (a.BestGift is { } g)
            {
                Assert.True(a.InHouse);
                Assert.True(g.Fits);
                Assert.True(g.Recipient.Accepting);
            }
        });
        Assert.Contains(result.Cats, a => a.Verdict == KeepVerdict.Keep);

        // With a place for everybody nobody has to go; with one place almost everybody does.
        var kinship = new KinshipCalculator(snapshot.Pedigree);
        Assert.DoesNotContain(KeepOrGiveAdvisor.Advise(colony, kinship, capacity: living).Cats, a => a.Verdict == KeepVerdict.GiveAway);
        Assert.All(KeepOrGiveAdvisor.Advise(colony, kinship, capacity: 1).Cats, a => Assert.True(a.Verdict != KeepVerdict.Keep || a.Protected));
    }
}
