using CatManager.Core.GameData;
using CatManager.GameData;
using CatManager.Infrastructure;
using CatManager.SaveParser.Discovery;
using Microsoft.Extensions.Logging;

namespace CatManager.WPF.Services;

/// <summary>Loads the game's names and descriptions from the user's installation, once, in the background.</summary>
public sealed partial class GameCatalogService(ILogger<GameCatalogService> logger)
{
    private Task<IGameCatalog>? _loading;
    private string? _loadedKey;

    public string? PackagePath { get; private set; }

    /// <summary>The catalog last loaded; null until one is. For lookups that cannot wait (class colours in bindings).</summary>
    public IGameCatalog? Current { get; private set; }

    public Task<IGameCatalog> GetAsync(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var key = $"{settings.GamePackagePath}|{settings.GameTextLanguage}";
        if (_loading is null || _loadedKey != key)
        {
            _loadedKey = key;
            _loading = Task.Run(() => Current = Load(settings));
        }

        return _loading;
    }

    private IGameCatalog Load(AppSettings settings)
    {
        var path = ResolvePackagePath(settings);

        PackagePath = path;
        if (path is null || !File.Exists(path))
        {
            return new EmptyGameCatalog("Mewgenics installation (resources.gpak) not found. Set it in Settings to see game names.");
        }

        try
        {
            var catalog = GameCatalog.Load(GpakArchive.Open(path), settings.GameTextLanguage);
            foreach (var issue in catalog.LoadIssues)
            {
                LogIssue(issue);
            }

            return catalog;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or KeyNotFoundException or FormatException)
        {
            LogFailed(ex, path);
            return new EmptyGameCatalog($"Could not read game data: {ex.Message}");
        }
    }

    /// <summary>The configured resources.gpak, or the one found through Steam.</summary>
    public static string? ResolvePackagePath(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return string.IsNullOrWhiteSpace(settings.GamePackagePath)
            ? SaveLocator.FindGamePackage(SaveLocator.SteamLibraries(SaveLocator.SteamRoots()))
            : settings.GamePackagePath;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Game data: {Issue}")]
    private partial void LogIssue(string issue);

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not load game data from {Path}")]
    private partial void LogFailed(Exception ex, string path);
}
