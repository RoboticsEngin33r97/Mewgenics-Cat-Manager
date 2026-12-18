namespace CatManager.GameData;

/// <summary>
/// Turns an archive entry name into a path inside a chosen folder, or refuses it. Entry names come from the archive
/// file, not from this program, so a name must never reach outside the folder ("zip slip"): no "..", no rooted, drive
/// or UNC paths, no alternate data streams (":"), no device names, and the resolved full path must lie inside the folder.
/// </summary>
public static class ArchivePaths
{
    private static readonly HashSet<string> Devices = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    /// <summary>The full path for <paramref name="entryName"/> inside <paramref name="root"/>; null when the name is unsafe.</summary>
    public static string? ResolveInside(string root, string entryName)
    {
        ArgumentException.ThrowIfNullOrEmpty(root);
        if (string.IsNullOrWhiteSpace(entryName) || entryName.Contains(':', StringComparison.Ordinal) || entryName.Contains('\0', StringComparison.Ordinal))
        {
            return null;
        }

        var normalised = entryName.Replace('\\', '/');
        if (normalised.StartsWith('/') || Path.IsPathRooted(entryName))
        {
            return null;
        }

        var segments = normalised.Split('/');
        var invalid = Path.GetInvalidFileNameChars();
        foreach (var s in segments)
        {
            if (s.Length == 0 || s is "." or ".." || s.EndsWith('.') || s.EndsWith(' ') || s.IndexOfAny(invalid) >= 0
                || Devices.Contains(Path.GetFileNameWithoutExtension(s)))
            {
                return null;
            }
        }

        var fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;
        var target = Path.GetFullPath(Path.Combine([fullRoot, .. segments]));
        return target.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase) ? target : null;
    }
}
