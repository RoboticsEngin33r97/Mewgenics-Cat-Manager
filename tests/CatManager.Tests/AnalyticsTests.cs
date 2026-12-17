using CatManager.Analytics;
using CatManager.Breeding.Genetics;
using CatManager.Core.Colony;
using CatManager.Core.Models;

namespace CatManager.Tests;

/// <summary>Uses the pedigree of <see cref="ColonyTests.Colony"/>: 1 × 2 → 3, 4; 3 × 5 → 6; 6 × 4 → 7 (in the house).</summary>
public sealed class AnalyticsTests
{
    private static (ColonyModel Colony, KinshipCalculator Kin) Fixture()
    {
        var colony = ColonyTests.Colony();
        return (colony, new KinshipCalculator(colony.Snapshot.Pedigree));
    }

    private static CatId Id(long v) => new(v);

    // ---- Colony statistics --------------------------------------------------------------------------------------

    [Fact]
    public void Overview_counts_follow_the_cats_status()
    {
        var (colony, kin) = Fixture();
        var r = ColonyStatistics.Compute(colony, kin);
        Assert.Equal(9, r.Overview.Total);
        Assert.Equal(1, r.Overview.InHouse);
        Assert.Equal(1, r.Overview.Dead);
        Assert.Equal(1, r.Overview.Departed);
        Assert.Equal(r.Overview.Total, r.ByStatus.Sum(p => p.Value));
        Assert.Equal(1.0 / 9, r.DeathRate!.Value, 12);
    }

    [Fact]
    public void A_litter_is_the_kittens_of_one_pair_born_on_one_day()
    {
        var (colony, kin) = Fixture();
        var r = ColonyStatistics.Compute(colony, kin);
        // 3 and 4 share parents and birthday; 6 and 7 are litters of one.
        Assert.Equal(3, r.Overview.Litters);
        Assert.Equal(4.0 / 3, r.Overview.AverageLitterSize!.Value, 12);
    }

    [Fact]
    public void The_filter_restricts_every_statistic()
    {
        var (colony, kin) = Fixture();
        var r = ColonyStatistics.Compute(colony, kin, new StatisticsFilter { Statuses = new HashSet<CatStatus> { CatStatus.Dead } });
        Assert.Equal(1, r.CatsCovered);
        Assert.Equal(1, r.ByClass.Sum(p => p.Value));
        Assert.Equal(1, r.TotalBaseStatHistogram.Sum(p => p.Value));
    }

    [Fact]
    public void Histograms_have_a_bar_for_every_value_between_the_extremes()
    {
        var h = ColonyStatistics.Histogram([3, 7, 7]);
        Assert.Equal(["3", "4", "5", "6", "7"], h.Select(p => p.Label));
        Assert.Equal([1d, 0, 0, 0, 2], h.Select(p => p.Value));
    }

    [Fact]
    public void Founder_contributions_and_gene_diversity_of_the_living_cats()
    {
        var (colony, kin) = Fixture();
        var living = colony.Cats.Values.Where(ColonyStatistics.IsLiving).ToList();
        Assert.Equal([7], living.Select(c => c.Id.Value));
        var d = ColonyStatistics.Diversity(colony, kin, living);
        // Cat 7 carries 3/8 of founder 1, 3/8 of founder 2 and 1/4 of founder 5: fe = 1 / (9/64 + 9/64 + 4/64).
        Assert.Equal(3, d.Founders);
        Assert.Equal(64.0 / 22, d.EffectiveFounders!.Value, 12);
        Assert.Equal(1 - kin.Kinship(Id(7), Id(7)), d.GeneDiversity!.Value, 12);
        Assert.Equal(0, d.UnknownAncestryShare, 12);
    }

    [Fact]
    public void Unavailable_history_is_listed_not_invented()
    {
        var (colony, kin) = Fixture();
        var r = ColonyStatistics.Compute(colony, kin);
        Assert.Contains(r.Unavailable, u => u.Name.Contains("Expedition", StringComparison.Ordinal));
    }

    // ---- Cat evaluation -----------------------------------------------------------------------------------------

    [Fact]
    public void A_strong_fighter_scores_best_as_fighter_and_the_score_is_explained()
    {
        var (colony, _) = Fixture();
        var eval = new CatEvaluator(colony.Cats.Values);
        var fighter = RoleProfile.Defaults.Single(p => p.Name == "Fighter");
        var scores = colony.Cats.Values.Select(c => (c.Id, eval.Score(c, fighter))).ToList();
        var best = scores.MaxBy(s => s.Item2.Score);
        Assert.Equal(1, best.Id.Value);
        Assert.InRange(best.Item2.Score, 0, 100);
        Assert.Contains("Strength", best.Item2.Explain(), StringComparison.Ordinal);
        Assert.Contains(best.Item2.Components, c => c.Name == "Class" && c.Value == 1);
    }

    [Fact]
    public void Scores_follow_the_weights()
    {
        var (colony, _) = Fixture();
        var eval = new CatEvaluator(colony.Cats.Values);
        var cat = colony.Cats[Id(1)];
        var onlyClass = RoleProfile.Defaults[1] with { StatWeights = new Dictionary<StatKind, double>(), DisorderWeight = 0 };
        Assert.Equal(100, eval.Score(cat, onlyClass).Score, 12);
        Assert.Equal(0, eval.Score(colony.Cats[Id(2)], onlyClass).Score, 12);
    }

    // ---- Pair ranking -------------------------------------------------------------------------------------------

    [Fact]
    public void Pairs_without_a_known_stimulation_are_skipped_not_given_a_default()
    {
        var (colony, kin) = Fixture();
        var r = PairRanker.Rank(colony, kin, null, [new PairObjective(ObjectiveKind.ExpectedTotal, 1)], new PairRankingOptions(LivingOnly: false));
        Assert.Empty(r.Pairs);
        Assert.True(r.SkippedNoStimulation > 0);
    }

    [Fact]
    public void Ranking_by_low_inbreeding_puts_unrelated_pairs_first()
    {
        var (colony, kin) = Fixture();
        var r = PairRanker.Rank(colony, kin, null, [new PairObjective(ObjectiveKind.LowInbreeding, 1)],
            new PairRankingOptions(FallbackStimulation: 0, LivingOnly: false, CompatibleSexOnly: false));
        Assert.Equal(9 * 8 / 2, r.Evaluated);
        Assert.All(r.Pairs, p => Assert.InRange(p.Score, 0, 100));
        Assert.Equal(0, r.Pairs[0].Prediction.Conditions.Inbreeding);
        Assert.Equal(100, r.Pairs[0].Score, 12);
        var worst = r.Pairs[^1];
        Assert.Equal(r.Pairs.Max(p => p.Prediction.Conditions.Inbreeding), worst.Prediction.Conditions.Inbreeding);
        Assert.Equal(0, worst.Score, 12);
        Assert.Contains("Low inbreeding", worst.Explain(), StringComparison.Ordinal);
    }

    [Fact]
    public void Same_sex_pairs_are_skipped_unless_asked()
    {
        var (colony, kin) = Fixture();
        var r = PairRanker.Rank(colony, kin, null, [new PairObjective(ObjectiveKind.ExpectedTotal, 1)], new PairRankingOptions(FallbackStimulation: 0, LivingOnly: false));
        Assert.True(r.SkippedSameSex > 0);
        Assert.All(r.Pairs, p => Assert.True(p.A.Record.Sex != p.B.Record.Sex || p.A.Record.Sex == Sex.Neutral));
    }

    [Fact]
    public void Ranking_can_be_cancelled()
    {
        var (colony, kin) = Fixture();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var r = PairRanker.Rank(colony, kin, null, [new PairObjective(ObjectiveKind.ExpectedTotal, 1)],
            new PairRankingOptions(FallbackStimulation: 0, LivingOnly: false), cancellation: cts.Token);
        Assert.True(r.Cancelled);
    }

    [Theory]
    [InlineData(5, 0, 10, false, 0.5)]
    [InlineData(10, 0, 10, true, 0)]
    [InlineData(0, 0, 10, true, 1)]
    [InlineData(3, 3, 3, false, 1)]
    [InlineData(3, 3, 3, true, 1)]
    public void Normalisation_scales_between_worst_and_best_and_equal_values_get_the_full_share(double raw, double lo, double hi, bool lower, double expected) =>
        Assert.Equal(expected, PairRanker.Normalise(raw, lo, hi, lower), 12);

    [Fact]
    public void Role_fit_is_the_role_weighted_mean_of_expected_stats()
    {
        var (colony, kin) = Fixture();
        var tank = RoleProfile.Defaults[0];
        var r = PairRanker.Rank(colony, kin, null, [new PairObjective(ObjectiveKind.RoleFit, 1, Role: tank)],
            new PairRankingOptions(FallbackStimulation: 10, LivingOnly: false, CompatibleSexOnly: false));
        var p = r.Pairs[0];
        var expected = p.Prediction.Stats.Sum(s => tank.StatWeights[s.Stat] * s.Expected) / tank.StatWeights.Values.Sum();
        Assert.Equal(expected, p.Results[0].Raw, 12);
    }
}
