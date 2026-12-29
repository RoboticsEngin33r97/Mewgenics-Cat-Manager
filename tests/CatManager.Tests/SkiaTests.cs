using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CatManager.GameData;
using CatManager.GameData.Audio;
using CatManager.GameData.CatArt;
using CatManager.SaveParser;
using CatManager.Skia;
using CatManager.Sync;
using CatManager.Tests.Support;
using SkiaSharp;

namespace CatManager.Tests;

public class SkiaTests
{
    [Fact]
    public void Fit_centres_and_keeps_the_shape()
    {
        var m = SkiaArt.Fit(new SKRect(100, 100, 300, 200), new SKRect(0, 0, 50, 50));
        Assert.Equal(new SKPoint(0, 12.5f), m.MapPoint(100, 100));
        Assert.Equal(new SKPoint(50, 37.5f), m.MapPoint(300, 200));
    }

    /// <summary>A minute of a real cat's life, drawn at 10 frames a second: it never leaves its box, does several things and makes sounds.</summary>
    [GameInstalledFact]
    public async Task A_real_cat_lives_on_the_stage()
    {
        var gpak = GpakArchive.Open(GameInstall.Package!);
        var library = new CatVoiceLibrary(gpak);
        var sounds = new CatSounds(library, new Random(1));
        var cat = (await new SaveFileReader().ReadAsync(GameInstall.Save("steamcampaign01.sav")!)).Cats.Values.First(c => c.Appearance.Voice is { Length: > 0 });
        using var art = new SkiaArt();
        using var stage = CatStage.Create(CatArtComposer.Load(gpak), art, cat.Appearance, null, library.Effects, new Random(1))!;
        Assert.NotNull(stage);
        using var bitmap = new SKBitmap(new SKImageInfo(200, 200, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(bitmap);
        var labels = new HashSet<string>();
        var played = 0;
        for (var i = 0; i < 600; i++)
        {
            foreach (var s in stage.Advance(0.1))
            {
                played += sounds.Samples(cat.Appearance, s, 44100).Count;
            }

            labels.Add(stage.Label);
            canvas.Clear();
            stage.Draw(canvas, new SKRect(20, 20, 180, 180));
            canvas.Flush();
            Assert.InRange(bitmap.Pixels.Count(p => p.Alpha > 128), 2000, 160 * 160);
            Assert.All(Enumerable.Range(0, 200), x => Assert.True(bitmap.GetPixel(x, 5).Alpha == 0 && bitmap.GetPixel(5, x).Alpha == 0));
        }

        Assert.True(labels.Count >= 3, string.Join(", ", labels));
        Assert.True(played >= 3);
    }

    /// <summary>The phone draws on its own thread while the user leafs through the cats: the first prototype crashed there.</summary>
    [GameInstalledFact]
    public async Task Leafing_through_cats_while_another_thread_draws_is_safe()
    {
        var composer = CatArtComposer.Load(GpakArchive.Open(GameInstall.Package!));
        var cats = (await new SaveFileReader().ReadAsync(GameInstall.Save("steamcampaign01.sav")!)).Cats.Values.Take(6).ToList();
        using var art = new SkiaArt();
        CatStage? current = null;
        var stop = false;
        var drawing = Task.Run(() =>
        {
            using var bitmap = new SKBitmap(200, 200);
            using var canvas = new SKCanvas(bitmap);
            while (!Volatile.Read(ref stop))
            {
                if (Volatile.Read(ref current) is { } stage)
                {
                    stage.Advance(1 / 60.0);
                    stage.Draw(canvas, new SKRect(0, 0, 200, 200));
                }
            }
        });
        for (var i = 0; i < 30; i++)
        {
            var next = CatStage.Create(composer, art, cats[i % cats.Count].Appearance, null, null, new Random(i));
            Volatile.Write(ref current, next);
            await Task.Delay(15);
            next!.StartPetting();
            next.StopPetting();
            next.Dispose(); // while it is still being drawn
        }

        Volatile.Write(ref stop, true);
        await drawing;
    }

    /// <summary>Every cat of a real save has a face, a sheet and icons, from the files the phone gets and no others.</summary>
    [GameInstalledFact]
    public async Task Every_real_cat_has_a_face_and_a_sheet_on_the_phone()
    {
        var full = GpakArchive.Open(GameInstall.Package!);
        var snapshot = await new SaveFileReader().ReadAsync(GameInstall.Save("steamcampaign01.sav")!);
        var gpak = GpakArchive.Over("phone", PhoneGameData.Select(full, snapshot.Cats.Values.Select(c => c.Appearance.Voice)), full.Read);
        var colony = ColonyModel.Build(snapshot, GameCatalog.Load(gpak, "en"));
        var drawings = CatDrawings.Load(gpak);
        var everything = CatDrawings.Load(full);
        Assert.True(drawings.HasFrames);
        var missing = new List<string>();
        foreach (var cat in colony.Cats.Values)
        {
            Assert.NotNull(drawings.Face(cat.Record.Appearance));
            Assert.NotNull(drawings.Lying(cat.Record.Appearance));
            Assert.NotNull(drawings.Face(ClassColours.Of(cat.Record, colony.Catalog)));
            var sheet = CatSheet.Of(cat, colony, classColours: true);
            Assert.Equal(8, sheet.Stats.Count);
            Assert.Equal(cat.Record.Stats.Current.Total, sheet.Stats[^1].Now);
            Assert.Equal(cat.Parents.Count, sheet.Parents.Count);
            foreach (var line in sheet.Sections.SelectMany(s => s.Lines))
            {
                if (line.Icon is { } icon && drawings.Icon(icon, cat.Record.Appearance) is null && everything.Icon(icon, cat.Record.Appearance) is not null)
                {
                    missing.Add($"{icon.Kind} {icon.Name}");
                }
            }
        }

        Assert.True(missing.Count == 0, string.Join(", ", missing.Distinct()));
    }

    [GameInstalledFact]
    public async Task The_list_searches_filters_and_sorts()
    {
        var snapshot = await new SaveFileReader().ReadAsync(GameInstall.Save("steamcampaign01.sav")!);
        var colony = ColonyModel.Build(snapshot, new EmptyGameCatalog("test"));
        var all = CatList.Arrange(colony, null, CatListShow.All, CatListSort.Name);
        var living = CatList.Arrange(colony, "", CatListShow.Living, CatListSort.Stats);
        Assert.Equal(colony.Cats.Count, all.Count);
        Assert.Equal(all.Count, living.Count + CatList.Arrange(colony, null, CatListShow.DeadOrGone, CatListSort.Age).Count);
        Assert.All(all.Take(living.Count), c => Assert.True(CatList.IsHere(c)));
        Assert.Equal(living.Select(c => c.Record.Stats.Heritable.Total).OrderDescending(), living.Select(c => c.Record.Stats.Heritable.Total));
        var one = living[0];
        Assert.Contains(one, CatList.Arrange(colony, one.Name.ToUpperInvariant(), CatListShow.All, CatListSort.Class));
        Assert.Equal([one], CatList.Arrange(colony, "best breeder", CatListShow.All, CatListSort.Level, c => c.Id == one.Id ? "Breeder, best" : ""));
    }
}
