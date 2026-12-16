using CatManager.SaveParser.Discovery;

namespace CatManager.Tests.Support;

/// <summary>
/// Test that reads the game's art from the developer's own Mewgenics installation (resources.gpak) and their save copy
/// under &lt;repo&gt;/saves. Skipped when either is missing. Nothing from the game is stored in the repository.
/// </summary>
public sealed class GameInstalledFactAttribute : FactAttribute
{
    public GameInstalledFactAttribute()
    {
        if (GameInstall.Package is null)
        {
            Skip = "Mewgenics resources.gpak not found on this machine";
        }
        else if (GameInstall.Save("steamcampaign01.sav") is null)
        {
            Skip = "Real save not found under <repo>/saves";
        }
    }
}

internal static class GameInstall
{
    private static readonly Lazy<string?> PackagePath = new(() =>
        Environment.GetEnvironmentVariable("MEWGENICS_GPAK") is { } p && File.Exists(p)
            ? p
            : SaveLocator.FindGamePackage(SaveLocator.SteamLibraries(SaveLocator.SteamRoots())));

    public static string? Package => PackagePath.Value;

    public static string? Save(string name)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "saves", name);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }
}
