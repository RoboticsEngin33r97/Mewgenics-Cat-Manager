using CatManager.Core.GameData;
using CatManager.GameData;
using CatManager.GameData.CatArt;
using CatManager.SaveParser;
using CatManager.Tests.Support;

namespace CatManager.Tests;

public class ClassColoursTests
{
    [GameInstalledFact]
    public async Task A_cat_takes_a_palette_of_its_class_and_nothing_else_changes()
    {
        var catalog = GameCatalog.Load(GpakArchive.Open(GameInstall.Package!), "en");
        var cats = (await new SaveFileReader().ReadAsync(GameInstall.Save("steamcampaign01.sav")!)).Cats.Values;
        var coloured = 0;
        foreach (var cat in cats)
        {
            var look = ClassColours.Of(cat, catalog);
            Assert.Equal(cat.Appearance, look with { PaletteIndex = cat.Appearance.PaletteIndex });
            Assert.Equal(look, ClassColours.Of(cat, catalog));
            if (catalog.Classes.FirstOrDefault(c => c.Id == cat.Collar)?.Palettes is { Count: > 0 } palettes)
            {
                Assert.Contains(look.PaletteIndex, palettes);
                coloured++;
            }

            Assert.Same(cat.Appearance, ClassColours.Of(cat, new EmptyGameCatalog("test")));
        }

        Assert.True(coloured > 0);
        Assert.StartsWith("#", ClassColours.Tint(catalog, "fighter"), StringComparison.Ordinal);
        Assert.Null(ClassColours.Tint(catalog, "no such class"));
        Assert.Null(ClassColours.Tint(null, "Fighter"));
    }
}
