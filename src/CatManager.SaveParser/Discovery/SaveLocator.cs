// Steam and save discovery ported from MewTree src/locate.py.
// MewTree: Copyright (c) 2026 MewTree authors, MIT License (see THIRD_PARTY_NOTICES.md).
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace CatManager.SaveParser.Discovery;

/// <summary>A save file found on disk.</summary>
/// <param name="SteamId">The SteamID64 folder the save lives in.</param>
/// <param name="AccountName">Steam persona name from loginusers.vdf, if known.</param>
/// <param name="IsTest">File name starts with "test" (the game's test slots).</param>
public sealed record SaveLocation(string Path, string SteamId, string? AccountName, DateTimeOffset LastWriteUtc, bool IsTest);

/// <summary>Where the locator looked, for troubleshooting ("where did it search?").</summary>
public sealed record DiscoveryReport(IReadOnlyList<string> SteamRoots, IReadOnlyList<string> SteamLibraries, IReadOnlyList<string> SaveRoots, IReadOnlyList<SaveLocation> Saves, string? GamePackagePath);

/// <summary>
/// Finds Steam, Mewgenics saves (<c>%APPDATA%\Glaiel Games\Mewgenics\&lt;SteamID&gt;\saves\*.sav</c>) and
/// the game's resources.gpak. Overrides: STEAM_DIR, MEWGENICS_SAVES, MEWGENICS_GPAK.
/// Only reads; never creates folders or files.
/// </summary>
public static partial class SaveLocator
{
    private static readonly string GameSubdir = System.IO.Path.Combine("Glaiel Games", "Mewgenics");

    /// <summary>Looks for Steam, the user's saves and the game package in every known place and reports where it looked.</summary>
    public static DiscoveryReport Discover()
    {
        var roots = SteamRoots();
        var libs = SteamLibraries(roots);
        var saveRoots = SaveRoots();
        return new DiscoveryReport(roots, libs, saveRoots, FindSaves(saveRoots, PersonaNames(roots)), FindGamePackage(libs));
    }

    /// <summary>Steam installation folders: the STEAM_DIR override, the registry and the usual install paths. Only existing folders are returned.</summary>
    public static IReadOnlyList<string> SteamRoots()
    {
        var c = new List<string?> { Environment.GetEnvironmentVariable("STEAM_DIR") };
        if (OperatingSystem.IsWindows())
        {
            c.Add(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string);
            c.Add(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string);
            c.Add(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam", "InstallPath", null) as string);
            foreach (var env in new[] { "ProgramFiles(x86)", "ProgramFiles" })
            {
                var pf = Environment.GetEnvironmentVariable(env);
                if (!string.IsNullOrEmpty(pf))
                {
                    c.Add(System.IO.Path.Combine(pf, "Steam"));
                }
            }
        }

        return Unique(c);
    }

    /// <summary>Steam library folders listed in each root's libraryfolders.vdf, plus the roots themselves.</summary>
    public static IReadOnlyList<string> SteamLibraries(IReadOnlyList<string> roots)
    {
        ArgumentNullException.ThrowIfNull(roots);
        var libs = new List<string?>(roots);
        foreach (var r in roots)
        {
            foreach (var vdf in new[] { System.IO.Path.Combine(r, "steamapps", "libraryfolders.vdf"), System.IO.Path.Combine(r, "config", "libraryfolders.vdf") })
            {
                var text = TryReadText(vdf);
                if (text is null)
                {
                    continue;
                }

                libs.AddRange(LibraryPathRegex().Matches(text).Select(m => m.Groups[1].Value.Replace(@"\\", @"\", StringComparison.Ordinal)));
            }
        }

        return Unique(libs);
    }

    /// <summary>SteamID64 → persona name, read from loginusers.vdf (for labelling save folders only).</summary>
    public static IReadOnlyDictionary<string, string> PersonaNames(IReadOnlyList<string> roots)
    {
        ArgumentNullException.ThrowIfNull(roots);
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var r in roots)
        {
            var text = TryReadText(System.IO.Path.Combine(r, "config", "loginusers.vdf"));
            if (text is null)
            {
                continue;
            }

            foreach (Match m in LoginUserRegex().Matches(text))
            {
                var p = PersonaRegex().Match(m.Groups[2].Value);
                if (p.Success)
                {
                    names[m.Groups[1].Value] = p.Groups[1].Value;
                }
            }
        }

        return names;
    }

    /// <summary>Folders that can hold Mewgenics saves: the MEWGENICS_SAVES override and %APPDATA%\Glaiel Games\Mewgenics.</summary>
    public static IReadOnlyList<string> SaveRoots()
    {
        var c = new List<string?> { Environment.GetEnvironmentVariable("MEWGENICS_SAVES") };
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (!string.IsNullOrEmpty(appData))
        {
            c.Add(System.IO.Path.Combine(appData, GameSubdir));
        }

        return Unique(c);
    }

    /// <summary>Every *.sav under &lt;root&gt;\&lt;SteamID&gt;\saves, campaign saves first, newest first.</summary>
    public static IReadOnlyList<SaveLocation> FindSaves(IReadOnlyList<string> saveRoots, IReadOnlyDictionary<string, string> personaNames)
    {
        ArgumentNullException.ThrowIfNull(saveRoots);
        ArgumentNullException.ThrowIfNull(personaNames);
        var list = new List<SaveLocation>();
        foreach (var root in saveRoots)
        {
            foreach (var account in SafeEnumerate(() => Directory.EnumerateDirectories(root)))
            {
                var saves = System.IO.Path.Combine(account, "saves");
                foreach (var file in SafeEnumerate(() => Directory.EnumerateFiles(saves, "*.sav")))
                {
                    var id = System.IO.Path.GetFileName(account);
                    var info = new FileInfo(file);
                    list.Add(new SaveLocation(info.FullName, id, personaNames.GetValueOrDefault(id),
                        new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero),
                        info.Name.StartsWith("test", StringComparison.OrdinalIgnoreCase)));
                }
            }
        }

        return list.OrderBy(s => s.IsTest).ThenByDescending(s => s.LastWriteUtc).ToList();
    }

    /// <summary>Path of the game's resources.gpak (the MEWGENICS_GPAK override or a Steam library), or null.</summary>
    public static string? FindGamePackage(IReadOnlyList<string> libraries)
    {
        ArgumentNullException.ThrowIfNull(libraries);
        var env = Environment.GetEnvironmentVariable("MEWGENICS_GPAK");
        if (!string.IsNullOrEmpty(env))
        {
            return File.Exists(env) ? System.IO.Path.GetFullPath(env) : null;
        }

        return libraries.Select(l => System.IO.Path.Combine(l, "steamapps", "common", "Mewgenics", "resources.gpak")).FirstOrDefault(File.Exists);
    }

    private static List<string> Unique(IEnumerable<string?> paths)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();
        foreach (var p in paths)
        {
            if (string.IsNullOrWhiteSpace(p))
            {
                continue;
            }

            string full;
            try
            {
                full = System.IO.Path.GetFullPath(p);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                continue;
            }

            if (Directory.Exists(full) && seen.Add(full))
            {
                result.Add(full);
            }
        }

        return result;
    }

    private static string? TryReadText(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static List<string> SafeEnumerate(Func<IEnumerable<string>> enumerate)
    {
        try
        {
            return enumerate().ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"")]
    private static partial Regex LibraryPathRegex();

    [GeneratedRegex("\"(7656\\d{13})\"\\s*\\{(.*?)\\}", RegexOptions.Singleline)]
    private static partial Regex LoginUserRegex();

    [GeneratedRegex("\"PersonaName\"\\s+\"([^\"]*)\"")]
    private static partial Regex PersonaRegex();
}
