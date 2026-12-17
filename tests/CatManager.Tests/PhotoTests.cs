using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CatManager.Core.Models;
using CatManager.Core.Save;
using CatManager.GameData;
using CatManager.GameData.CatArt;
using CatManager.GameData.Swf;
using CatManager.SaveParser;
using CatManager.Tests.Support;
using Xunit;

namespace CatManager.Tests;

public class PhotoTests
{
    private static readonly Dictionary<string, int> Frames = new() { ["idleF"] = 60, ["proudF"] = 21, ["TankIdleF"] = 40 };

    private static int? FramesOf(string label) => Frames.TryGetValue(label, out var n) ? n : null;

    [Fact]
    public void Only_poses_the_game_has_are_offered_and_the_class_stance_is_always_there()
    {
        var poses = PhotoPoses.Available(FramesOf);
        Assert.Equal(["idleF", PhotoPoses.ClassStance, "proudF"], poses.Select(p => p.Label));
    }

    [Fact]
    public void The_class_stance_uses_the_class_idle_or_falls_back_to_standing()
    {
        var stance = PhotoPoses.All.Single(p => p.Label == PhotoPoses.ClassStance);
        Assert.Equal("TankIdleF", PhotoPoses.LabelFor(stance, "TankIdle", FramesOf));
        Assert.Equal("idleF", PhotoPoses.LabelFor(stance, "MageIdle", FramesOf));
        Assert.Equal("idleF", PhotoPoses.LabelFor(stance, null, FramesOf));
        Assert.Equal("proudF", PhotoPoses.LabelFor(PhotoPoses.All.Single(p => p.Label == "proudF"), "TankIdle", FramesOf));
    }

    [Theory]
    [InlineData(0.0, 21, 0)]
    [InlineData(1.0, 21, 20)]
    [InlineData(0.5, 21, 10)]
    [InlineData(2.0, 21, 20)]
    [InlineData(0.5, 1, 0)]
    [InlineData(0.5, 0, 0)]
    public void The_moment_picks_a_frame_inside_the_animation(double moment, int frames, int frame) =>
        Assert.Equal(frame, PhotoPoses.Frame(moment, frames));

    [Fact]
    public void Expedition_cats_are_out_now_retired_or_fallen_with_the_current_party_first()
    {
        CatRecord Cat(long id, string name, CatStatusBits flags) => ColonyTests.Cat(id, b => { b.Name = name; b.Flags = (ulong)(CatStatusBits.Owned | flags); });
        var cats = new[]
        {
            Cat(1, "Homebody", CatStatusBits.None),
            Cat(2, "Veteran", CatStatusBits.Retired),
            Cat(3, "Fallen", CatStatusBits.Dead | CatStatusBits.DiedInBattle),
            Cat(4, "Explorer", CatStatusBits.OnAdventure),
            Cat(5, "Old age", CatStatusBits.Dead | CatStatusBits.DiedOfOldAge),
        };
        var snapshot = ColonyTests.Snapshot(cats, []) with { Adventure = new AdventureParty(1, [new CatId(4)], 0) };
        var colony = ColonyModel.Build(snapshot, new EmptyGameCatalog("test"));

        Assert.Equal(["Explorer", "Fallen", "Veteran"], Expeditions.Adventurers(colony).Select(c => c.Record.Name));
        Assert.Equal([new CatId(4)], Expeditions.CurrentParty(colony));
        Assert.Equal("died in battle", Expeditions.Reason(colony.Cats[new CatId(3)]));
        Assert.Equal("has not been on an expedition", Expeditions.Reason(colony.Cats[new CatId(1)]));
    }

    [GameInstalledFact]
    public void A_sleeping_cat_gets_the_games_floating_zs_over_its_head()
    {
        var gpak = GpakArchive.Open(GameInstall.Package!);
        var zs = SleepZs.Load(gpak);
        Assert.NotNull(zs);
        Assert.Equal(120, zs.Frames);
        Assert.Equal(60, zs.FrameRate);

        var composer = CatArtComposer.Load(gpak);
        Assert.NotNull(composer.SleepZs);
        var head = composer.HeadAt("sleepLoopF", 0);
        Assert.NotNull(head);

        // Three z's at most frames; each rises and grows over the loop. The glyph is the game's own "z".
        var group = Assert.IsType<ArtGroup>(zs.Draw(zs.BestFrame, head.Value));
        Assert.InRange(group.Children.Count, 2, 3);
        var first = Assert.IsType<ArtGroup>(zs.Draw(0, SwfMatrix.Identity)).Children.Cast<ArtGroup>().Select(z => z.Matrix).ToList();
        Assert.All(first, m => Assert.True(m.Ty < 0, "z's float above the head"));

        Assert.True(SleepZs.IsAsleep("sleepLoopF"));
        Assert.False(SleepZs.IsAsleep("idleF"));
    }

    [GameInstalledFact]
    public async Task Every_pose_exists_in_the_game_and_draws_for_real_cats()
    {
        var gpak = GpakArchive.Open(GameInstall.Package!);
        var composer = CatArtComposer.Load(gpak);
        var missing = PhotoPoses.All.Where(p => p.Label != PhotoPoses.ClassStance && composer.Animation(p.Label) is null).Select(p => p.Label).ToList();
        Assert.Empty(missing);

        var snapshot = await new SaveFileReader().ReadAsync(GameInstall.Save("steamcampaign01.sav")!);
        var colony = ColonyModel.Build(snapshot, GameCatalog.Load(gpak));
        Assert.NotEmpty(Expeditions.Adventurers(colony));
        foreach (var cat in colony.Cats.Values.Take(5))
        {
            foreach (var pose in PhotoPoses.All)
            {
                var idle = colony.Catalog.Classes.FirstOrDefault(c => c.Id == cat.Record.Collar)?.IdleAnimation;
                var label = PhotoPoses.LabelFor(pose, idle, l => composer.Animation(l)?.Frames);
                var frame = PhotoPoses.Frame(pose.Moment, composer.Animation(label)!.Frames);
                Assert.True(composer.Pose(CatLook.From(cat.Record.Appearance), label, frame) is not null, $"{cat.Record.Name} {label}");
            }
        }
    }
}
