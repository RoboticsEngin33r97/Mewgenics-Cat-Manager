using CatManager.Core.Models;
using CatManager.GameData;
using CatManager.GameData.CatArt;
using CatManager.SaveParser;
using CatManager.Tests.Support;
using Xunit;

namespace CatManager.Tests;

public class WornItemArtTests
{
    private static int Shapes(ArtNode node) => node switch
    {
        ArtShape => 1,
        ArtGroup g => g.Children.Sum(Shapes),
        ArtClip c => c.Children.Sum(Shapes),
        _ => 0,
    };

    private static int Paletted(ArtNode node) => node switch
    {
        ArtShape s => s.Paletted ? 1 : 0,
        ArtGroup g => g.Children.Sum(Paletted),
        ArtClip c => c.Children.Sum(Paletted),
        _ => 0,
    };

    [GameInstalledFact]
    public void Items_carry_the_frame_of_their_picture_and_their_rarity()
    {
        var catalog = GameCatalog.Load(GpakArchive.Open(GameInstall.Package!));

        var crown = catalog.Item("KingsCrown");
        Assert.NotNull(crown);
        Assert.Equal("head", crown!.Slot, ignoreCase: true);
        Assert.Equal(141, crown.Frame);

        var glasses = catalog.Item("Glasses");
        Assert.NotNull(glasses);
        Assert.Equal(1, glasses!.Frame);
    }

    [GameInstalledFact]
    public void Every_slot_has_an_item_picture_and_out_of_range_frames_have_none()
    {
        var composer = CatArtComposer.Load(GpakArchive.Open(GameInstall.Package!));

        foreach (var slot in new[] { "Head", "Face", "Neck", "Weapon", "Trinket" })
        {
            var picture = composer.ItemPicture(slot, 1);
            Assert.True(picture is not null && Shapes(picture.Root) > 0, slot);
        }

        Assert.NotNull(composer.ItemPicture("Head", 141));
        Assert.Null(composer.ItemPicture("Head", 0));
        Assert.Null(composer.ItemPicture("Head", 100_000));
        Assert.Null(composer.ItemPicture("NoSuchSlot", 1));
    }

    [GameInstalledFact]
    public async Task Every_body_part_of_every_cat_in_the_real_save_has_a_picture()
    {
        var composer = CatArtComposer.Load(GpakArchive.Open(GameInstall.Package!));
        var snapshot = await new SaveFileReader().ReadAsync(GameInstall.Save("steamcampaign01.sav")!);
        foreach (var cat in snapshot.Cats.Values)
        {
            var look = CatLook.From(cat.Appearance);
            foreach (var slot in Enum.GetValues<BodyPartSlot>())
            {
                var picture = composer.PartPicture(look, slot);
                Assert.True(picture is not null && Shapes(picture.Root) > 0, $"cat {cat.Id}: {slot}");
            }
        }
    }

    [GameInstalledFact]
    public void Worn_items_are_drawn_on_the_cat_and_the_weapon_has_a_grip()
    {
        var composer = CatArtComposer.Load(GpakArchive.Open(GameInstall.Package!));
        Assert.True(composer.KnowsGrip);

        var look = CatLook.From(ColonyTests.Cat(1).Appearance);
        var worn = look with { Worn = new WornItems(Head: 141, Face: 1, Neck: 123, Weapon: 8, Trinket: 0) };

        var plain = composer.Pose(look, "idleF", 0);
        var dressed = composer.Pose(worn, "idleF", 0);
        Assert.NotNull(plain);
        Assert.NotNull(dressed);
        Assert.True(Shapes(dressed!.Root) > Shapes(plain!.Root));

        // The held weapon alone adds shapes too.
        var armed = composer.Pose(look with { Worn = WornItems.None with { Weapon = 8 } }, "idleF", 0);
        Assert.True(Shapes(armed!.Root) > Shapes(plain.Root));

        // Items keep their own colours: nothing an item adds goes through the cat's palette.
        Assert.Equal(Paletted(plain.Root), Paletted(dressed.Root));
        Assert.Equal(0, Paletted(composer.ItemPicture("Head", 141)!.Root));

        // The house rig carries the items as well.
        var house = composer.Pose(look, "house:standingIdle", 0);
        var dressedHouse = composer.Pose(worn, "house:standingIdle", 0);
        Assert.True(house is not null && dressedHouse is not null && Shapes(dressedHouse.Root) > Shapes(house.Root));
    }

    [Fact]
    public void A_cat_wearing_nothing_draws_as_before()
    {
        Assert.True(WornItems.None.IsEmpty);
        Assert.False(new WornItems(0, 0, 0, 0, 5).IsEmpty);
    }
}
