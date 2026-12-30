using CatManager.Core.Models;
using CatManager.Core.Save;

namespace CatManager.Core.Colony;

/// <summary>An adventure team the save, or an earlier backup of it, tells about.</summary>
/// <param name="Name">The team's name; null when it had not set out yet when the save was made.</param>
/// <param name="Cats">Its cats, in the save's order, those that fell on the way included.</param>
/// <param name="Day">The day it was first seen under this name, if the save says.</param>
/// <param name="IsOutNow">True for the team in the loaded save.</param>
public sealed record ExpeditionTeam(string? Name, IReadOnlyList<CatId> Cats, long? Day, bool IsOutNow);

/// <summary>A team as one save file has it. The cats' entropy tells whether they are the same cats as in another save.</summary>
public sealed record TeamSighting(string? Name, IReadOnlyList<(CatId Id, ulong Entropy)> Cats, long? Day);

/// <summary>
/// The teams that went on adventures. A save holds only the team that is out; earlier ones come from the game's own
/// backups of the same save, of which the game keeps a limited number, and from what the app kept of them.
/// </summary>
public static class ExpeditionTeams
{
    /// <summary>The team in this save, or null when none is out.</summary>
    public static TeamSighting? Seen(SaveSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return snapshot.Adventure is { } party
               && party.Team.Where(snapshot.Cats.ContainsKey).Select(id => (id, snapshot.Cats[id].Entropy)).ToList() is { Count: > 0 } cats
            ? new TeamSighting(party.TeamName, cats, snapshot.CurrentDay)
            : null;
    }

    /// <summary>
    /// The teams of this campaign: the one out now first, then the latest. A sighting from another campaign in the same
    /// slot (its cat numbers belong to other cats here) or from a later day than this save is left out, as is one with
    /// cats this save does not know. The same team seen several times counts once.
    /// </summary>
    public static IReadOnlyList<ExpeditionTeam> Combine(SaveSnapshot snapshot, IEnumerable<TeamSighting> earlier)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(earlier);
        var now = Seen(snapshot);
        var valid = earlier
            .Where(s => !(s.Day > snapshot.CurrentDay)
                        && s.Cats.Count > 0
                        && s.Cats.All(c => snapshot.Cats.TryGetValue(c.Id, out var cat) && cat.Entropy == c.Entropy))
            .ToList();
        var teams = new List<ExpeditionTeam>();
        foreach (var same in (now is null ? valid : valid.Prepend(now)).GroupBy(s => string.Join(',', s.Cats.Select(c => c.Id.Value).Order())))
        {
            var isNow = now is not null && same.Contains(now);
            // Backups from before the team set out have no name yet; they are the same team.
            var named = same.Where(s => s.Name is not null).GroupBy(s => s.Name).ToList();
            foreach (var g in named.Count > 0 ? named : same.GroupBy(s => s.Name))
            {
                teams.Add(new ExpeditionTeam(g.Key, [.. g.First().Cats.Select(c => c.Id)], g.Min(s => s.Day),
                    isNow && (named.Count == 0 || now!.Name is null || g.Key == now.Name)));
            }
        }

        return [.. teams.OrderByDescending(t => t.IsOutNow).ThenByDescending(t => t.Day)];
    }
}
