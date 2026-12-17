namespace CatManager.GameData;

/// <summary>
/// What may leave memory. The game's sounds, pictures and Flash art are read from the user's resources.gpak into memory
/// only (decoded clips, drawings) and are never written to disk or exported by any part of this project. Only plain text
/// game data (GON, CSV, TXT, JSON) may be written out, for local study with the diagnostic tool.
/// </summary>
public static class GameMediaPolicy
{
    private static readonly string[] Exportable = [".gon", ".csv", ".txt", ".json"];

    /// <summary>True only for text data entries; false for audio, images, SWF art, fonts and anything else.</summary>
    public static bool MayExport(string entryName)
    {
        ArgumentNullException.ThrowIfNull(entryName);
        var ext = Path.GetExtension(entryName);
        return Exportable.Contains(ext, StringComparer.OrdinalIgnoreCase);
    }
}
