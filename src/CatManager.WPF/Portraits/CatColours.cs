using CatManager.Core.GameData;
using CatManager.Core.Models;
using CatManager.GameData.CatArt;
using CatManager.WPF.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CatManager.WPF.Portraits;

/// <summary>
/// How cats are drawn: in their own fur palette (the standard), or, when the user picks class colours, in those
/// (<see cref="ClassColours"/>); and, when the user shows items, with the items they wear.
/// </summary>
public static class CatColours
{
    /// <summary>The appearance to draw the cat with.</summary>
    public static CatAppearance Of(CatRecord cat)
    {
        ArgumentNullException.ThrowIfNull(cat);
        var settings = App.Services?.GetService<SettingsService>()?.Current;
        var catalog = App.Services?.GetService<GameCatalogService>()?.Current;
        var appearance = settings is { ClassColours: true } && catalog is not null ? ClassColours.Of(cat, catalog) : cat.Appearance;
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
