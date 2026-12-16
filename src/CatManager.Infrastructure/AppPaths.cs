namespace CatManager.Infrastructure;

/// <summary>Where the application keeps its own files. Override with CATMANAGER_DATA_DIR (tests, portable use).</summary>
public static class AppPaths
{
    public static string DataDirectory
    {
        get
        {
            var overrideDir = Environment.GetEnvironmentVariable("CATMANAGER_DATA_DIR");
            return !string.IsNullOrWhiteSpace(overrideDir)
                ? overrideDir
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MewgenicsCatManager");
        }
    }

    public static string UserDatabase => Path.Combine(DataDirectory, "userdata.db");
    public static string SettingsFile => Path.Combine(DataDirectory, "settings.json");
    public static string LogDirectory => Path.Combine(DataDirectory, "logs");

    /// <summary>
    /// Stable identity of a campaign: "&lt;SteamID folder&gt;/&lt;file name&gt;" for saves in the game's folder layout,
    /// otherwise the full path. Backups of a slot map to the same key as the slot.
    /// </summary>
    public static string SaveKey(string savePath)
    {
        ArgumentException.ThrowIfNullOrEmpty(savePath);
        var full = Path.GetFullPath(savePath);
        var file = Path.GetFileName(full);
        var dir = Path.GetDirectoryName(full);
        if (string.Equals(Path.GetFileName(dir), "backups", StringComparison.OrdinalIgnoreCase))
        {
            // steamcampaign01_2026-12-15_20-49.savbackup -> steamcampaign01.sav
            var stem = Path.GetFileNameWithoutExtension(file);
            var cut = stem.IndexOf('_', StringComparison.Ordinal);
            file = (cut > 0 ? stem[..cut] : stem) + ".sav";
            dir = Path.GetDirectoryName(dir);
        }

        if (string.Equals(Path.GetFileName(dir), "saves", StringComparison.OrdinalIgnoreCase))
        {
            var account = Path.GetFileName(Path.GetDirectoryName(dir));
            if (!string.IsNullOrEmpty(account))
            {
                return $"{account}/{file}".ToLowerInvariant();
            }
        }

        return full.ToLowerInvariant();
    }
}
