using System.Globalization;
using CatManager.Breeding.Genetics;
using CatManager.Breeding.Inheritance;
using CatManager.Breeding.Rooms;
using CatManager.Core.Colony;
using CatManager.Core.Models;

namespace CatManager.Analytics;

/// <summary>Two cats at home that would have strong kittens.</summary>
/// <param name="Room">The room they share, else the one with the most Stimulation; null when the rooms' stats are not known.</param>
/// <param name="Together">They are in that room already.</param>
/// <param name="Expected">The sum of the seven inherited stats a kitten can expect; with Stimulation unknown, what it gets at Stimulation 0.</param>
/// <param name="Best">The sum when every stat is the better parent's.</param>
public sealed record BreedPair(CatOverview A, CatOverview B, RoomStats? Room, bool Together, double Expected, int Best);

/// <summary>
/// Which cats to breed before sending a team, and whether the team is hardly stronger than strays (BREEDING_FORMULAS.md §28).
/// The stat inheritance is <see cref="InheritanceCalculator"/>'s; the limits and the choice of pairs are ESTIMATED.
/// </summary>
public static class BreedingAdvisor
{
    /// <summary>The seven inherited stats of a stray added up (TESTED: 63 of 73 strays in one campaign, the other ten 36).</summary>
    public const int StrayTotal = 35;

    /// <summary>Below this mean total a team counts as hardly stronger than strays, below <see cref="ModestTotal"/> as a little stronger.</summary>
    public const int WeakTotal = 38;
    public const int ModestTotal = 42;

    /// <summary>Pairs whose cats are kept home.</summary>
    public const int PairsToKeep = 2;

    private const int GoodStimulation = 50;

    private static readonly StatKind[] Stats = Enum.GetValues<StatKind>();

    /// <summary>The seven inherited stats added up.</summary>
    public static int Total(CatOverview cat)
    {
        ArgumentNullException.ThrowIfNull(cat);
        return Stats.Sum(k => cat.Record.Stats.Heritable[k]);
    }

    /// <summary>The best pairs of cats in the house, each cat once: the highest expected kitten first. Kittens, close relatives and cats that only like their own sex are left out.</summary>
    public static IReadOnlyList<BreedPair> BestPairs(ColonyModel colony, KinshipCalculator? kinship = null, int count = PairsToKeep)
    {
        ArgumentNullException.ThrowIfNull(colony);
        kinship ??= new KinshipCalculator(colony.Snapshot.Pedigree);
        var rooms = RoomCalculator.Compute(colony.Snapshot, colony.Catalog);
        var known = rooms.CatalogAvailable ? rooms.Rooms.Where(r => r.UnknownFurniture.Count == 0 && !r.BreedingSuppressed).ToList() : [];
        var liveliest = known.OrderByDescending(r => r.Stimulation).FirstOrDefault();
        var cats = colony.Cats.Values
            .Where(c => c.Whereabouts.Status == CatStatus.InHouse && !TeamPlanner.IsKitten(c) && c.Record.Personality.Sexuality <= 0.9)
            .OrderBy(c => c.Id).ToList();
        var pairs = new List<BreedPair>();
        for (var i = 0; i < cats.Count; i++)
        {
            for (var j = i + 1; j < cats.Count; j++)
            {
                var (a, b) = (cats[i], cats[j]);
                if ((a.Record.Sex == b.Record.Sex && a.Record.Sex != Sex.Neutral) || kinship.Kinship(a.Id, b.Id) > KeepOrGiveAdvisor.PartnerKinship)
                {
                    continue;
                }

                var shared = known.FirstOrDefault(r => r.Cats.Contains(a.Id) && r.Cats.Contains(b.Id));
                var room = shared ?? liveliest;
                var stats = Stats.Select(k => InheritanceCalculator.Stat(k, a.Record.Stats.Heritable[k], b.Record.Stats.Heritable[k], room?.Stimulation ?? 0)).ToList();
                pairs.Add(new BreedPair(a, b, room, shared is not null, stats.Sum(s => s.Expected), stats.Sum(s => s.Max)));
            }
        }

        var used = new HashSet<CatId>();
        var best = new List<BreedPair>();
        foreach (var p in pairs.OrderByDescending(p => p.Expected).ThenByDescending(p => p.Best).ThenBy(p => p.A.Id).ThenBy(p => p.B.Id))
        {
            if (best.Count >= count)
            {
                break;
            }

            if (!used.Contains(p.A.Id) && !used.Contains(p.B.Id))
            {
                used.Add(p.A.Id);
                used.Add(p.B.Id);
                best.Add(p);
            }
        }

        return best;
    }

    /// <summary>The best pair, or null when no two cats at home can have kittens.</summary>
    public static BreedPair? BestPair(ColonyModel colony) => BestPairs(colony, count: 1) is [var best, ..] ? best : null;

    /// <summary>The cats not to risk on an adventure: those of the best pairs, and the favourites.</summary>
    public static IReadOnlySet<CatId> KeepHome(ColonyModel colony, KinshipCalculator? kinship = null, Func<CatId, bool>? isFavourite = null) =>
        BestPairs(colony, kinship).SelectMany(p => new[] { p.A.Id, p.B.Id })
            .Concat(colony.Cats.Keys.Where(id => isFavourite?.Invoke(id) == true))
            .ToHashSet();

    /// <summary>A warning when the team's cats are hardly stronger than strays, and the pair to breed first. Empty for a strong team.</summary>
    public static IReadOnlyList<PairReason> Warnings(TeamSuggestion team, BreedPair? pair)
    {
        ArgumentNullException.ThrowIfNull(team);
        if (team.Members.Count == 0)
        {
            return [];
        }

        var mean = team.Members.Average(m => Total(m.Cat));
        if (mean >= ModestTotal)
        {
            return [];
        }

        var weak = mean < WeakTotal;
        var list = new List<PairReason>
        {
            new(weak ? ReasonKind.Bad : ReasonKind.Mixed, "Weak cats", string.Create(CultureInfo.InvariantCulture,
                $"{(weak ? "These cats are hardly stronger than strays" : "These cats are only a little stronger than strays")}: their inherited stats add up to {mean:0.#} on average, a stray's to {StrayTotal}. The best choice among weak cats is still a weak team. Breed stronger ones before a hard route, or turn back early."), 0.95),
        };
        if (pair is not null && pair.Expected > StrayTotal)
        {
            list.Add(new PairReason(ReasonKind.Mixed, "Breed first", Describe(pair), 0.94));
        }

        return list;
    }

    /// <summary>What the pair's kittens can expect and what would help.</summary>
    public static string Describe(BreedPair pair)
    {
        ArgumentNullException.ThrowIfNull(pair);
        var text = string.Create(CultureInfo.InvariantCulture, $"Breed {pair.A.Name} and {pair.B.Name} first: a kitten's stats add up to about {pair.Expected:0.#}, {pair.Best} at best.");
        if (pair.Room is not { } room)
        {
            return text + " More Stimulation in their room raises it.";
        }

        text += pair.Together ? $" They share {room.DisplayName}" : $" Put them together in {room.DisplayName}";
        text += string.Create(CultureInfo.InvariantCulture, $" (Stimulation {room.Stimulation}): it takes the better parent's stat {BreedingRules.HigherStatChance(room.Stimulation):P0} of the time");
        return text + (room.Stimulation < GoodStimulation
            ? string.Create(CultureInfo.InvariantCulture, $"; Stimulation {GoodStimulation} would make it {BreedingRules.HigherStatChance(GoodStimulation):P0}.")
            : ".");
    }
}
