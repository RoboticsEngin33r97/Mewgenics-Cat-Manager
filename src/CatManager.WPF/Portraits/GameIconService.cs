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
public sealed record IconRef(GameIconKind Kind, string Name, IconFrame Frame = IconFrame.None, string? Tint = null);

/// <summary>
/// Ability, passive, disorder and status icons drawn from the game's own art in the user's installation
/// (swfs/ability_icons.swf, swfs/ui.swf; never bundled or saved). Loaded once in the background; cached per icon.
/// </summary>
public sealed partial class GameIconService(SettingsService settings, PortraitService portraits, ILogger<GameIconService> logger)
{
    private readonly ConcurrentDictionary<IconRef, ImageSource?> _cache = new();
    private readonly Lock _lock = new();
    private Task<GameIconLibrary?>? _loading;
    private string? _loadedPath;

    public async Task<ImageSource?> GetAsync(IconRef icon)
    {
        ArgumentNullException.ThrowIfNull(icon);
        if (_cache.TryGetValue(icon, out var cached))
        {
            return cached;
        }

        var library = await LibraryAsync().ConfigureAwait(false);
        if (library is null)
        {
            return null;
        }

        var image = await Task.Run(() => Render(library, icon)).ConfigureAwait(false);
        _cache[icon] = image;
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
        new(GameIconKind.Ability, catalog?.Ability(id)?.Icon ?? id, IconFrame.Ability, ClassTint(catalog, catalog?.Ability(id)?.Class));

    public static IconRef Passive(CatManager.Core.GameData.IGameCatalog? catalog, string id, int level = 0) =>
        new(GameIconKind.Passive, catalog?.Passive(id)?.IconFor(level) ?? id,
            catalog?.Passive(id)?.IsDisorder == true ? IconFrame.Disorder : IconFrame.Passive, ClassTint(catalog, catalog?.Passive(id)?.Class));

    /// <summary>The colour of the class an ability or passive belongs to; null for none (or one without a colour).</summary>
    public static string? ClassTint(CatManager.Core.GameData.IGameCatalog? catalog, string? classId) =>
        classId is null ? null : catalog?.Classes.FirstOrDefault(c => string.Equals(c.Id, classId, StringComparison.OrdinalIgnoreCase))?.Colors is [var first, ..] ? first : null;

    /// <summary>Injury slot (index-aligned with injuries.gon) → the game's injury or curse status icon.</summary>
    public static IconRef Injury(int index) => new(GameIconKind.Status, GameIconLibrary.InjuryKeyword(index));
}
