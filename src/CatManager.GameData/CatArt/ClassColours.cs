using CatManager.Core.GameData;
using CatManager.Core.Models;

namespace CatManager.GameData.CatArt;

/// <summary>
/// The colours of the classes, as the desktop and the phone show them. A cat takes the palette row of its class
/// (classes.gon <c>graphics.palette</c>, the colours the game gives a cat of that class) when the user picks class
/// colours; the frames of abilities and passives always have the colour of the class they belong to.
/// </summary>
public static class ClassColours
{
    /// <summary>
    /// The cat's look in its class's colours; its own look when the class has none. A class that lists several palettes
    /// (the Jester) gets one of them chosen by the cat's id, so a cat keeps its colour; the game's own pick for such a
    /// class is not in its data (ESTIMATED).
    /// </summary>
    public static CatAppearance Of(CatRecord cat, IGameCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(cat);
        ArgumentNullException.ThrowIfNull(catalog);
        return Class(catalog, cat.Collar)?.Palettes is { Count: > 0 } palettes
            ? cat.Appearance with { PaletteIndex = palettes[(int)(Math.Abs(cat.Id.Value) % palettes.Count)] }
            : cat.Appearance;
    }

    /// <summary>The colour ("#RRGGBB") of a class; null for none, or for a class without a colour.</summary>
    public static string? Tint(IGameCatalog? catalog, string? classId) =>
        catalog is not null && classId is not null && Class(catalog, classId)?.Colors is [var first, ..] ? first : null;

    private static ClassInfo? Class(IGameCatalog catalog, string id) =>
        catalog.Classes.FirstOrDefault(c => string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase));
}
