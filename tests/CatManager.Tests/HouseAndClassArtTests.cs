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
}
