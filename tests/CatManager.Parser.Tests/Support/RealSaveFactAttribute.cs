namespace CatManager.Parser.Tests.Support;

/// <summary>
/// Test that runs against the developer's real save copy in &lt;repo&gt;/saves (never committed).
/// Skipped, and reported as skipped, when the file is not there.
/// </summary>
public sealed class RealSaveFactAttribute : FactAttribute
{
    public RealSaveFactAttribute(string relativePath)
    {
        if (RealSaves.Find(relativePath) is null)
        {
            Skip = $"Real save '{relativePath}' not found under <repo>/saves";
        }
    }
}

internal static class RealSaves
{
    public static string? Find(string relativePath)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "saves", relativePath);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }
}
