using System.Globalization;
using System.Numerics;
using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CatManager.Core.Models;

namespace CatManager.Analytics;

/// <summary>One cat in a suggested team and the class it should take.</summary>
/// <param name="Rank">The cat's place among the possible cats for this class, 1 = best.</param>
/// <param name="Candidates">How many possible cats there were for this class.</param>
/// <param name="Better">Better cats for this class that the team uses elsewhere (or leaves home), best first.</param>
public sealed record TeamMember(CatOverview Cat, ClassInfo Class, ClassProfile Profile, ClassCandidate Candidate, int Rank, int Candidates,
    IReadOnlyList<PairReason> Notes, IReadOnlyList<string> Better)
{
    /// <summary>Explanation of the member's class score.</summary>
    public string Explain() => Candidate.Explain(Profile);
}

/// <summary>A team: cats with one class each, and the sum of their class scores.</summary>
public sealed record TeamSuggestion(IReadOnlyList<TeamMember> Members, double Score)
{
    public double Mean => Members.Count == 0 ? 0 : Score / Members.Count;
}

/// <summary>What the team may use.</summary>
/// <param name="Classes">Ids of the classes the player can choose (unlocked ones); others are ignored.</param>
/// <param name="Size">Team size, 1 to <see cref="TeamPlanner.MaxTeamSize"/>.</param>
/// <param name="LeaveHome">Cats not to send, e.g. the best breeders.</param>
/// <param name="Breeders">Cats suggested to keep for breeding: a member among them gets a note.</param>
public sealed record TeamOptions(IReadOnlySet<string> Classes, int Size = TeamPlanner.MaxTeamSize, int Alternatives = 2,
    IReadOnlySet<CatId>? LeaveHome = null, IReadOnlySet<CatId>? Breeders = null);

/// <param name="Candidates">Cats that can take a class now (collarless, in the house, not retired), minus those left home.</param>
/// <param name="LeftHome">Cats that could go but were left home.</param>
public sealed record TeamResult(IReadOnlyList<TeamSuggestion> Teams, IReadOnlyList<CatOverview> Candidates, IReadOnlyList<ClassInfo> Classes, int LeftHome);

/// <summary>
/// Suggests a team for the next adventure and the class each cat should take. Only a collarless cat in the house that is
/// not retired can take a class (<see cref="ClassAdvisor.CanTakeClass"/>). A team has up to four cats (the game asks
/// before you embark with fewer) and, without a Blank Collar, each class once: the collar screen offers one collar per
/// class. The team with the highest sum of class scores (<see cref="ClassProfile"/>: weights from the game's class data,
/// stats with mutation changes) is found exactly by dynamic programming over the classes used; the next best teams are
/// the alternatives. Abilities, passives and how classes work together in battle are not weighed (ESTIMATED).
/// </summary>
public static class TeamPlanner
{
    public const int MaxTeamSize = 4;

    /// <summary>Classes beyond this count are not considered (the search keeps a bit per class).</summary>
    public const int MaxClasses = 30;

    /// <summary>The best team of at most four cats with one class each, and the next best alternatives, found exactly by dynamic programming (BREEDING_FORMULAS.md §23).</summary>
    public static TeamResult Suggest(ColonyModel colony, TeamOptions options)
    {
        ArgumentNullException.ThrowIfNull(colony);
        ArgumentNullException.ThrowIfNull(options);
        var size = Math.Clamp(options.Size, 1, MaxTeamSize);
        var keep = Math.Max(1, options.Alternatives + 1);
        var classes = colony.Catalog.Classes
            .Where(c => !ClassAdvisor.IsCollarless(c.Id) && options.Classes.Contains(c.Id))
            .Select(c => (Info: c, Profile: ClassProfile.FromGameData(c)))
            .Where(c => c.Profile.TotalWeight > 0)
            .OrderBy(c => c.Info.Advanced).ThenBy(c => c.Info.Name, StringComparer.Ordinal)
            .Take(MaxClasses)
            .ToList();
        var able = colony.Cats.Values.Where(ClassAdvisor.CanTakeClass).OrderBy(c => c.Id).ToList();
        var cats = able.Where(c => options.LeaveHome?.Contains(c.Id) != true).ToList();
        var leftHome = able.Count - cats.Count;
        if (cats.Count == 0 || classes.Count == 0)
        {
            return new TeamResult([], cats, [.. classes.Select(c => c.Info)], leftHome);
        }

        // Every cat's score for every class, and each class's ranking of all cats that could go (left-home ones included,
        // so a member can say who would be better).
        var ranked = classes.Select(c => ClassAdvisor.RankCats(able, c.Profile)).ToList();
        var score = cats.Select(cat => ranked.Select(r => r.First(x => x.Cat.Id == cat.Id)).ToList()).ToList();

        // states: classes used (bit mask) -> best partial teams, each a list of (cat, class) in cat order.
        var states = new Dictionary<int, List<Partial>> { [0] = [new Partial(0, [])] };
        for (var i = 0; i < cats.Count; i++)
        {
            var next = states.ToDictionary(kv => kv.Key, kv => new List<Partial>(kv.Value));
            foreach (var (mask, partials) in states)
            {
                if (BitOperations.PopCount((uint)mask) >= size)
                {
                    continue;
                }

                for (var j = 0; j < classes.Count; j++)
                {
                    if ((mask & (1 << j)) != 0)
                    {
                        continue;
                    }

                    var to = mask | (1 << j);
                    if (!next.TryGetValue(to, out var list))
                    {
                        next[to] = list = [];
                    }

                    list.AddRange(partials.Select(p => new Partial(p.Score + score[i][j].Score, [.. p.Picks, (i, j)])));
                }
            }

            foreach (var key in next.Keys.ToList())
            {
                next[key] = [.. next[key].OrderByDescending(p => p.Score).ThenBy(p => p.Key, StringComparer.Ordinal).Take(keep)];
            }

            states = next;
        }

        var members = states.Keys.Max(m => BitOperations.PopCount((uint)m));
        var teams = states.Where(kv => BitOperations.PopCount((uint)kv.Key) == members)
            .SelectMany(kv => kv.Value)
            .OrderByDescending(p => p.Score).ThenBy(p => p.Key, StringComparer.Ordinal)
            .Take(keep)
            .Select(p => new TeamSuggestion([.. p.Picks
                .Select(pick => Member(cats[pick.Cat], classes[pick.Class].Info, classes[pick.Class].Profile, score[pick.Cat][pick.Class], ranked[pick.Class], options))
                .OrderBy(m => m.Class.Advanced).ThenBy(m => m.Class.Name, StringComparer.Ordinal)], p.Score))
            .ToList();
        return new TeamResult(teams, cats, [.. classes.Select(c => c.Info)], leftHome);
    }

    private static TeamMember Member(CatOverview cat, ClassInfo cls, ClassProfile profile, ClassCandidate me, IReadOnlyList<ClassCandidate> ranking, TeamOptions options)
    {
        var rank = ranking.Count(c => c.Score > me.Score + 1e-9) + 1;
        var better = ranking.Where(c => c.Score > me.Score + 1e-9).Select(c => c.Cat.Name).ToList();
        var notes = new List<PairReason>();
        var main = string.Join(" and ", profile.Weights.Where(w => w.Value > 0).OrderByDescending(w => w.Value).Take(2)
            .Select(w => string.Create(CultureInfo.InvariantCulture, $"{ClassProfile.Abbreviation(w.Key)} {me.Stats[w.Key].Effective}")));
        if (rank == 1)
        {
            notes.Add(new PairReason(ReasonKind.Good, "Best fit",
                $"Your best collarless cat for {cls.Name}: {main}.", 1));
        }
        else
        {
            notes.Add(new PairReason(ReasonKind.Mixed, $"#{rank} for {cls.Name}",
                $"Number {rank} of {ranking.Count} for {cls.Name} ({main}). {Join(better)} {(better.Count == 1 ? "fits" : "fit")} it better but {(better.Count == 1 ? "is" : "are")} worth more in another class or left home.", 0.5));
        }

        if (cat.Disorders.Count > 0)
        {
            notes.Add(new PairReason(ReasonKind.Bad, "Disorders",
                $"{cat.Disorders.Count} disorder{(cat.Disorders.Count == 1 ? "" : "s")}: {string.Join(", ", cat.Disorders.Select(d => d.Id))}.", 0.6));
        }

        if (cat.Record.Injuries.Total > 0)
        {
            notes.Add(new PairReason(ReasonKind.Bad, "Injured",
                string.Create(CultureInfo.InvariantCulture, $"{cat.Record.Injuries.Total} injur{(cat.Record.Injuries.Total == 1 ? "y" : "ies")}; the stats above already include what they take away."), 0.4));
        }

        if (options.Breeders?.Contains(cat.Id) == true)
        {
            notes.Add(new PairReason(ReasonKind.Mixed, "Good breeder",
                "Suggested to keep for breeding (Keep or Give Away). A cat can die on an adventure; it still breeds when it comes home retired.", 0.3));
        }

        return new TeamMember(cat, cls, profile, me, rank, ranking.Count, notes, better);
    }

    private static string Join(List<string> names) => names.Count switch
    {
        0 => "",
        1 => names[0],
        <= 3 => string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1],
        _ => string.Create(CultureInfo.InvariantCulture, $"{names[0]}, {names[1]} and {names.Count - 2} more"),
    };

    private sealed record Partial(double Score, IReadOnlyList<(int Cat, int Class)> Picks)
    {
        public string Key { get; } = string.Join(",", Picks.Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.Cat}:{p.Class}")));
    }
}
