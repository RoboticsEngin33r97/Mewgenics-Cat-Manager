using System.Collections.Concurrent;
using System.Windows.Media;
using CatManager.GameData;
using CatManager.GameData.CatArt;
using CatManager.WPF.Services;
using Microsoft.Extensions.Logging;

namespace CatManager.WPF.Portraits;

/// <summary>
/// Pictures of the user's cats drawn from the game's own art in the local installation (never bundled or saved).
/// Loads the art once in the background; pictures are cached per appearance.
/// </summary>
public sealed partial class PortraitService(SettingsService settings, ILogger<PortraitService> logger)
{
    private readonly ArtDrawingBuilder _builder = new();
    private readonly ConcurrentDictionary<(CatLook, bool, CatFace), ImageSource?> _cache = new();
    private Task<CatArtComposer?>? _loading;
    private string? _loadedPath;

    /// <summary>Why pictures are unavailable, once loading has failed.</summary>
    public string? UnavailableReason { get; private set; }

    /// <param name="wholeBody">True: the whole cat in the family tree pose; false: the head only.</param>
    /// <param name="face">Closed eyes or an open mouth (for blinking and meowing pictures).</param>
    public async Task<ImageSource?> GetAsync(CatAppearance appearance, bool wholeBody, CatFace face = CatFace.Normal)
    {
        ArgumentNullException.ThrowIfNull(appearance);
        var look = CatLook.From(appearance);
        if (_cache.TryGetValue((look, wholeBody, face), out var cached))
        {
            return cached;
        }

        var composer = await ComposerAsync().ConfigureAwait(false);
        if (composer is null)
        {
            return null;
        }

        var image = await Task.Run(() => Render(composer, look, wholeBody, face)).ConfigureAwait(false);
        _cache[(look, wholeBody, face)] = image;
        return image;
    }

    private DrawingImage? Render(CatArtComposer composer, CatLook look, bool wholeBody, CatFace face)
    {
        try
        {
            var picture = wholeBody ? composer.Body(look) ?? composer.Face(look, face) : composer.Face(look, face);
            if (picture is null)
            {
                return null;
            }

            var image = new DrawingImage(_builder.Build(picture));
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is InvalidDataException or KeyNotFoundException or ArgumentException or IndexOutOfRangeException)
        {
            LogRenderFailed(ex, look.ToString());
            return null;
        }
    }

    /// <summary>Turns game art into WPF drawings; thread-safe, shared with the animated cats.</summary>
    public ArtDrawingBuilder Builder => _builder;

    /// <summary>The cat art of the installation (loaded once); null when unavailable.</summary>
    public Task<CatArtComposer?> ComposerAsync()
    {
        var path = GameCatalogService.ResolvePackagePath(settings.Current);
        lock (_cache)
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

    private CatArtComposer? Load(string? path)
    {
        if (path is null || !File.Exists(path))
        {
            UnavailableReason = "Mewgenics installation (resources.gpak) not found.";
            return null;
        }

        try
        {
            UnavailableReason = null;
            return CatArtComposer.Load(GpakArchive.Open(path));
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or KeyNotFoundException)
        {
            UnavailableReason = "Could not read the cat art: " + ex.Message;
            LogLoadFailed(ex, path);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not load cat art from {Path}")]
    private partial void LogLoadFailed(Exception ex, string path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not draw cat {Look}")]
    private partial void LogRenderFailed(Exception ex, string look);
}
