using CatManager.Core.Models;

namespace CatManager.Core.Colony;

/// <summary>
/// Which cats have been on an expedition, as far as the save tells. The save keeps the current party only, not earlier
/// ones; a cat's flags say whether it is out now, was retired from adventuring (it came back from one) or died in
/// battle. Flag meanings: DOCUMENTED (mewgenics_analysis, MewTree).
/// </summary>
public static class Expeditions
{
    /// <summary>True when the save shows that the cat has been on at least one expedition.</summary>
    public static bool HasBeenOnExpedition(CatOverview cat)
    {
        ArgumentNullException.ThrowIfNull(cat);
        return cat.Whereabouts.Status == CatStatus.OnAdventure
               || (cat.Record.Flags & (CatStatusBits.OnAdventure | CatStatusBits.Retired | CatStatusBits.DiedInBattle)) != 0;
    }

    /// <summary>Why the save says the cat has been out, for a tooltip.</summary>
    public static string Reason(CatOverview cat)
    {
        ArgumentNullException.ThrowIfNull(cat);
        if (cat.Whereabouts.Status == CatStatus.OnAdventure || cat.Record.Flags.HasFlag(CatStatusBits.OnAdventure))
        {
            return "on an expedition now";
        }

        return cat.Record.Flags.HasFlag(CatStatusBits.DiedInBattle) ? "died in battle"
            : cat.Record.Flags.HasFlag(CatStatusBits.Retired) ? "came back from an expedition (retired)"
            : "has not been on an expedition";
    }

    /// <summary>Cats that have been out, the current party first, then by name.</summary>
    public static IReadOnlyList<CatOverview> Adventurers(ColonyModel colony)
    {
        ArgumentNullException.ThrowIfNull(colony);
        var party = colony.Snapshot.Adventure?.Members.ToHashSet() ?? [];
        return [.. colony.Cats.Values.Where(HasBeenOnExpedition)
            .OrderBy(c => party.Contains(c.Record.Id) ? 0 : 1)
            .ThenBy(c => c.Record.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>The current expedition party (the save's adventure_state), in the save's order.</summary>
    public static IReadOnlyList<CatId> CurrentParty(ColonyModel colony)
    {
        ArgumentNullException.ThrowIfNull(colony);
        return [.. colony.Snapshot.Adventure?.Members.Where(colony.Cats.ContainsKey) ?? []];
    }
}
