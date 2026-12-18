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
public sealed record IconRef(GameIconKind Kind, string Name, IconFrame Frame = IconFrame.None, string? Tint = null, string? Title = null, string? Description = null)
{
    /// <summary>What the picture depends on (the cache key): not the title or description.</summary>
    internal (GameIconKind, string, IconFrame, string?) Art => (Kind, Name, Frame, Tint);
}

/// <summary>
/// Ability, passive, disorder and status icons drawn from the game's own art in the user's installation
/// (swfs/ability_icons.swf, swfs/ui.swf; never bundled or saved). Loaded once in the background; cached per icon.
/// </summary>
public sealed partial class GameIconService(SettingsService settings, PortraitService portraits, ILogger<GameIconService> logger)
{
    private readonly ConcurrentDictionary<(GameIconKind, string, IconFrame, string?), ImageSource?> _cache = new();
    private readonly Lock _lock = new();
    private Task<GameIconLibrary?>? _loading;
    private string? _loadedPath;

    public async Task<ImageSource?> GetAsync(IconRef icon)
    {
        ArgumentNullException.ThrowIfNull(icon);
        if (_cache.TryGetValue(icon.Art, out var cached))
        {
            return cached;
        }

        var library = await LibraryAsync().ConfigureAwait(false);
        if (library is null)
        {
            return null;
        }

        var image = await Task.Run(() => Render(library, icon)).ConfigureAwait(false);
        _cache[icon.Art] = image;
        return image;
    }

    private DrawingImage? Render(GameIconLibrary library, IconRef icon)
    {
        try
        {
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
