using CatManager.Analytics;
using CatManager.Breeding.Genetics;
using CatManager.Core.Colony;
using CatManager.Core.Models;
using CatManager.GameData;
using CatManager.SaveParser;
using CatManager.Skia;
using CatManager.Tests.Support;
using SkiaSharp;

namespace CatManager.Tests;

public class PhoneStatisticsTests
{
    [Theory]
    [InlineData(0, 7, true, 0, 8, 2)]
    [InlineData(0, 1, true, 0, 1, 1)]
    [InlineData(0, 0, true, 0, 1, 1)]
    [InlineData(36.2, 38.9, false, 36, 39, 1)]
    [InlineData(0.12, 0.31, false, 0.1, 0.35, 0.05)]
    public void The_scale_has_round_steps_and_takes_in_every_value(double min, double max, bool whole, double low, double high, double step)
    {
        var s = ChartDrawing.Scale(min, max, whole);
        Assert.Equal(low, s.Low, 6);
        Assert.Equal(high, s.High, 6);
        Assert.Equal(step, s.Step, 6);
    }

    [Fact]
    public void A_tap_finds_the_column_or_row()
    {
        DataPoint[] points = [new("a", 1), new("b", 0), new("c", 3)];
        var columns = new SheetChart("t", "n", SheetChartKind.Columns, points);
        Assert.Equal(0, ChartDrawing.Hit(columns, 334, new SKPoint(35, 5)));
        Assert.Equal(2, ChartDrawing.Hit(columns, 334, new SKPoint(333, 100)));
        Assert.Null(ChartDrawing.Hit(columns, 334, new SKPoint(10, 100)));
        var bars = columns with { Kind = SheetChartKind.Bars };
        Assert.Equal(1, ChartDrawing.Hit(bars, 334, new SKPoint(5, 40)));
        Assert.Null(ChartDrawing.Hit(bars, 334, new SKPoint(5, ChartDrawing.Height(bars))));
        Assert.Equal("a: 1 cat", bars.Describe(points[0]));
        Assert.Null(ChartDrawing.Hit(columns with { Points = [] }, 334, new SKPoint(100, 5)));
    }

    /// <summary>Every chart can be drawn under every kind of filter, also one that lets no cat through, and the counts add up.</summary>
    [GameInstalledFact]
    public async Task The_statistics_of_a_real_colony_add_up_and_can_be_drawn()
    {
        var snapshot = await new SaveFileReader().ReadAsync(GameInstall.Save("steamcampaign01.sav")!);
        var colony = ColonyModel.Build(snapshot, GameCatalog.Load(GpakArchive.Open(GameInstall.Package!), "en"));
        var kinship = new KinshipCalculator(snapshot.Pedigree);
        using var bitmap = new SKBitmap(360, 600);
        using var canvas = new SKCanvas(bitmap);
        StatisticsFilter[] filters =
        [
            new(), new() { Statuses = new HashSet<CatStatus> { CatStatus.InHouse, CatStatus.OnAdventure } }, new() { MinGeneration = 1, MaxGeneration = 1 },
            new() { Sexes = new HashSet<Sex> { Sex.Female } }, new() { MinGeneration = 999 },
        ];
        foreach (var filter in filters)
        {
            var covered = colony.Cats.Values.Count(filter.Matches);
            var sheet = ColonySheet.Of(colony, kinship, filter, StatKind.Luck);
            Assert.StartsWith($"{covered} of {colony.Cats.Count}", sheet.Covered, StringComparison.Ordinal);
            var charts = sheet.Parts.SelectMany(p => p.Charts).ToList();
            foreach (var title in new[] { "Status", "Sex", "Classes", ColonySheet.StatChart, "Total base stats", "Mutations per cat" })
            {
                Assert.Equal(covered, charts.First(c => c.Title == title).Points.Sum(p => p.Value));
            }

            foreach (var chart in charts)
            {
                ChartDrawing.Draw(canvas, 360, chart, 0);
                ChartDrawing.Draw(canvas, 360, chart with { Kind = SheetChartKind.Bars }, null);
            }
        }

        var births = ColonySheet.Of(colony, kinship, new(), StatKind.Luck).Parts[0].Charts.Single(c => c.Title == "Births per day").Points;
        var first = colony.Cats.Values.Where(c => c.Record.Birthday >= 0).Min(c => c.Record.Birthday);
        Assert.Equal(births.Select((_, i) => $"Day {first + i}"), births.Select(p => p.Label));
        Assert.Equal(colony.Cats.Values.Count(c => c.Record.Birthday >= 0), births.Sum(p => p.Value));

        Assert.NotEmpty(ColonySheet.Of(colony, kinship, new(), StatKind.Luck).Parts[^1].Unavailable);
    }
}
