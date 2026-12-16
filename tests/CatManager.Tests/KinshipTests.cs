using CatManager.Breeding.Genetics;
using CatManager.Core.Models;
using CatManager.Core.Save;
using CatManager.SaveParser;
using CatManager.Tests.Support;

namespace CatManager.Tests;

public class KinshipTests
{
    private static CatId C(long id) => new(id);

    /// <summary>Pedigree from (child, parentA, parentB) rows; 0 = founder parent (-1 in the save). Stored COIs are 0 on purpose.</summary>
    private static PedigreeData Pedigree(params (long Child, long A, long B)[] rows) => new(
        rows.ToDictionary(r => C(r.Child), r => new PedigreeEntry(C(r.Child), r.A == 0 ? null : C(r.A), r.B == 0 ? null : C(r.B), 0)),
        [],
        new HashSet<CatId>());

    // Founders 1, 2, 3, 4, 5. Full siblings 6, 7 (of 1×2); half sibling 8 (of 1×3).
    // Cousins: 9 (6×4) and 10 (7×5). 11 = 6×7 (full sibs), 12 = 1×6 (parent × child), 13 = 8×6 (half sibs),
    // 14 = 9×10 (first cousins), 15 = 11×11's full sib 16 (= 6×7 again) → repeated sib mating.
    private static readonly PedigreeData Family = Pedigree(
        (1, 0, 0), (2, 0, 0), (3, 0, 0), (4, 0, 0), (5, 0, 0),
        (6, 1, 2), (7, 1, 2), (8, 1, 3), (9, 6, 4), (10, 7, 5),
        (11, 6, 7), (12, 1, 6), (13, 8, 6), (14, 9, 10), (16, 6, 7), (15, 11, 16));

    [Theory]
    [InlineData(1, 2, 0.0)] // unrelated founders
    [InlineData(6, 7, 0.25)] // full siblings
    [InlineData(1, 6, 0.25)] // parent and child
    [InlineData(6, 8, 0.125)] // half siblings
    [InlineData(9, 10, 0.0625)] // first cousins
    [InlineData(6, 9, 0.25)] // parent and child (other side unrelated)
    [InlineData(1, 9, 0.125)] // grandparent and grandchild
    [InlineData(6, 6, 0.5)] // self, not inbred
    public void Kinship_matches_textbook_values(long a, long b, double expected)
    {
        var k = new KinshipCalculator(Family);
        Assert.Equal(expected, k.Kinship(C(a), C(b)), 12);
        Assert.Equal(expected, k.Kinship(C(b), C(a)), 12);
    }

    [Theory]
    [InlineData(11, 0.25)]
    [InlineData(12, 0.25)]
    [InlineData(13, 0.125)]
    [InlineData(14, 0.0625)]
    [InlineData(15, 0.375)] // second generation of full-sib mating: 1/4 + 1/8
    [InlineData(6, 0.0)]
    public void Inbreeding_of_each_kitten_is_the_kinship_of_its_parents(long cat, double expected)
    {
        var k = new KinshipCalculator(Family);
        Assert.Equal(expected, k.InbreedingOf(C(cat))!.Value, 12);
    }

    [Fact]
    public void Inbred_common_ancestor_counts_with_one_plus_its_own_coi()
    {
        // 11 is inbred (0.25). Its two children by unrelated founders are half siblings through 11:
        // φ = ½^(1+1+1)·(1 + 0.25) = 0.15625.
        var k = new KinshipCalculator(Pedigree(
            (1, 0, 0), (2, 0, 0), (3, 0, 0), (4, 0, 0), (6, 1, 2), (7, 1, 2), (11, 6, 7), (20, 11, 3), (21, 11, 4)));
        Assert.Equal(0.15625, k.Kinship(C(20), C(21)), 12);
        Assert.Equal(0.625, k.Kinship(C(11), C(11)), 12);
    }

    [Fact]
    public void Repeated_full_sibling_mating_follows_the_known_series()
    {
        // F_t = ¼ + ½F_{t-1} + ¼F_{t-2}: 0.25, 0.375, 0.5, 0.59375, 0.671875
        var rows = new List<(long, long, long)> { (1, 0, 0), (2, 0, 0), (3, 1, 2), (4, 1, 2) };
        long a = 3, b = 4, next = 5;
        var kittens = new List<long>();
        for (var gen = 0; gen < 5; gen++)
        {
            rows.Add((next, a, b));
            rows.Add((next + 1, a, b));
            kittens.Add(next);
            (a, b) = (next, next + 1);
            next += 2;
        }

        var k = new KinshipCalculator(Pedigree([.. rows]));
        double[] expected = [0.25, 0.375, 0.5, 0.59375, 0.671875];
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], k.InbreedingOf(C(kittens[i]))!.Value, 12);
        }
    }

    [Fact]
    public void Relatedness_is_half_for_siblings_and_parents()
    {
        var k = new KinshipCalculator(Family);
        Assert.Equal(0.5, k.Relatedness(C(6), C(7))!.Value, 12);
        Assert.Equal(0.5, k.Relatedness(C(1), C(6))!.Value, 12);
        Assert.Equal(0.0, k.Relatedness(C(1), C(2))!.Value, 12);
        Assert.Null(k.Relatedness(C(1), C(99)));
    }

    [Fact]
    public void Missing_cats_are_unknown_not_zero_and_count_as_unrelated_in_kinship()
    {
        var k = new KinshipCalculator(Family);
        Assert.Null(k.InbreedingOf(C(99)));
        Assert.Equal(0.0, k.Kinship(C(6), C(99)));
        Assert.Equal(0.0, k.OffspringInbreeding(C(-1), C(-1)));
        Assert.Equal(0.0, k.Kinship(C(-1), C(6)));
    }

    [Fact]
    public void Cycles_in_corrupt_data_are_reported_and_do_not_hang()
    {
        var k = new KinshipCalculator(Pedigree((1, 0, 0), (2, 3, 1), (3, 2, 1)));
        Assert.Single(k.Issues);
        Assert.Null(k.InbreedingOf(C(2)));
        Assert.Equal(0.0, k.InbreedingOf(C(1)));
    }

    [Fact]
    public void Validation_reports_values_that_differ_from_the_game()
    {
        var p = new PedigreeData(
            new Dictionary<CatId, PedigreeEntry>
            {
                [C(1)] = new(C(1), null, null, 0),
                [C(2)] = new(C(2), null, null, 0),
                [C(3)] = new(C(3), C(1), C(2), 0),
                [C(4)] = new(C(4), C(1), C(2), 0),
                [C(5)] = new(C(5), C(3), C(4), 0.3), // should be 0.25
            },
            [new ParentPairCoi(C(3), C(4), 0.25), new ParentPairCoi(C(-1), C(-1), 0)],
            new HashSet<CatId>());
        var v = new KinshipCalculator(p).Validate();
        var m = Assert.Single(v.Mismatches);
        Assert.Equal(KinshipSource.PedigreeEntry, m.Source);
        Assert.Equal(C(5), m.Cat);
        Assert.Equal(0.25, m.Ours, 12);
        Assert.Equal(7, v.Compared);
    }

    [Fact]
    public void Paths_explain_the_kinship()
    {
        var k = new KinshipCalculator(Family);
        var r = new RelationshipAnalyzer(k).Analyze(C(9), C(10));
        Assert.Equal(0.0625, r.Kinship, 12);
        Assert.Equal(r.Kinship, r.PathSum, 12);
        Assert.Equal([C(1), C(2)], r.CommonAncestors.Select(c => c.Ancestor).Order());
        var via1 = Assert.Single(r.CommonAncestors.Single(c => c.Ancestor == C(1)).Paths);
        Assert.Equal([C(9), C(6), C(1)], via1.FromA);
        Assert.Equal([C(10), C(7), C(1)], via1.FromB);
        Assert.Equal(4, via1.Steps);
        Assert.False(r.PathsTruncated);
        Assert.Equal(InbreedingRisk.Low, r.Risk);
    }

    [Fact]
    public void A_cat_can_be_the_common_ancestor_itself()
    {
        var r = new RelationshipAnalyzer(new KinshipCalculator(Family)).Analyze(C(1), C(9));
        var ca = Assert.Single(r.CommonAncestors);
        Assert.Equal(C(1), ca.Ancestor);
        Assert.Equal([C(1)], ca.Paths[0].FromA);
        Assert.Equal(r.Kinship, r.PathSum, 12);
    }

    [Fact]
    public void Paths_through_an_inbred_line_still_sum_to_the_kinship()
    {
        var k = new KinshipCalculator(Family);
        var r = new RelationshipAnalyzer(k).Analyze(C(11), C(16));
        Assert.Equal(k.Kinship(C(11), C(16)), r.PathSum, 12);
        Assert.Equal(0.375, r.Kinship, 12);
    }

    [Fact]
    public void Completeness_tells_founder_lines_from_unrecorded_ones()
    {
        var k = new KinshipCalculator(Pedigree((1, 0, 0), (2, 0, 0), (3, 1, 2), (4, 3, 50), (5, 4, 1)));
        var full = PedigreeCompleteness.Of(k, C(3));
        Assert.Equal(PedigreeConfidence.Complete, full.Confidence);
        Assert.Equal(1, full.Depth);
        Assert.Equal(2, full.FounderLines);

        var partial = PedigreeCompleteness.Of(k, C(5));
        Assert.Equal(PedigreeConfidence.Partial, partial.Confidence);
        Assert.Equal(1, partial.UnknownLines); // 50 has no entry
        Assert.Equal(3, partial.Depth);
        Assert.Equal(1, partial.CompleteDepth);
        Assert.Equal(PedigreeConfidence.Unknown, PedigreeCompleteness.Of(k, C(99)).Confidence);
    }

    [Theory]
    [InlineData(0.0, InbreedingRisk.None)]
    [InlineData(0.05, InbreedingRisk.Low)]
    [InlineData(0.125, InbreedingRisk.Moderate)]
    [InlineData(0.375, InbreedingRisk.High)]
    [InlineData(0.6, InbreedingRisk.VeryHigh)]
    [InlineData(0.9, InbreedingRisk.Extreme)]
    public void Risk_scale_follows_the_specification(double coi, InbreedingRisk risk) =>
        Assert.Equal(risk, InbreedingRiskScale.Of(coi));

    [RealSaveFact("steamcampaign01.sav")]
    public async Task Every_coi_in_the_real_save_is_reproduced_exactly()
    {
        var snapshot = await new SaveFileReader().ReadAsync(GameInstall.Save("steamcampaign01.sav")!);
        var k = new KinshipCalculator(snapshot.Pedigree);
        var v = k.Validate(snapshot.Cats.Values, tolerance: 0);
        Assert.Empty(v.Mismatches);
        Assert.True(v.PedigreeEntries > 50 && v.PairMemos > 200 && v.CatRecords == snapshot.Cats.Count);
        Assert.Empty(k.Issues);

        // Trunk (#51): 37.5 % through Little Finger's line, as the game shows.
        var (a, b) = k.ParentsOf(C(51));
        var r = new RelationshipAnalyzer(k).Analyze(a!.Value, b!.Value);
        Assert.Equal(0.375, r.Kinship, 12);
        Assert.Equal(r.Kinship, r.PathSum, 12);
    }
}
