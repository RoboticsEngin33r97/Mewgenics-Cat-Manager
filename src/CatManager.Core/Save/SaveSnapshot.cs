using CatManager.Core.Models;

namespace CatManager.Core.Save;

/// <summary>One parent/child row of <c>files/pedigree</c>. Parents are null where the game wrote -1 (founders, strays).</summary>
public sealed record PedigreeEntry(CatId Child, CatId? ParentA, CatId? ParentB, double CoefficientOfInbreeding)
{
    public bool IsFounder => ParentA is null && ParentB is null;
}

/// <summary>The game's memo of a parent pair's kitten COI (second table in <c>files/pedigree</c>).</summary>
public sealed record ParentPairCoi(CatId ParentA, CatId ParentB, double CoefficientOfInbreeding);

/// <summary>Parsed <c>files/pedigree</c>.</summary>
public sealed record PedigreeData(
    IReadOnlyDictionary<CatId, PedigreeEntry> Entries,
    IReadOnlyList<ParentPairCoi> PairMemo,
    IReadOnlySet<CatId> AccessibleCats);

/// <summary>A cat placed in the house (<c>files/house_state</c>). The three doubles are not yet understood.</summary>
public sealed record HouseAssignment(CatId Cat, string Room, double Unknown0, double Unknown1, double Unknown2);

/// <summary>
/// The current adventure party (<c>files/adventure_state</c>). The header, the team name and the member lists are
/// understood; what lies between (statuses, weather, party classes) is counted but not interpreted.
/// </summary>
/// <param name="Members">The cats still in the party; a cat that died on the way is no longer listed.</param>
/// <param name="TeamName">The team's name; null when the save has none yet (the party has not set out) or it could not be read.</param>
/// <param name="Lineup">The cats the team was formed with, in the save's order, fallen ones included; empty when it could not be read.</param>
public sealed record AdventureParty(uint FormatVersion, IReadOnlyList<CatId> Members, int UninterpretedBytes,
    string? TeamName = null, IReadOnlyList<CatId>? Lineup = null)
{
    /// <summary>The whole team: the line-up, or the remaining members when the save did not tell.</summary>
    public IReadOnlyList<CatId> Team => Lineup is { Count: > 0 } l ? l : Members;
}

/// <summary>
/// The game's record of one NPC's favor (<c>files/npc_progress</c>). Step ids are those of data/npc_favor_unlocks.gon.
/// </summary>
/// <param name="ReachedSteps">The reward steps already reached, in order.</param>
/// <param name="NextStep">The step the NPC works toward now.</param>
/// <param name="Progress">Cats counted toward <paramref name="NextStep"/> so far.</param>
/// <param name="AcceptingCats">The NPC takes cats through the pipe now.</param>
/// <param name="Unlocked">The NPC has come to the house.</param>
public sealed record NpcProgress(IReadOnlyList<string> ReachedSteps, string NextStep, int Progress, bool AcceptingCats, bool Unlocked);

/// <summary>
/// What the game has unlocked (<c>files/unlocks</c>): seven lists of ids. TESTED on save 1.1 against
/// data/adventure_progression_unlocks.gon and the save's unlock counters: list 0 the classes, list 4 the bosses and
/// minibosses that join their area's pool only once unlocked (<c>unlock_boss</c>). The other lists are kept, not interpreted.
/// </summary>
public sealed record SaveUnlocks(uint FormatVersion, IReadOnlyList<IReadOnlyList<string>> Lists)
{
    public IReadOnlyList<string> Classes => Lists.Count > 0 ? Lists[0] : [];

    /// <summary>Ids of the gated bosses and minibosses (data/adventure_progression_unlocks.gon <c>unlock_boss</c>) that are unlocked.</summary>
    public IReadOnlyList<string> Bosses => Lists.Count > 4 ? Lists[4] : [];
}

/// <summary>A row of the <c>furniture</c> table.</summary>
public sealed record FurniturePlacement(
    long Key,
    uint FormatVersion,
    string FurnitureId,
    string AuxString,
    string Room,
    int X,
    int Y,
    IReadOnlyList<int> TrailingValues);

/// <summary>A value of the <c>properties</c> table (SQLite column type ANY).</summary>
public sealed record SaveProperty(string Key, long? IntValue, double? RealValue, string? TextValue, byte[]? BlobValue)
{
    public object? Value => (object?)IntValue ?? (object?)RealValue ?? (object?)TextValue ?? BlobValue;
}

/// <summary>Versions found in the save, for detecting format changes.</summary>
/// <param name="GameVersionString">properties.version_string (e.g. "1.1").</param>
/// <param name="CatRecordVersions">Distinct cat record format versions seen.</param>
/// <param name="IsSupported">True when every versioned structure matches a version this parser was verified against.</param>
public sealed record GameVersionInfo(
    string? GameVersionString,
    long? CompatibilityIndex,
    IReadOnlyList<uint> CatRecordVersions,
    ulong? PedigreeMapVersion,
    uint? HouseStateVersion,
    uint? AdventureStateVersion,
    bool IsSupported);

/// <summary>Identity of the save file that was read.</summary>
public sealed record SaveFileInfo(string Path, long Length, DateTimeOffset LastWriteUtc, string Sha256);

public enum ParseSeverity
{
    /// <summary>An assumption about the format did not hold; data was still read.</summary>
    Warning,
    /// <summary>A record or structure could not be read and was skipped.</summary>
    Error,
}

/// <summary>A problem found while reading. Never silently dropped.</summary>
public sealed record ParseIssue(ParseSeverity Severity, string Scope, string? Key, string Message);

/// <summary>Everything read from one save file at one point in time.</summary>
public sealed record SaveSnapshot
{
    public required SaveFileInfo File { get; init; }
    public required GameVersionInfo Version { get; init; }
    public required DateTimeOffset ReadAtUtc { get; init; }

    /// <summary>properties.current_day; null if missing.</summary>
    public required long? CurrentDay { get; init; }

    public required IReadOnlyDictionary<CatId, CatRecord> Cats { get; init; }
    public required PedigreeData? Pedigree { get; init; }
    public required IReadOnlyList<HouseAssignment> House { get; init; }
    public required AdventureParty? Adventure { get; init; }
    public required IReadOnlyList<FurniturePlacement> Furniture { get; init; }
    public required IReadOnlyDictionary<string, SaveProperty> Properties { get; init; }
    public required IReadOnlyList<ParseIssue> Issues { get; init; }

    /// <summary>Each NPC's favor (files/npc_progress), in the save's order; empty when the record is missing or not understood.</summary>
    public IReadOnlyList<NpcProgress> NpcProgress { get; init; } = [];

    /// <summary>What the game has unlocked (files/unlocks); null when the record is missing or not understood.</summary>
    public SaveUnlocks? Unlocks { get; init; }
}

/// <summary>Parse issues with the same severity, scope and message, as one line (a save can repeat one thousands of times).</summary>
/// <param name="Keys">The first few keys (e.g. cat ids) the issue was raised for.</param>
public sealed record ParseIssueGroup(ParseSeverity Severity, string Scope, string Message, int Count, IReadOnlyList<string> Keys)
{
    /// <summary>"cat 61, 62, 63 and 2,997 more", or just the scope when no key was given.</summary>
    public string Where
    {
        get
        {
            if (Keys.Count == 0)
            {
                return Count == 1 ? Scope : $"{Scope} ({Count.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} times)";
            }

            var more = Count - Keys.Count;
            return $"{Scope} {string.Join(", ", Keys)}" + (more > 0 ? $" and {more.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} more" : "");
        }
    }

    public static IReadOnlyList<ParseIssueGroup> Of(IEnumerable<ParseIssue> issues, int keysShown = 5)
    {
        ArgumentNullException.ThrowIfNull(issues);
        return [.. issues
            .GroupBy(i => (i.Severity, i.Scope, i.Message))
            .OrderByDescending(g => g.Key.Severity)
            .ThenByDescending(g => g.Count())
            .Select(g => new ParseIssueGroup(g.Key.Severity, g.Key.Scope, g.Key.Message, g.Count(),
                [.. g.Where(i => i.Key is not null).Select(i => i.Key!).Take(keysShown)]))];
    }
}
