using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CatManager.Core.Models;
using CatManager.SaveParser;
using CatManager.Skia;
using CatManager.Tests.Support;
using SkiaSharp;

namespace CatManager.Tests;

public class PhoneTreeTests
{
    private static PanZoom Large()
    {
        var z = new PanZoom();
        z.Resize(new SKSize(4000, 4000), new SKSize(1000, 1000), 4);
        z.Centre(new SKPoint(2000, 2000), 1);
        return z;
    }

    [Fact]
    public void A_tap_is_not_a_drag()
    {
        var z = Large();
        z.Down(1, new(500, 500));
        Assert.False(z.Move(1, new(505, 508)));
        Assert.Equal(new SKPoint(2005, 2008), z.Up(1, new(505, 508)));

        z.Down(1, new(500, 500));
        Assert.True(z.Move(1, new(600, 500)));
        Assert.Null(z.Up(1, new(600, 500)));
        Assert.Equal(new SKPoint(1900, 2000), z.ToContent(new(500, 500)));
    }

    [Fact]
    public void A_pinch_scales_around_the_fingers_and_is_no_tap()
    {
        var z = Large();
        z.Down(1, new(400, 500));
        z.Down(2, new(600, 500));
        var held = z.ToContent(new(500, 500));
        z.Move(1, new(300, 500));
        z.Move(2, new(700, 500));
        Assert.Equal(2, z.Scale, 3);
        var now = z.ToContent(new(500, 500));
        Assert.Equal(held.X, now.X, 1);
        Assert.Equal(held.Y, now.Y, 1);
        Assert.Null(z.Up(1, new(300, 500)));

        // The finger that is left goes on dragging, and lifting it is no tap either.
        Assert.True(z.Move(2, new(720, 500)));
        Assert.Null(z.Up(2, new(720, 500)));
    }

    [Fact]
    public void The_drawing_cannot_be_lost()
    {
        var z = Large();
        z.Down(1, new(0, 0));
        z.Move(1, new(90000, -90000));
        Assert.Equal(500, z.Offset.X);
        Assert.Equal(500 - (4000 * z.Scale), z.Offset.Y);
        z.Centre(new(0, 0), 0.0001f);
        Assert.Equal(z.FitScale, z.Scale);
        z.Resize(new SKSize(100, 100), new SKSize(1000, 1000), 4);
        Assert.Equal((1000 - (100 * z.Scale)) / 2, z.Offset.X, 2);
    }

    /// <summary>The parents drawn are the recorded ones, every card can be tapped, and the buttons open and close.</summary>
    [GameInstalledFact]
    public async Task The_tree_of_a_real_save_can_be_tapped()
    {
        var snapshot = await new SaveFileReader().ReadAsync(GameInstall.Save("steamcampaign01.sav")!);
        var colony = ColonyModel.Build(snapshot, new EmptyGameCatalog("test"));
        var none = new HashSet<CatId>();
        foreach (var cat in colony.Cats.Keys)
        {
            var tree = FamilyTreeScene.Individual(colony, cat, none, none);
            Assert.Equal(cat, tree.Hit(FamilyTreeScene.CentreOf(tree.CardOf(cat)!))!.Node.Cat);
            var above = tree.Nodes.Where(n => n is { Role: TreeNodeRole.Ancestor, Level: -1 }).Select(n => n.Cat).Order();
            Assert.Equal(colony.Graph.ParentsOf(cat).Order(), above);
        }

        var whole = FamilyTreeScene.Whole(colony, null);
        Assert.All(whole.Nodes, n => Assert.Equal(n.Cat, whole.Hit(FamilyTreeScene.CentreOf(n))!.Node.Cat));
        Assert.Null(whole.Hit(new SKPoint(-50, -50)));

        var (scene, open) = colony.Cats.Keys.Select(c => FamilyTreeScene.Individual(colony, c, none, none))
            .Select(s => (s, s.Nodes.FirstOrDefault(n => n is { Role: TreeNodeRole.Ancestor, CanToggle: true, IsOpen: true }))).First(x => x.Item2 is not null);
        var hit = scene.Hit(new SKPoint((float)open!.X + (FamilyTreeScene.CardWidth / 2), (float)open.Y - 5))!;
        Assert.True(hit.Toggle);
        Assert.True(FamilyTreeScene.Individual(colony, scene.Selected!.Value, new HashSet<CatId> { hit.Node.Cat }, none).Nodes.Count < scene.Nodes.Count);
    }
}
