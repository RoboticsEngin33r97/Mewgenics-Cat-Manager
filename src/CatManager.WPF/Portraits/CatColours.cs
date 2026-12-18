using CatManager.Core.Models;
using CatManager.WPF.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CatManager.WPF.Portraits;

/// <summary>
/// Which colours cats are drawn in: their own fur palette (the standard), or, when the user picks class colours, the
/// palette row of their class (classes.gon <c>graphics.palette</c>, the colours the game gives a cat of that class).
/// A class that lists several palettes (the Jester) gets one of them chosen by the cat's id, so a cat keeps its colour;
/// the game's own pick for such a class is not in its data (ESTIMATED).
/// </summary>
public static class CatColours
{
    /// <summary>The appearance to draw the cat with.</summary>
    public static CatAppearance Of(CatRecord cat)
    {
        ArgumentNullException.ThrowIfNull(cat);
        if (App.Services?.GetService<SettingsService>() is not { Current.ClassColours: true }
            || App.Services.GetService<GameCatalogService>()?.Current is not { } catalog
            || catalog.Classes.FirstOrDefault(c => string.Equals(c.Id, cat.Collar, StringComparison.OrdinalIgnoreCase)) is not { Palettes: { Count: > 0 } palettes })
        {
            return cat.Appearance;
        }

        var palette = palettes[(int)(Math.Abs(cat.Id.Value) % palettes.Count)];
        return cat.Appearance with { PaletteIndex = palette };
    }
}
