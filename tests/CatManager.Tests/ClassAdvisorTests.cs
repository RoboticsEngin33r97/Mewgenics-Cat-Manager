using CatManager.Analytics;
using CatManager.Breeding.Genetics;
using CatManager.Breeding.Inheritance;
using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CatManager.Core.Models;
using CatManager.Core.Save;
using CatManager.GameData;

namespace CatManager.Tests;

/// <summary>Class data, class scores, and the chance of a kitten suitable for a class. Uses <see cref="ColonyTests.Colony"/>.</summary>
public sealed class ClassAdvisorTests
{
    private static readonly ClassInfo TankLike = new("Tank", "Tank",
        new Dictionary<StatKind, int> { [StatKind.Constitution] = 4, [StatKind.Intelligence] = -1, [StatKind.Dexterity] = -1 },
        [StatKind.Constitution, StatKind.Strength, StatKind.Speed], false);

    private static ClassProfile Only(StatKind k) => new(TankLike, Enum.GetValues<StatKind>().ToDictionary(s => s, s => s == k ? 1.0 : 0));

    private static (ColonyModel Colony, KinshipCalculator Kin) Fixture()
    {
        var colony = ColonyTests.Colony();
        return (colony, new KinshipCalculator(colony.Snapshot.Pedigree));
    }

    [Fact]
    public void Class_data_is_read_from_the_class_files()
    {
        var text = GameTextTable.Parse("KEY,en\nCAT_CLASS_TANK_NAME,Tanky\n");
        var gon = GonParser.Parse("""
            Tank {
                meta { name "CAT_CLASS_TANK_NAME" }
                stat_mods {
                    con 4
                    int -1
                }
                levelup_stats [con str spd]
            }
            NotAClass { meta { name "X" } }
            """);
        var catalog = GameCatalog.FromParts(text, [("data/classes/classes.gon", gon)]);
        var c = Assert.Single(catalog.Classes);
        Assert.Equal("Tank", c.Id);
        Assert.Equal("Tanky", c.Name);
        Assert.Equal(4, c.StatModifiers[StatKind.Constitution]);
        Assert.Equal(-1, c.StatModifiers[StatKind.Intelligence]);
        Assert.Equal([StatKind.Constitution, StatKind.Strength, StatKind.Speed], c.LevelUpStats);
        Assert.False(c.Advanced);
    }

    [Fact]
    public void Starting_weights_are_collar_bonus_plus_one_for_a_level_up_stat()
    {
        var p = ClassProfile.FromGameData(TankLike);
        Assert.Equal(5, p.Weights[StatKind.Constitution]);
        Assert.Equal(1, p.Weights[StatKind.Strength]);
        Assert.Equal(1, p.Weights[StatKind.Speed]);
        Assert.Equal(0, p.Weights[StatKind.Intelligence]);
        Assert.Equal(0, p.Weights[StatKind.Dexterity]);
        Assert.Equal(7, p.TotalWeight);
        Assert.StartsWith("CON 5 (collar +4, level-up)", p.DescribeSource(), StringComparison.Ordinal);
    }

    [Fact]
    public void Cats_are_ranked_by_the_weighted_mean_of_their_stats()
    {
        var (colony, _) = Fixture();
        var p = ClassProfile.FromGameData(TankLike);
        var ranked = ClassAdvisor.RankCats(colony.Cats.Values, p);
        var best = ranked[0];
        Assert.Equal(1, best.Cat.Id.Value); // STR/DEX/CON 7
        Assert.Equal((5 * 7 + 7 + 3) / 7.0, best.Score, 12);
        Assert.True(ranked.Zip(ranked.Skip(1)).All(x => x.First.Score >= x.Second.Score));
    }

    [Fact]
    public void The_default_threshold_is_the_third_best_base_score()
    {
        var (colony, _) = Fixture();
        var ranked = ClassAdvisor.RankCats(colony.Cats.Values, Only(StatKind.Strength));
        var expected = ranked.Select(c => c.BaseScore).OrderDescending().ElementAt(2);
        Assert.Equal(expected, ClassAdvisor.DefaultThreshold(ranked));
        Assert.Equal(ranked.Max(c => c.BaseScore), ClassAdvisor.DefaultThreshold(ranked, 1));
        Assert.Null(ClassAdvisor.DefaultThreshold([]));
    }

    private static BreedingPrediction Predict(ColonyModel colony, long a, long b, int stimulation = 0)
    {
        var ga = ParentGenetics.From(colony.Cats[new CatId(a)].Record, colony.Catalog);
        var gb = ParentGenetics.From(colony.Cats[new CatId(b)].Record, colony.Catalog);
        return InheritanceCalculator.Predict(ga, gb, new BreedingConditions(stimulation, 0));
    }

    [Fact]
    public void The_kitten_score_distribution_is_exact()
    {
        var (colony, _) = Fixture();
        var p = Predict(colony, 1, 2, stimulation: 10);
        var target = new ClassTarget(ClassProfile.FromGameData(TankLike), 6, RequireNoDisorder: false);
        var dist = target.Distribution(p);
        Assert.Equal(1, dist.Sum(d => d.Chance), 12);

        // By hand: the score is (5·CON + STR + SPD) / 7 and each stat comes from one parent independently.
        double S(StatKind k, bool fromA) => p.Stats.Single(s => s.Stat == k) is var s ? (fromA ? s.FromA : s.FromB) : 0;
        double P(StatKind k, bool fromA) => p.Stats.Single(s => s.Stat == k) is var s ? (s.FromA == s.FromB ? (fromA ? 1 : 0) : fromA ? s.ChanceFromA : s.ChanceFromB) : 0;
        double expectedAtLeast = 0, expectedMean = 0;
        foreach (var con in new[] { true, false })
        {
            foreach (var str in new[] { true, false })
            {
                foreach (var spd in new[] { true, false })
                {
                    var chance = P(StatKind.Constitution, con) * P(StatKind.Strength, str) * P(StatKind.Speed, spd);
                    var score = (5 * S(StatKind.Constitution, con) + S(StatKind.Strength, str) + S(StatKind.Speed, spd)) / 7;
                    expectedMean += chance * score;
                    expectedAtLeast += score >= 6 - 1e-9 ? chance : 0;
                }
            }
        }

        var o = target.Outlook(p);
        Assert.Equal(expectedMean, o.Expected, 12);
        Assert.Equal(expectedAtLeast, o.ChanceAtLeast, 12);
        Assert.Equal(o.ChanceAtLeast, o.ChanceSuitable, 12);
        Assert.InRange(expectedAtLeast, 0.01, 0.99);
    }

    [Fact]
    public void Requiring_no_disorder_multiplies_by_the_chance_of_none()
    {
        var (colony, _) = Fixture();
        var p = Predict(colony, 1, 2, stimulation: 10); // cat 2 carries disorders
        Assert.True(p.AnyDisorderChance > 0);
        var loose = new ClassTarget(ClassProfile.FromGameData(TankLike), 6, false).Outlook(p);
        var strict = new ClassTarget(ClassProfile.FromGameData(TankLike), 6, true).Outlook(p);
        Assert.Equal(loose.ChanceAtLeast * (1 - p.AnyDisorderChance), strict.ChanceSuitable, 12);
    }

    [Fact]
    public void The_suitable_kitten_chance_agrees_with_monte_carlo()
    {
        var (colony, _) = Fixture();
        var ga = ParentGenetics.From(colony.Cats[new CatId(1)].Record, colony.Catalog);
        var gb = ParentGenetics.From(colony.Cats[new CatId(2)].Record, colony.Catalog);
        var conditions = new BreedingConditions(10, 0);
        var p = InheritanceCalculator.Predict(ga, gb, conditions);
        var profile = ClassProfile.FromGameData(TankLike);
        var target = new ClassTarget(profile, 6, true);
        var rng = new Random(11);
        const int n = 200_000;
        var hits = 0;
        for (var i = 0; i < n; i++)
        {
            var k = KittenSimulator.Draw(ga, gb, conditions, rng);
            var score = profile.Score(s => k.Stats[(int)s]);
            if (score >= target.Threshold - 1e-9 && k.Disorders.Count == 0 && !k.InbreedingDisorder)
            {
                hits++;
            }
        }

        var chance = target.Chance(p);
        var se = Math.Sqrt(chance * (1 - chance) / n);
        Assert.InRange((double)hits / n, chance - 5 * se - 1e-9, chance + 5 * se + 1e-9);
    }

    [Fact]
    public void Best_pairs_are_ordered_by_the_chance_of_a_suitable_kitten()
    {
        var (colony, kin) = Fixture();
        var target = new ClassTarget(Only(StatKind.Dexterity), 7, false);
        var r = ClassAdvisor.BestPairs(colony, kin, null, target, new PairRankingOptions(FallbackStimulation: 0, LivingOnly: false, CompatibleSexOnly: false, Keep: 5));
        Assert.Equal(5, r.Pairs.Count);
        Assert.True(r.Pairs.Zip(r.Pairs.Skip(1)).All(x => x.First.Outlook.ChanceSuitable >= x.Second.Outlook.ChanceSuitable));
        // Only cat 1 has DEX 7 (the others 6), so every pair that can reach 7 includes it.
        Assert.All(r.Pairs.Where(x => x.Outlook.ChanceSuitable > 0), x => Assert.True(x.Pair.A.Id.Value == 1 || x.Pair.B.Id.Value == 1));
        Assert.True(r.Pairs[0].Outlook.ChanceSuitable > 0);
    }

    [Fact]
    public void Best_pairs_skip_pairs_without_a_known_stimulation()
    {
        var (colony, kin) = Fixture();
        var target = new ClassTarget(Only(StatKind.Strength), 5, false);
        var r = ClassAdvisor.BestPairs(colony, kin, null, target, new PairRankingOptions(LivingOnly: false));
        Assert.Empty(r.Pairs);
        Assert.True(r.SkippedNoStimulation > 0);
    }

    [Fact]
    public void Only_collarless_cats_in_the_house_can_take_a_class_but_all_living_cats_are_parents()
    {
        const ulong Owned = (ulong)CatStatusBits.Owned;
        var records = new[]
        {
            ColonyTests.Cat(1, b => { b.Sex = 0; b.Collar = "Hunter"; b.Flags = Owned | (ulong)CatStatusBits.Retired; }),
            ColonyTests.Cat(2, b => { b.Sex = 1; b.Collar = "Colorless"; b.Flags = Owned; }),
            ColonyTests.Cat(3, b => { b.Sex = 1; b.Collar = "Tank"; b.Flags = Owned; }),
            ColonyTests.Cat(4, b => { b.Sex = 1; b.Collar = "Colorless"; b.Flags = Owned | (ulong)CatStatusBits.OnAdventure; }),
        };
        var pedigree = records.Select(r => new PedigreeEntry(r.Id, null, null, 0)).ToList();
        var house = records.Take(3).Select(r => new HouseAssignment(r.Id, "Floor1_Large", 0, 0, 0));
        var snapshot = ColonyTests.Snapshot(records, pedigree, house);
        var colony = ColonyModel.Build(snapshot, new EmptyGameCatalog("test"));
        var kin = new KinshipCalculator(snapshot.Pedigree);

        Assert.Equal([2], colony.Cats.Values.Where(ClassAdvisor.CanTakeClass).Select(c => c.Id.Value));
        Assert.Equal(CatStatus.OnAdventure, colony.Cats[new CatId(4)].Whereabouts.Status);

        var target = new ClassTarget(Only(StatKind.Strength), 0, RequireNoDisorder: false);
        var r = ClassAdvisor.BestPairs(colony, kin, null, target, new PairRankingOptions(FallbackStimulation: 50, LivingOnly: true, CompatibleSexOnly: true, Keep: 5));
        // The retired Hunter (1) pairs with every living female: the collarless one, the Tank and the adventurer.
        Assert.Equal(3, r.Pairs.Count);
        Assert.All(r.Pairs, p => Assert.Contains(new CatId(1), new[] { p.Pair.A.Id, p.Pair.B.Id }));
    }

    [Fact]
    public void Best_and_worst_pairs_come_with_reasons()
    {
        const ulong Owned = (ulong)CatStatusBits.Owned;
        int[] Str(int v) => [v, 3, 3, 3, 3, 3, 3];
        var records = new[]
        {
            ColonyTests.Cat(1, b => { b.Sex = 0; b.Flags = Owned; b.Heritable = Str(7); }),
            ColonyTests.Cat(2, b => { b.Sex = 1; b.Flags = Owned; b.Heritable = Str(7); }),
            ColonyTests.Cat(3, b => { b.Sex = 1; b.Flags = Owned; b.Heritable = Str(3); }),
            ColonyTests.Cat(4, b => { b.Sex = 0; b.Flags = Owned; b.Heritable = Str(3); }),
        };
        var pedigree = records.Select(r => new PedigreeEntry(r.Id, null, null, 0)).ToList();
        var house = records.Select(r => new HouseAssignment(r.Id, "Floor1_Large", 0, 0, 0));
        var snapshot = ColonyTests.Snapshot(records, pedigree, house);
        var colony = ColonyModel.Build(snapshot, new EmptyGameCatalog("test"));
        var target = new ClassTarget(Only(StatKind.Strength), 7, RequireNoDisorder: false);

        var r = ClassAdvisor.BestPairs(colony, new KinshipCalculator(snapshot.Pedigree), null, target,
            new PairRankingOptions(FallbackStimulation: 50, LivingOnly: true, CompatibleSexOnly: true, Keep: 2));

        Assert.Equal(2, r.Pairs.Count);
        var best = r.Pairs[0];
        Assert.Equal([1, 2], new[] { best.Pair.A.Id.Value, best.Pair.B.Id.Value }.Order());
        var good = PairReasons.Of(best, target);
        Assert.Equal(ReasonKind.Good, good[0].Kind);
        Assert.Contains(good, x => x.Kind == ReasonKind.Good && x.Brief == "STR 7 sure");
        Assert.Contains(good, x => x.Brief == "unrelated");

        // The strongest pro is the sure main stat; the outcome is not repeated among the pros.
        var pros = PairReasons.Pros(good);
        Assert.Equal("STR 7 sure", pros[0].Brief);
        Assert.InRange(pros.Count, 1, 3);
        Assert.DoesNotContain(good[0], pros);

        // 4 pairs, 2 best: the worst list holds the other 2, starting with the two STR 3 cats.
        Assert.Equal(2, r.Worst.Count);
        Assert.Empty(r.Worst.Intersect(r.Pairs));
        var worst = r.Worst[0];
        Assert.Equal([3, 4], new[] { worst.Pair.A.Id.Value, worst.Pair.B.Id.Value }.Order());
        var bad = PairReasons.Of(worst, target);
        Assert.Equal((ReasonKind.Bad, "cannot reach 7"), (bad[0].Kind, bad[0].Brief));
        Assert.Contains(bad, x => x.Kind == ReasonKind.Bad && x.Brief == "STR only 3");
        Assert.StartsWith("STR only 3", PairReasons.Brief(PairReasons.Cons(bad)), StringComparison.Ordinal);

        // A pair where only one parent is strong depends on luck.
        var mixed = PairReasons.Of(r.Worst[1], target);
        Assert.Contains(mixed, x => x.Kind == ReasonKind.Mixed && x.Brief.StartsWith("STR 7:", StringComparison.Ordinal));

        // ... and that gamble on the only weighted stat is its strongest con.
        Assert.StartsWith("STR 7:", PairReasons.Cons(mixed)[0].Brief, StringComparison.Ordinal);
    }

    [Fact]
    public void Pros_and_cons_are_the_three_strongest_of_each_kind_strongest_first()
    {
        PairReason R(ReasonKind kind, string brief, double strength) => new(kind, brief, brief, strength);
        var reasons = new[]
        {
            R(ReasonKind.Good, "outcome", 1),
            R(ReasonKind.Good, "small pro", 0.1),
            R(ReasonKind.Bad, "big con", 0.9),
            R(ReasonKind.Good, "big pro", 0.8),
            R(ReasonKind.Mixed, "luck", 0.4),
            R(ReasonKind.Good, "mid pro", 0.5),
            R(ReasonKind.Good, "tiny pro", 0.05),
            R(ReasonKind.Bad, "small con", 0.2),
            R(ReasonKind.Bad, "tiny con", 0.01),
        };

        Assert.Equal(["big pro", "mid pro", "small pro"], PairReasons.Pros(reasons).Select(r => r.Brief));
        Assert.Equal(["big con", "luck", "small con"], PairReasons.Cons(reasons).Select(r => r.Brief));
        Assert.Equal("big pro · mid pro · small pro", PairReasons.Brief(PairReasons.Pros(reasons)));
        Assert.Equal("–", PairReasons.Brief(PairReasons.Cons([reasons[0]])));
    }

    [Fact]
    public void A_cat_gets_the_classes_ranked_by_how_well_its_stats_fit()
    {
        const ulong Owned = (ulong)CatStatusBits.Owned;
        var strong = new ClassInfo("Fighter", "Fighter", new Dictionary<StatKind, int> { [StatKind.Strength] = 2 }, [StatKind.Strength], false);
        var smart = new ClassInfo("Mage", "Mage", new Dictionary<StatKind, int> { [StatKind.Intelligence] = 2 }, [StatKind.Intelligence], false);
        var none = new ClassInfo("Colorless", "Collarless", new Dictionary<StatKind, int>(), [], false);
        var records = new[]
        {
            // The cat to place: INT 7, STR 3.
            ColonyTests.Cat(1, b => { b.Sex = 0; b.Flags = Owned; b.Collar = "Colorless"; b.Heritable = [3, 3, 3, 7, 3, 3, 3]; }),
            // Two living Mages, one weaker and one stronger; a dead Mage does not count.
            ColonyTests.Cat(2, b => { b.Sex = 1; b.Flags = Owned; b.Collar = "Mage"; b.Heritable = [3, 3, 3, 5, 3, 3, 3]; }),
            ColonyTests.Cat(3, b => { b.Sex = 1; b.Flags = Owned; b.Collar = "Mage"; b.Heritable = [3, 3, 3, 9, 3, 3, 3]; }),
            ColonyTests.Cat(4, b => { b.Sex = 1; b.Flags = Owned | (ulong)CatStatusBits.Dead; b.Collar = "Mage"; b.Heritable = [3, 3, 3, 1, 3, 3, 3]; }),
        };
        var pedigree = records.Select(r => new PedigreeEntry(r.Id, null, null, 0)).ToList();
        var house = records.Take(3).Select(r => new HouseAssignment(r.Id, "Floor1_Large", 0, 0, 0));
        var colony = ColonyModel.Build(ColonyTests.Snapshot(records, pedigree, house), new EmptyGameCatalog("test"));

        var fits = ClassAdvisor.ClassesFor(colony.Cats[new CatId(1)], [strong, none, smart], colony.Cats.Values);

        Assert.Equal(["Mage", "Fighter"], fits.Select(f => f.Class.Id)); // Collarless is not offered
        Assert.Equal(7, fits[0].Candidate.Score, 12);
        Assert.Equal((2, 1), (fits[0].Holders, fits[0].Beaten));
        Assert.Equal((0, 0), (fits[1].Holders, fits[1].Beaten));
    }
}
