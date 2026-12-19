using CatManager.GameData;
using CatManager.GameData.CatArt;
using CatManager.GameData.Swf;
using CatManager.Tests.Support;
using Xunit;

namespace CatManager.Tests;

public class HouseAndClassArtTests
{
    [GameInstalledFact]
    public void Classes_take_their_colour_from_their_palette_row_like_their_collar()
    {
        var catalog = GameCatalog.Load(GpakArchive.Open(GameInstall.Package!));
        string? Colour(string id) => catalog.Classes.Single(c => c.Id == id).Colors is [var first, ..] ? first : null;

        Assert.Equal("#B17373", Colour("Fighter"));
        Assert.Equal("#787899", Colour("Mage"));
        Assert.Empty(catalog.Classes.Single(c => c.Id == "Colorless").Colors ?? []);
        // The Jester's palette lists every class: a rainbow.
        Assert.True(catalog.Classes.Single(c => c.Id == "Jester").Colors!.Count > 5);
    }

    [GameInstalledFact]
    public void Abilities_passives_and_disorders_get_the_games_frames()
    {
        var gpak = GpakArchive.Open(GameInstall.Package!);
        var library = GameIconLibrary.Load(gpak);
        var icons = SwfDocument.Load(gpak.Read("swfs/ability_icons.swf"));
        var passive = icons.FrameLabels(icons.Symbols[GameIconLibrary.PassiveClip]).Select(l => l.Label).First(l => library.Has(GameIconKind.Passive, l));

        var bare = Assert.IsAssignableFrom<ArtNode>(library.Draw(GameIconKind.Ability, "Spin"));
        foreach (var (kind, name, frame) in new[] { (GameIconKind.Ability, "Spin", IconFrame.Ability), (GameIconKind.Passive, passive, IconFrame.Passive), (GameIconKind.Passive, passive, IconFrame.Disorder) })
        {
            var framed = Assert.IsType<ArtGroup>(library.DrawFramed(kind, name, frame, new SwfColor(0xB1, 0x73, 0x73, 255)));
            Assert.True(framed.Children.Count >= 2, $"{frame} frame has its art");
            Assert.Contains(framed.Children, c => c is ArtGroup g && g.Children.Count == 1 && g.Children[0] is not ArtShape);
        }

        Assert.Null(library.DrawFramed(GameIconKind.Ability, "NoSuchAbility", IconFrame.Ability));
        Assert.NotNull(bare);
    }

    [GameInstalledFact]
    public void The_house_rig_adds_rolling_on_the_back_at_the_combat_rigs_size()
    {
        var composer = CatArtComposer.Load(GpakArchive.Open(GameInstall.Package!));
        const string roll = CatArtComposer.HousePrefix + "playfulRoll";
        Assert.Contains(roll, composer.AnimationLabels);
        Assert.Equal(145, composer.Animation(roll)!.Frames);

        var idleHead = composer.HeadAt("idleF", 0)!.Value;
        var rollHead = composer.HeadAt(roll, 0)!.Value;
        static double Scale(SwfMatrix m) => Math.Sqrt(Math.Abs((m.A * m.D) - (m.B * m.C)));
        // Both rigs draw the same parts; after the fit the heads are about the same size.
        Assert.InRange(Scale(rollHead) / Scale(idleHead), 0.8, 1.25);

        var behaviour = new CatBehaviour("idleF", l => composer.Animation(l)?.Frames, 60, new Random(1));
        Assert.Contains(CatBehaviour.Activities, a => a.Steps.Any(s => s.Label == roll && s.Sound == "Purr"));
        Assert.NotNull(behaviour);
    }
}

public class CollarAndSexIconTests
{
    [GameInstalledFact]
    public void Every_coloured_class_has_its_collar_and_every_sex_its_icon()
    {
        var gpak = GpakArchive.Open(GameInstall.Package!);
        var library = GameIconLibrary.Load(gpak);
        var catalog = GameCatalog.Load(gpak);

        foreach (var cls in catalog.Classes.Where(c => c.Colors is { Count: > 0 } && c.Id != "Jester"))
        {
            Assert.True(library.Has(GameIconKind.Collar, cls.Id), $"collar for {cls.Id}");
        }

        foreach (var name in new[] { "FontIcon_male", "FontIcon_female", "FontIcon_neutral" })
        {
            Assert.NotNull(library.Draw(GameIconKind.Symbol, name));
        }

        Assert.Null(library.Draw(GameIconKind.Collar, "NoSuchClass"));
        Assert.Null(library.Draw(GameIconKind.Symbol, "NoSuchSymbol"));
    }
}

public class DeadCatArtTests
{
    [GameInstalledFact]
    public void The_game_has_a_tombstone_and_a_play_dead_pose()
    {
        var gpak = GpakArchive.Open(GameInstall.Package!);
        var library = GameIconLibrary.Load(gpak);
        Assert.True(library.Has(GameIconKind.WorldObject, GameIconLibrary.Tombstone));
        Assert.Null(library.Draw(GameIconKind.WorldObject, "NoSuchObject"));

        var composer = CatArtComposer.Load(gpak);
        var dead = composer.Animation("deadF");
        Assert.True(dead is { Frames: > 0 }, "deadF");
        var look = CatLook.From(ColonyTests.Cat(1).Appearance);
        Assert.NotNull(composer.Pose(look, "deadF", dead!.Frames - 1));
    }

    [GameInstalledFact]
    public void Showing_claws_draws_the_cats_own_paw_with_its_claws_not_the_green_placeholder()
    {
        var gpak = GpakArchive.Open(GameInstall.Package!);
        var composer = CatArtComposer.Load(gpak);
        var look = CatLook.From(ColonyTests.Cat(1).Appearance);

        // The claws: the "aux" clip of a paw (CatLeg) in catparts.swf, at its first frame.
        var parts = SwfDocument.Load(gpak.Read("swfs/catparts.swf"));
        var aux = parts.DisplayList(parts.Symbols["CatLeg"], 0).Single(p => p.Name == "aux").CharacterId!.Value;
        var claws = parts.DisplayList(aux, 0).Select(p => p.CharacterId!.Value).ToHashSet();
        Assert.NotEmpty(claws);

        var anim = composer.Animation("showclawsF");
        Assert.True(anim is { Frames: > 0 }, "showclawsF");
        var frame = PhotoPoses.Frame(PhotoPoses.All.Single(p => p.Label == "showclawsF").Moment, anim!.Frames);
        var shown = Shapes(composer.Pose(look, "showclawsF", frame)!.Root);
        var idle = Shapes(composer.Pose(look, "idleF", 0)!.Root);

        var green = new SwfColor(88, 255, 0, 255);
        Assert.DoesNotContain(shown, s => s.Shape.Fills.Any(f => f.Fill is SwfSolidFill { Color: var c } && c == green));
        Assert.Contains(shown, s => claws.Contains(s.Shape.Id));
        Assert.DoesNotContain(idle, s => claws.Contains(s.Shape.Id));
    }

    private static List<ArtShape> Shapes(ArtNode n) => n switch
    {
        ArtShape s => [s],
        ArtGroup g => g.Children.SelectMany(Shapes).ToList(),
        ArtClip c => c.Children.SelectMany(Shapes).ToList(),
        _ => [],
    };
}

public class ArtMaskSpeckTests
{
    private static SwfSegment Line(int x0, int y0, int x1, int y1) => new(new SwfPoint(x0, y0), null, new SwfPoint(x1, y1));

    [Fact]
    public void Area_is_exact_for_straight_and_curved_edges_whichever_way_they_wind()
    {
        SwfSegment[] square = [Line(0, 0, 100, 0), Line(100, 0, 100, 100), Line(100, 100, 0, 100), Line(0, 100, 0, 0)];
        Assert.Equal(10_000, ArtMask.Area(square), 6);
        Assert.Equal(10_000, ArtMask.Area(square.Reverse().Select(s => new SwfSegment(s.End, null, s.Start)).ToList()), 6);

        // A parabola over a chord of 200 with its control 100 up encloses ⅔ · 200 · 50.
        SwfSegment[] dome = [new(new SwfPoint(0, 0), new SwfPoint(100, 100), new SwfPoint(200, 0)), Line(200, 0, 0, 0)];
        Assert.Equal(2.0 / 3 * 200 * 50, ArtMask.Area(dome), 6);

        // Two loops of one fill add up.
        Assert.Equal(20_000, ArtMask.Area([.. square, .. square.Select(s => new SwfSegment(new SwfPoint(s.Start.X + 500, s.Start.Y), null, new SwfPoint(s.End.X + 500, s.End.Y)))]), 6);
    }

    [Fact]
    public void A_piece_under_one_square_pixel_once_placed_is_a_speck()
    {
        var tiny = new SwfShape(1, new SwfRect(0, 0, 13, 6), [new SwfFillPath(new SwfSolidFill(new SwfColor(0, 0, 0, 255)), [Line(0, 0, 13, 0), Line(13, 0, 13, 6), Line(13, 6, 0, 0)])], []);
        Assert.True(new ArtMask(tiny, SwfMatrix.Identity).IsSpeck(0));
        // Scaled up 10 times it covers about two pixels and stays.
        Assert.False(new ArtMask(tiny, new SwfMatrix(10, 0, 0, 10, 0, 0)).IsSpeck(0));
    }

    [GameInstalledFact]
    public void The_stray_fur_mask_of_the_game_is_a_speck_and_the_real_masks_are_not()
    {
        var parts = SwfDocument.Load(GpakArchive.Open(GameInstall.Package!).Read("swfs/catparts.swf"));
        // Mask shape 9141 is nothing but a 13 by 6 twip sliver; it drew faint light dots beside some cats.
        var stray = new ArtMask(parts.Shape(9141), SwfMatrix.Identity);
        Assert.InRange(ArtMask.Area(stray.Shape.Fills[0].Segments), 1, ArtMask.SpeckArea / 4);
        Assert.True(stray.IsSpeck(0));

        // A fur pattern's real mask is hundreds of pixels: WPF measures 279 418 square twips for this one. Holes count
        // by their size too, so the area is an upper bound: a real piece can never pass for a speck.
        var real = new ArtMask(parts.Shape(7422), SwfMatrix.Identity);
        Assert.True(ArtMask.Area(real.Shape.Fills[0].Segments) >= 279_418);
        Assert.False(real.IsSpeck(0));
    }
}
