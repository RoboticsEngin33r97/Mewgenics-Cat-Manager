using System.Collections.Concurrent;
using CatManager.Core.Abstractions;
using CatManager.Core.Colony;
using CatManager.SaveParser.Binary;
using Microsoft.Data.Sqlite;

namespace CatManager.SaveParser;

/// <summary>
/// Finds the adventure teams in the backups the game itself keeps of a save (<c>saves\backups\*.savbackup</c>). Each
/// backup is read like a save, through a private copy, and only once as long as it does not change.
/// </summary>
public sealed class TeamHistoryReader(ISaveReader reader)
{
    private readonly ConcurrentDictionary<(string Path, DateTime Written), TeamSighting?> _read = new();

    /// <summary>The team in each backup of this save that has one, oldest first. A backup that cannot be read is skipped.</summary>
    public async Task<IReadOnlyList<TeamSighting>> ReadAsync(string savePath, CancellationToken ct = default)
    {
        var teams = new List<TeamSighting>();
        foreach (var path in Backups(savePath))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var key = (path, File.GetLastWriteTimeUtc(path));
                if (!_read.TryGetValue(key, out var team))
                {
                    team = ExpeditionTeams.Seen(await reader.ReadAsync(path, ct).ConfigureAwait(false));
                    _read[key] = team;
                }

                if (team is not null)
                {
                    teams.Add(team);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or SaveFormatException or SqliteException)
            {
                // A damaged or vanished backup only means one team fewer to choose from.
            }
        }

        return teams;
    }

    /// <summary>The game's backups of this save's slot, oldest first; also when the save is itself one of the backups.</summary>
    public static IReadOnlyList<string> Backups(string savePath)
    {
        ArgumentException.ThrowIfNullOrEmpty(savePath);
        var full = Path.GetFullPath(savePath);
        var folder = Path.GetDirectoryName(full)!;
        var slot = Path.GetFileNameWithoutExtension(full);
        if (string.Equals(Path.GetFileName(folder), "backups", StringComparison.OrdinalIgnoreCase))
        {
            slot = slot.Split('_')[0]; // steamcampaign01_2026-12-15_20-49.savbackup
        }
        else
        {
            folder = Path.Combine(folder, "backups");
        }

        try
        {
            return Directory.Exists(folder)
                ? [.. Directory.EnumerateFiles(folder, "*.savbackup")
                    .Where(f => Path.GetFileName(f).StartsWith(slot + "_", StringComparison.OrdinalIgnoreCase))
                    .Order(StringComparer.OrdinalIgnoreCase)]
                : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
