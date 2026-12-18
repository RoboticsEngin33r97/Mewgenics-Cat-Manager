using System.Diagnostics;
using CatManager.Analytics;
using CatManager.Breeding.Genetics;
using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CatManager.Core.Models;
using CatManager.Core.Save;
using Xunit;
using Xunit.Abstractions;

namespace CatManager.Tests;

/// <summary>
/// Large-colony checks: a made-up colony of 3,000 cats over many generations, bred from a small, heavily inbred pool,
/// far beyond a real campaign. The budgets are generous (a slow CI machine must pass); they catch accidental
/// quadratic or exponential work, not small slowdowns.
/// </summary>
[Trait("Category", "Performance")]
public class PerformanceTests(ITestOutputHelper output)
{
    private const int Cats = 3000;
    private const int Living = 60;

    private static readonly Lazy<SaveSnapshot> Big = new(() => BuildSnapshot(Cats));

    internal static SaveSnapshot BuildSnapshot(int count)
    {
        var rng = new Random(7);
        var records = new List<CatRecord>(count);
        var pedigree = new List<PedigreeEntry>(count);
        var sexes = new uint[count + 1];
        for (var id = 1; id <= count; id++)
        {
            var founder = id <= 40;
            var day = founder ? -2 : (id - 40) / 6;
            sexes[id] = (uint)(id % 2);
            var dead = id < count - (Living * 2);
            var deathday = dead && id % 3 == 0 ? day + 10 : -1;
            ulong flags = (ulong)CatStatusBits.Owned | (dead ? (ulong)CatStatusBits.Dead : 0);
            records.Add(ColonyTests.Cat(id, b => { b.Sex = sexes[id]; b.Birthday = day; b.Deathday = deathday; b.Flags = flags; }));
            if (founder)
            {
                pedigree.Add(new(new CatId(id), null, null, 0));
                continue;
            }

            // Parents from the last 150 cats: a small pool, so the pedigree is deep and full of loops.
            var lo = Math.Max(1, id - 150);
            long a, b;
            do
            {
                a = rng.Next(lo, id);
                b = rng.Next(lo, id);
            }
            while (sexes[a] == sexes[b]);
            pedigree.Add(new(new CatId(id), new CatId(a), new CatId(b), 0));
        }

        var house = records.Skip(count - Living).Select((r, i) => new HouseAssignment(r.Id, i % 2 == 0 ? "Floor1_Large" : "Floor2_Large", 0, 0, 0));
        return ColonyTests.Snapshot(records, pedigree, house);
    }

    /// <summary>
    /// Shared CI runners are slow and run other test classes at the same time; the budgets catch quadratic or worse
    /// work, not noise, so they are five times wider there.
    /// </summary>
    private static readonly double Slack = Environment.GetEnvironmentVariable("CI") is { Length: > 0 } ? 5 : 1;

    private T Time<T>(string what, double budgetSeconds, Func<T> work)
    {
        budgetSeconds *= Slack;
        var sw = Stopwatch.StartNew();
        var result = work();
        sw.Stop();
        output.WriteLine($"{what}: {sw.Elapsed.TotalMilliseconds:0} ms");
        Assert.True(sw.Elapsed.TotalSeconds < budgetSeconds, $"{what} took {sw.Elapsed.TotalSeconds:0.0} s (budget {budgetSeconds} s)");
        return result;
    }

    [Fact]
    public void A_colony_of_thousands_loads_and_is_analysed_quickly()
    {
        var snapshot = Big.Value;
        var catalog = new EmptyGameCatalog("test");

        var colony = Time("ColonyModel.Build", 5, () => ColonyModel.Build(snapshot, catalog));
        var kinship = Time("KinshipCalculator", 5, () => new KinshipCalculator(snapshot.Pedigree));
        Time("Lifecycle.Lifelines", 2, () => Lifecycle.Lifelines(colony));
        Time("Lifecycle.Of (100 cats)", 2, () => colony.Cats.Keys.Take(100).Select(id => Lifecycle.Of(colony, id)).ToList());
        Time("ColonyStatistics.Compute", 5, () => ColonyStatistics.Compute(colony, kinship));
        Time("Genealogy, whole colony", 10, () => GenealogyLayouts.Colony(colony.Graph, colony.Cats.Keys, new TreeLayoutOptions()));
        Time("Genealogy, one cat", 2, () => GenealogyLayouts.Individual(colony.Graph, colony.Cats.Keys.Max(), new TreeLayoutOptions { AncestorGenerations = 8, DescendantGenerations = 4 }));
        var analyzer = new RelationshipAnalyzer(kinship);
        Time("Relationship of two late cats", 10, () => analyzer.Analyze(new CatId(Cats), new CatId(Cats - 1)));
        var ranked = Time("Pair ranking (living cats)", 20, () => PairRanker.Rank(colony, kinship, null,
            [new PairObjective(ObjectiveKind.ExpectedTotal, 1), new PairObjective(ObjectiveKind.LowInbreeding, 1)],
            new PairRankingOptions(UseSharedRoom: false, FallbackStimulation: 50)));

        Assert.Equal(Cats, colony.Cats.Count);
        Assert.NotEmpty(ranked.Pairs);
    }

    [Fact]
    public void Inbreeding_on_a_deep_looped_pedigree_stays_within_bounds()
    {
        var kinship = new KinshipCalculator(Big.Value.Pedigree);
        var coi = Enumerable.Range(1, Cats).Select(i => kinship.InbreedingOf(new CatId(i)) ?? -1).ToList();
        Assert.All(coi, c => Assert.InRange(c, 0, 1));
        Assert.True(coi.Skip(Cats - 100).Average() > 0.05, "a closed pool of 150 must show inbreeding");
    }
}
