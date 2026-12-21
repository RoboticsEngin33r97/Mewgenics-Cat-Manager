using System.Collections.Concurrent;
using System.Windows.Media;
using CatManager.GameData;
using CatManager.GameData.CatArt;
using CatManager.WPF.Services;
using Microsoft.Extensions.Logging;

namespace CatManager.WPF.Portraits;

/// <summary>Which game icon to show: an ability, a passive or disorder, or a status keyword.</summary>
/// <param name="Frame">The game's frame around the icon (ability card, passive or disorder frame); None for the bare icon.</param>
/// <param name="Tint">Class colour "#RRGGBB" for the frame; null to leave the frame as the game draws it.</param>
/// <param name="Title">Shown with the enlarged icon when hovered (e.g. the ability's name).</param>
/// <param name="Description">Shown under the title when hovered.</param>
/// <param name="Look">For an item, its colours (the palette of the cat wearing it); for a mutation, the cat whose part it is.</param>
public sealed record IconRef(GameIconKind Kind, string Name, IconFrame Frame = IconFrame.None, string? Tint = null, string? Title = null, string? Description = null, CatLook? Look = null)
{
    /// <summary>What the picture depends on (the cache key): not the title or description.</summary>
    internal (GameIconKind, string, IconFrame, string?, CatLook?) Art => (Kind, Name, Frame, Tint, Look);

    /// <summary>The icon to draw when the game has none for this one (e.g. an enemy move without its own icon); null for none.</summary>
    public IconRef? Next { get; init; }
}

/// <summary>
/// Ability, passive, disorder and status icons drawn from the game's own art in the user's installation
/// (swfs/ability_icons.swf, swfs/ui.swf; never bundled or saved). Loaded once in the background; cached per icon.
/// </summary>
public sealed partial class GameIconService(SettingsService settings, PortraitService portraits, ILogger<GameIconService> logger)
{
    private readonly ConcurrentDictionary<(GameIconKind, string, IconFrame, string?, CatLook?), ImageSource?> _cache = new();
    private readonly Lock _lock = new();
    private Task<GameIconLibrary?>? _loading;
    private string? _loadedPath;

    public async Task<ImageSource?> GetAsync(IconRef icon)
    {
        ArgumentNullException.ThrowIfNull(icon);
        if (_cache.TryGetValue(icon.Art, out var cached))
        {
            return cached ?? (icon.Next is { } next ? await GetAsync(next).ConfigureAwait(false) : null);
        }

        var library = await LibraryAsync().ConfigureAwait(false);
        if (library is null)
        {
            return null;
        }

        var composer = icon.Kind is GameIconKind.Item or GameIconKind.Mutation or GameIconKind.Crown ? await portraits.ComposerAsync().ConfigureAwait(false) : null;
        var image = await Task.Run(() => Render(library, composer, icon)).ConfigureAwait(false);
        _cache[icon.Art] = image;
        return image ?? (icon.Next is { } fallback ? await GetAsync(fallback).ConfigureAwait(false) : null);
    }

    private DrawingImage? Render(GameIconLibrary library, CatArtComposer? composer, IconRef icon)
    {
        try
        {
            if (icon.Kind is GameIconKind.Item or GameIconKind.Mutation or GameIconKind.Crown)
            {
                return composer is null ? null : Boxed(library, composer, icon);
            }

            if (library.DrawFramed(icon.Kind, icon.Name, icon.Frame, Tint(icon.Tint)) is not { } node)
            {
                return null;
            }

            var image = new DrawingImage(portraits.Builder.Build(new CatPicture(node, [])));
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is InvalidDataException or KeyNotFoundException or ArgumentException or IndexOutOfRangeException)
        {
            LogRenderFailed(ex, icon.ToString());
            return null;
        }
    }

    /// <summary>
    /// An item's or a body part's picture in the cat's colours, inside the game's item box (tinted with the class colour
    /// when given). Without the box, the picture alone.
    /// </summary>
    private DrawingImage? Boxed(GameIconLibrary library, CatArtComposer composer, IconRef icon)
    {
        CatPicture? picture;
        if (icon.Kind == GameIconKind.Crown)
        {
            picture = int.TryParse(icon.Name, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var crown)
                ? composer.CrownPicture(crown)
                : null;
        }
        else if (icon.Kind == GameIconKind.Item)
        {
            var parts = icon.Name.Split(':');
            picture = parts.Length == 2 && int.TryParse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var frame)
                ? composer.ItemPicture(parts[0], frame)
                : null;
        }
        else
        {
            picture = icon.Look is { } look && Enum.TryParse<CatManager.Core.Models.BodyPartSlot>(icon.Name, out var slot) ? composer.PartPicture(look, slot) : null;
        }

        if (picture is null)
        {
            return null;
        }

        var content = portraits.Builder.Build(picture);
        var box = icon.Frame == IconFrame.Box && library.ItemBox(Tint(icon.Tint)) is { } node ? portraits.Builder.Build(new CatPicture(node, [])) : null;
        Drawing drawing = content;
        if (box is not null && !box.Bounds.IsEmpty && !content.Bounds.IsEmpty)
        {
            // The picture fills the inside of the box (its frame is about a tenth of its width on each side).
            var inner = box.Bounds;
            inner.Inflate(-inner.Width * 0.13, -inner.Height * 0.13);
            var c = content.Bounds;
            var k = Math.Min(inner.Width / c.Width, inner.Height / c.Height);
            var placed = new DrawingGroup
            {
                Children = { content },
                Transform = new MatrixTransform(k, 0, 0, k,
                    inner.X + ((inner.Width - (c.Width * k)) / 2) - (c.X * k),
                    inner.Y + ((inner.Height - (c.Height * k)) / 2) - (c.Y * k)),
            };
            drawing = new DrawingGroup { Children = { box, placed } };
        }

        var image = new DrawingImage(drawing);
        image.Freeze();
        return image;
    }

    private Task<GameIconLibrary?> LibraryAsync()
    {
        var path = GameCatalogService.ResolvePackagePath(settings.Current);
        lock (_lock)
        {
            if (_loading is null || _loadedPath != path)
            {
                _loadedPath = path;
                _cache.Clear();
                _loading = Task.Run(() => Load(path));
            }

            return _loading;
        }
    }

    private GameIconLibrary? Load(string? path)
    {
        if (path is null || !File.Exists(path))
        {
            return null;
        }

        try
        {
            return GameIconLibrary.Load(GpakArchive.Open(path));
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or KeyNotFoundException or FormatException)
        {
            LogLoadFailed(ex, path);
            return null;
        }
    }

    private static CatManager.GameData.Swf.SwfColor? Tint(string? hex) =>
        hex is { Length: 7 } && hex[0] == '#' && uint.TryParse(hex.AsSpan(1), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out var v)
            ? new CatManager.GameData.Swf.SwfColor((byte)(v >> 16), (byte)(v >> 8), (byte)v, 255)
            : null;

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not load game icons from {Path}")]
    private partial void LogLoadFailed(Exception ex, string path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not draw icon {Icon}")]
    private partial void LogRenderFailed(Exception ex, string icon);
}

/// <summary>Which game icon belongs to an ability, passive, disorder or injury (names from the game data).</summary>
public static class TraitIcons
{
    public static IconRef Ability(CatManager.Core.GameData.IGameCatalog? catalog, string id) =>
        new(GameIconKind.Ability, catalog?.Ability(id)?.Icon ?? id, IconFrame.Ability, ClassTint(catalog, catalog?.Ability(id)?.Class),
            catalog?.Ability(id)?.Name ?? id, catalog?.Ability(id)?.Description);

    public static IconRef Passive(CatManager.Core.GameData.IGameCatalog? catalog, string id, int level = 0) =>
        new(GameIconKind.Passive, catalog?.Passive(id)?.IconFor(level) ?? id,
            catalog?.Passive(id)?.IsDisorder == true ? IconFrame.Disorder : IconFrame.Passive, ClassTint(catalog, catalog?.Passive(id)?.Class),
            catalog?.Passive(id)?.Name ?? id, catalog?.Passive(id)?.Describe(level));

    /// <summary>The colour of the class an ability or passive belongs to; null for none (or one without a colour).</summary>
    public static string? ClassTint(CatManager.Core.GameData.IGameCatalog? catalog, string? classId) =>
        classId is null ? null : catalog?.Classes.FirstOrDefault(c => string.Equals(c.Id, classId, StringComparison.OrdinalIgnoreCase))?.Colors is [var first, ..] ? first : null;

    /// <summary>Injury slot (index-aligned with injuries.gon) → the game's injury or curse status icon.</summary>
    public static IconRef Injury(int index) => new(GameIconKind.Status, GameIconLibrary.InjuryKeyword(index), Title: index == 10 ? "Cursed" : "Injury");

    /// <summary>The collar of a class, as the game draws it (ui.swf ClassCollar).</summary>
    public static IconRef Collar(CatManager.Core.GameData.IGameCatalog? catalog, string classId) =>
        new(GameIconKind.Collar, classId, Title: (catalog?.ClassName(classId) ?? classId) + " collar");

    /// <summary>
    /// An item's picture in the game's grey item box, in the item's own colours (the game draws an item the same on every cat).
    /// Null when the game data gives the item no picture.
    /// </summary>
    public static IconRef? Item(CatManager.Core.GameData.IGameCatalog? catalog, string itemId)
    {
        if (catalog?.Item(itemId) is not { Slot: { } slot, Frame: int frame } info || CatArtComposer.IconClip(slot) is null)
        {
            return null;
        }
        return new IconRef(GameIconKind.Item, slot.ToLowerInvariant() + ":" + frame.ToString(System.Globalization.CultureInfo.InvariantCulture),
            IconFrame.Box, null, info.Name, info.Description);
    }

    /// <summary>A cat's body part (a mutation or birth defect) on its own, in the cat's colours, in the game's item box.</summary>
    public static IconRef Mutation(CatLook cat, CatManager.Core.Models.BodyPartSlot slot, string title, string? description, string? tint = null) =>
        new(GameIconKind.Mutation, slot.ToString(), IconFrame.Box, tint, title, description, cat with { Worn = null });

    /// <summary>The box tint for a cat: its class colour while cats are shown in class colours, otherwise none (the game's own grey).</summary>
    public static string? BoxTint(CatManager.Core.GameData.IGameCatalog? catalog, string? classId, bool classColours) =>
        classColours ? ClassTint(catalog, classId) : null;

    /// <summary>The game's grave (interactive_objects.swf Tombstone), shown next to a dead cat.</summary>
    public static IconRef Tombstone { get; } = new(GameIconKind.WorldObject, GameIconLibrary.Tombstone, Title: "Dead");

    /// <summary>The game's own sex icon (ui.swf FontIcon_male, FontIcon_female, FontIcon_neutral).</summary>
    public static IconRef Sex(CatManager.Core.Models.Sex sex) => sex switch
    {
        CatManager.Core.Models.Sex.Male => new(GameIconKind.Symbol, "FontIcon_male", Title: "Male"),
        CatManager.Core.Models.Sex.Female => new(GameIconKind.Symbol, "FontIcon_female", Title: "Female"),
        _ => new(GameIconKind.Symbol, "FontIcon_neutral", Title: "Neutral (either sex)"),
    };
}
