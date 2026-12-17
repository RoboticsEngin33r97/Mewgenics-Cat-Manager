using System.Globalization;
using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CatManager.Core.Models;

namespace CatManager.Analytics;

/// <summary>A funny line and who says it: a cat or NPC of the game (their lines are read from the game) or the app itself.</summary>
/// <param name="FromGame">True when the words are the game's own (text table), false when the app wrote them.</param>
public sealed record HumorLine(string Speaker, IReadOnlyList<string> Lines, bool FromGame);

/// <summary>
/// Mewgenics humour for the app: the cats' own lines and the house NPCs' tips are read from the user's game; the
/// rest are the app's own jokes, marked as such. Nothing here feeds a calculation, and the caller decides whether humour
/// is on (setting <c>Humor</c>).
/// </summary>
public static class ColonyHumor
{
    /// <summary>Shown while a save loads.</summary>
    public static IReadOnlyList<string> LoadingLines { get; } =
    [
        "Counting toe beans…",
        "Herding cats. This may take a moment.",
        "Untangling the family tree…",
        "Asking the cats to hold still…",
        "Sniffing the save file…",
        "Working out who is whose father. Awkward.",
        "Checking under the couch for missing kittens…",
        "Scooping the litter box of data…",
    ];

    /// <summary>NPC tip topics about breeding, for the Breeding Planner (the game's Tink).</summary>
    public static IReadOnlyList<string> BreedingTopics { get; } = ["INBREEDING", "STIMULATION", "COMFORT", "MUTATION", "BASESTATS", "HEALTH"];

    /// <summary>The app's comment on an inbreeding coefficient.</summary>
    public static string InbreedingQuip(double coi) => coi switch
    {
        <= 0 => "Fresh blood. The family reunion needs name tags.",
        < 0.10 => "Distant cousins. Probably fine.",
        < 0.25 => "The family reunion will be short: everyone is already in the house.",
        < 0.50 => "The family tree is starting to look like a family stick.",
        <= 0.80 => "This family tree is a circle.",
        _ => "This family tree is a single dot.",
    };

    /// <summary>A line a cat of this class says in the game (before a boss, setting out, coming home); null when the game has none.</summary>
    public static HumorLine? CatLine(IGameCatalog catalog, string catName, string? classId, Random rng)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(rng);
        var lines = classId is null ? [] : catalog.CatQuotes(classId);
        if (lines.Count == 0)
        {
            lines = catalog.CatQuotes("Colorless");
        }

        return lines.Count == 0 ? null : new HumorLine(catName, [lines[rng.Next(lines.Count)]], FromGame: true);
    }

    /// <summary>The app's line for a cat that is no longer around.</summary>
    public static HumorLine GoneLine(string catName, CatStatus status, Random rng)
    {
        ArgumentNullException.ThrowIfNull(rng);
        string[] dead =
        [
            $"{catName} is not taking questions at this time.",
            $"{catName} has gone to the big litter box in the sky.",
            $"{catName} is resting. Very, very thoroughly.",
        ];
        string[] departed =
        [
            $"{catName} has moved out. They did not leave a forwarding address.",
            $"{catName} has left to pursue other interests. Mostly napping.",
        ];
        var pool = status == CatStatus.Dead ? dead : departed;
        return new HumorLine("Cat Manager", [pool[rng.Next(pool.Length)]], FromGame: false);
    }

    /// <summary>
    /// An NPC tip from the game. With <paramref name="topics"/>, only those topics (the first that exists wins when
    /// <paramref name="preferFirst"/> is set); otherwise any tip.
    /// </summary>
    public static HumorLine? Tip(IGameCatalog catalog, Random rng, IReadOnlyList<string>? topics = null, bool preferFirst = false, string? npc = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(rng);
        var tips = catalog.Tips.Where(t => npc is null || string.Equals(t.Npc, npc, StringComparison.OrdinalIgnoreCase)).ToList();
        if (topics is { Count: > 0 })
        {
            if (preferFirst && tips.FirstOrDefault(t => string.Equals(t.Topic, topics[0], StringComparison.OrdinalIgnoreCase)) is { } first)
            {
                return new HumorLine(first.Npc, first.Lines, FromGame: true);
            }

            tips = [.. tips.Where(t => topics.Contains(t.Topic, StringComparer.OrdinalIgnoreCase))];
        }

        if (tips.Count == 0)
        {
            return null;
        }

        var tip = tips[rng.Next(tips.Count)];
        return new HumorLine(tip.Npc, tip.Lines, FromGame: true);
    }

    /// <summary>The app's comments on the colony, built from its numbers; empty when there is nothing to joke about.</summary>
    public static IReadOnlyList<string> ColonyJokes(IReadOnlyCollection<CatOverview> cats)
    {
        ArgumentNullException.ThrowIfNull(cats);
        var jokes = new List<string>();
        var dead = cats.Count(c => c.Whereabouts.Status == CatStatus.Dead);
        var home = cats.Count(c => c.Whereabouts.Status == CatStatus.InHouse);
        if (dead > 0 && home > 0)
        {
            jokes.Add(string.Create(CultureInfo.InvariantCulture, $"{dead} cats have died. The {home} at home are pretending not to have noticed."));
        }

        if (cats.Where(c => c.Record.CoefficientOfInbreeding > 0).OrderByDescending(c => c.Record.CoefficientOfInbreeding).FirstOrDefault() is { } inbred
            && inbred.Record.CoefficientOfInbreeding >= 0.25)
        {
            jokes.Add(string.Create(CultureInfo.InvariantCulture, $"{inbred.Record.Name} is {inbred.Record.CoefficientOfInbreeding:P0} inbred. Their family tree has no branches."));
        }

        var disordered = cats.Count(c => c.Disorders.Count > 0);
        if (disordered > 0)
        {
            jokes.Add(string.Create(CultureInfo.InvariantCulture, $"{disordered} cats have a disorder. The others just haven't been diagnosed yet."));
        }

        if (cats.Count(c => c.Whereabouts.Status == CatStatus.OnAdventure) is > 0 and var out_)
        {
            jokes.Add(string.Create(CultureInfo.InvariantCulture, $"{out_} cats are out on an adventure. Leave a light on."));
        }

        return jokes;
    }
}
