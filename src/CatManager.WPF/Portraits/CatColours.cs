using CatManager.Core.GameData;
using CatManager.Core.Models;
using CatManager.WPF.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CatManager.WPF.Portraits;

/// <summary>
/// How cats are drawn: in their own fur palette (the standard), or, when the user picks class colours, the palette row
/// of their class (classes.gon <c>graphics.palette</c>, the colours the game gives a cat of that class); and, when the
/// user shows items, with the items they wear.
/// A class that lists several palettes (the Jester) gets one of them chosen by the cat's id, so a cat keeps its colour;
/// the game's own pick for such a class is not in its data (ESTIMATED).
/// </summary>
public static class CatColours
{
    /// <summary>The appearance to draw the cat with.</summary>
    public static CatAppearance Of(CatRecord cat)
    {
        ArgumentNullException.ThrowIfNull(cat);
        var settings = App.Services?.GetService<SettingsService>()?.Current;
        var catalog = App.Services?.GetService<GameCatalogService>()?.Current;
        var appearance = cat.Appearance;
        if (settings is { ClassColours: true } && catalog is not null
            && catalog.Classes.FirstOrDefault(c => string.Equals(c.Id, cat.Collar, StringComparison.OrdinalIgnoreCase)) is { Palettes: { Count: > 0 } palettes })
        {
            appearance = appearance with { PaletteIndex = palettes[(int)(Math.Abs(cat.Id.Value) % palettes.Count)] };
        }

        if (settings is { ShowItems: true } && catalog is not null && Worn(cat, catalog) is { IsEmpty: false } worn)
        {
            appearance = appearance with { Worn = worn };
        }

        return appearance;
    }

    /// <summary>The pictures (data/items/*.gon <c>frame</c>) of the items a cat wears; items the game data does not know are left out.</summary>
    public static WornItems Worn(CatRecord cat, IGameCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(cat);
        ArgumentNullException.ThrowIfNull(catalog);
        int Frame(EquipmentSlot slot) =>
            cat.Equipment.FirstOrDefault(e => e.Slot == slot)?.Item is { } item && catalog.Item(item.Id) is { Frame: int f } ? f : 0;
        return new WornItems(Frame(EquipmentSlot.Head), Frame(EquipmentSlot.Face), Frame(EquipmentSlot.Neck), Frame(EquipmentSlot.Weapon), Frame(EquipmentSlot.Trinket));
    }
}
