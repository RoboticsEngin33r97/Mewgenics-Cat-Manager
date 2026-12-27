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
/// <param name="Abilities">How the cat's own abilities and passives fit the class (<see cref="TeamPlanner.AbilityFit"/>).</param>
public sealed record TeamMember(CatOverview Cat, ClassInfo Class, ClassProfile Profile, ClassCandidate Candidate, int Rank, int Candidates,
    IReadOnlyList<PairReason> Notes, IReadOnlyList<string> Better, ClassAbilityFit Abilities)
{
    /// <summary>Points against what the team will face (<see cref="TeamOptions.Against"/>); <see cref="BossFit.None"/> without.</summary>
    public BossFit Against { get; init; } = BossFit.None;

    /// <summary>What <see cref="Against"/> is called in the explanation.</summary>
    public string AgainstLabel { get; init; } = "route";

    /// <summary>The member's score for its class: the stat score plus the ability bonus, plus its points against the route.</summary>
    public double Total => Candidate.Score + Abilities.Bonus + Against.Points;

    /// <summary>Explanation of the member's class score, with the ability bonus when there is one.</summary>
    public string Explain()
    {
        var text = Candidate.Explain(Profile);
        if (Abilities.Parts.Count > 0)
        {
            text += string.Create(CultureInfo.InvariantCulture, $"; abilities {Abilities.Bonus:+0.##} ({string.Join(", ", Abilities.Parts)})");
        }

        if (Against.Parts.Count > 0)
        {
            text += string.Create(CultureInfo.InvariantCulture, $"; {AgainstLabel} {Against.Points:+0.##;-0.##;0} ({string.Join(", ", Against.Parts)})");
        }

        return Abilities.Parts.Count + Against.Parts.Count == 0 ? text : text + string.Create(CultureInfo.InvariantCulture, $" → {Total:0.00}");
    }
}

/// <summary>
/// How much a cat's own abilities fit a class, in class-score points (stat units). The weights are ESTIMATED: the wiki says
/// a class decides which abilities are offered after its fights, and that a Skill Stone makes spells of the cat's own class
/// cost 1 mana less (Classes, last edited 18 Dec 2026), but not how much that is worth against a stat point.
/// </summary>
/// <param name="WeighAbilities">False: class scores from stats only, as before.</param>
/// <param name="Active">Per active ability of the class itself (the ability's <c>class</c> in the game data).</param>
/// <param name="Passive">Per passive of the class itself.</param>
/// <param name="Role">Per active ability of another class whose effect suits the class's role (a heal on a Cleric, a defence on a Tank, …).</param>
public sealed record TeamAbilityWeights(bool WeighAbilities = true, double Active = 1.5, double Passive = 1.5, double Role = 0.5)
{
    public static TeamAbilityWeights Default { get; } = new();
}

/// <summary>A cat's ability bonus for one class and what it is made of, e.g. "Rally (Cleric) +1".</summary>
/// <param name="Own">Names of the cat's abilities and passives that belong to this class.</param>
public sealed record ClassAbilityFit(double Bonus, IReadOnlyList<string> Parts, IReadOnlyList<string> Own)
{
    public static ClassAbilityFit None { get; } = new(0, [], []);
}

/// <summary>A team: cats with one class each, and the sum of their class scores.</summary>
public sealed record TeamSuggestion(IReadOnlyList<TeamMember> Members, double Score)
{
    public double Mean => Members.Count == 0 ? 0 : Score / Members.Count;

    /// <summary>Points for the team as a whole (<see cref="TeamOptions.TeamBonus"/>), not part of <see cref="Score"/>.</summary>
    public double Bonus { get; init; }
}

/// <summary>What the team may use.</summary>
/// <param name="Classes">Ids of the classes the player can choose (unlocked ones); others are ignored.</param>
/// <param name="Size">Team size, 1 to <see cref="TeamPlanner.MaxTeamSize"/>.</param>
/// <param name="LeaveHome">Cats not to send, e.g. the best breeders.</param>
/// <param name="Breeders">Cats suggested to keep for breeding: a member among them gets a note.</param>
/// <param name="Abilities">How the cats' abilities count; null = <see cref="TeamAbilityWeights.Default"/>.</param>
/// <param name="Against">
/// What the team will face (the Path Guide's route, BREEDING_FORMULAS.md §26): extra points for a cat in a class, added to its
/// class score. Null: none.
/// </param>
public sealed record TeamOptions(IReadOnlySet<string> Classes, int Size = TeamPlanner.MaxTeamSize, int Alternatives = 2,
    IReadOnlySet<CatId>? LeaveHome = null, IReadOnlySet<CatId>? Breeders = null, TeamAbilityWeights? Abilities = null,
    Func<CatOverview, ClassInfo, BossFit>? Against = null)
{
    /// <summary>The difficulty the adventure is played on; null for Normal. Not read from the save: the player chooses it.</summary>
    public DifficultyInfo? Difficulty { get; init; }

    /// <summary>What <see cref="Against"/> stands for in the explanations: "route", or "health" without a route.</summary>
    public string AgainstLabel { get; init; } = "route";

    /// <summary>
    /// Points for the team as a whole (the Path Guide's fights, <see cref="FightPlan.Points"/>), added to the members' scores when
    /// teams are compared. Null: none.
    /// </summary>
    public Func<IReadOnlyList<(CatOverview Cat, ClassInfo Class)>, double>? TeamBonus { get; init; }
}

/// <param name="Candidates">Cats that can take a class now (collarless, in the house, not retired, not a kitten), minus those left home.</param>
/// <param name="LeftHome">Cats that could go but were left home.</param>
/// <param name="Kittens">Collarless cats in the house that are still kittens (<see cref="TeamPlanner.IsKitten"/>) and cannot go yet.</param>
public sealed record TeamResult(IReadOnlyList<TeamSuggestion> Teams, IReadOnlyList<CatOverview> Candidates, IReadOnlyList<ClassInfo> Classes, int LeftHome, int Kittens = 0);

/// <summary>
/// Suggests a team for the next adventure and the class each cat should take. Only a collarless cat in the house that is
/// not retired can take a class (<see cref="ClassAdvisor.CanTakeClass"/>). A kitten (<see cref="IsKitten"/>) cannot go on an adventure yet. A team has up to four cats (the game asks
/// before you embark with fewer) and, without a Blank Collar, each class once: the collar screen offers one collar per
/// class. A cat's score for a class is its stat score (<see cref="ClassProfile"/>: weights from the game's class data,
/// stats with mutation changes) plus a bonus for its own abilities and passives of that class (<see cref="AbilityFit"/>):
/// a collarless cat that inherited Cleric spells leans towards Cleric rather than Tank. The team with the highest sum is
/// found exactly by dynamic programming over the classes used; the next best teams are the alternatives. How classes
/// work together in battle is not weighed (ESTIMATED).
/// </summary>
public static class TeamPlanner
{
    public const int MaxTeamSize = 4;

    /// <summary>Classes beyond this count are not considered (the search keeps a bit per class).</summary>
    public const int MaxClasses = 30;

    /// <summary>
    /// Oldest age, in days, at which a cat is still a kitten and cannot go on an adventure. TESTED: in game, a cat 1 day
    /// old is still a kitten and cannot be sent (player observation, 20 Dec 2026). DOCUMENTED: Tink takes "kittens, 1 day
    /// old" (her dialogue and the wiki). Whether a cat 2 days old can always go is not checked.
    /// </summary>
    public const int KittenMaxAgeDays = 1;

    /// <summary>A cat that is still a kitten: at most <see cref="KittenMaxAgeDays"/> days old. Unknown age: not a kitten.</summary>
    public static bool IsKitten(CatOverview cat)
    {
        ArgumentNullException.ThrowIfNull(cat);
        return cat.AgeDays is { } age && age <= KittenMaxAgeDays;
    }

    /// <summary>A cat that can be sent on the next adventure and take a class there: <see cref="ClassAdvisor.CanTakeClass"/> and not a kitten.</summary>
    public static bool CanGo(CatOverview cat) => ClassAdvisor.CanTakeClass(cat) && !IsKitten(cat);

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
        var able = colony.Cats.Values.Where(CanGo).OrderBy(c => c.Id).ToList();
        var kittens = colony.Cats.Values.Count(c => ClassAdvisor.CanTakeClass(c) && IsKitten(c));
        var cats = able.Where(c => options.LeaveHome?.Contains(c.Id) != true).ToList();
        var leftHome = able.Count - cats.Count;
        if (cats.Count == 0 || classes.Count == 0)
        {
            return new TeamResult([], cats, [.. classes.Select(c => c.Info)], leftHome, kittens);
        }

        // Every cat's score for every class (stats + ability bonus), and each class's ranking of all cats that could go
        // (left-home ones included, so a member can say who would be better).
        var weights = options.Abilities ?? TeamAbilityWeights.Default;
        var ranked = classes.Select(c => ClassAdvisor.RankCats(able, c.Profile)
                .Select(x => new Fit(x, AbilityFit(x.Cat, c.Info, colony.Catalog, weights), options.Against?.Invoke(x.Cat, c.Info) ?? BossFit.None))
                .OrderByDescending(f => f.Total).ThenByDescending(f => f.Candidate.BaseScore).ThenBy(f => f.Candidate.Cat.Id)
                .ToList())
            .ToList();
        var score = cats.Select(cat => ranked.Select(r => r.First(x => x.Candidate.Cat.Id == cat.Id)).ToList()).ToList();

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

                    list.AddRange(partials.Select(p => new Partial(p.Score + score[i][j].Total, [.. p.Picks, (i, j)])));
                }
            }

            foreach (var key in next.Keys.ToList())
            {
                next[key] = [.. next[key].OrderByDescending(p => p.Score).ThenBy(p => p.Key, StringComparer.Ordinal).Take(keep)];
            }

            states = next;
        }

        var members = states.Keys.Max(m => BitOperations.PopCount((uint)m));
        // The whole team counts too (TeamOptions.TeamBonus): the search above cannot see it, so improve its best teams by
        // swapping a cat, a class, or both, until nothing helps.
        var found = states.Where(kv => BitOperations.PopCount((uint)kv.Key) == members)
            .SelectMany(kv => kv.Value)
            .OrderByDescending(p => p.Score).ThenBy(p => p.Key, StringComparer.Ordinal)
            .Take(keep)
            .Select(p => (Partial: p, Bonus: 0.0))
            .ToList();
        if (options.TeamBonus is { } teamBonus)
        {
            found = Improve(found.Select(f => f.Partial).ToList(), cats, classes.Select(c => c.Info).ToList(), score, teamBonus)
                .Take(keep).ToList();
        }

        var teams = found
            .Select(f => new TeamSuggestion([.. f.Partial.Picks
                .Select(pick => Member(cats[pick.Cat], classes[pick.Class].Info, classes[pick.Class].Profile, score[pick.Cat][pick.Class], ranked[pick.Class], options,
                    OtherClassAbilities(cats[pick.Cat], classes[pick.Class].Info, colony.Catalog, weights)))
                .OrderBy(m => m.Class.Advanced).ThenBy(m => m.Class.Name, StringComparer.Ordinal)], f.Partial.Score) { Bonus = f.Bonus })
            .ToList();
        return new TeamResult(teams, cats, [.. classes.Select(c => c.Info)], leftHome, kittens);
    }

    /// <summary>
    /// Local search from each of <paramref name="starts"/>: take the single change (another cat, another class, both, or two
    /// members trading classes) that raises Σ scores + team bonus the most, until none does. Not a proof of the best team, but it
    /// starts from the best teams by scores. The order is fixed, so the result is the same every time.
    /// </summary>
    private static List<(Partial Partial, double Bonus)> Improve(List<Partial> starts, List<CatOverview> cats, List<ClassInfo> classes,
        List<List<Fit>> score, Func<IReadOnlyList<(CatOverview Cat, ClassInfo Class)>, double> teamBonus)
    {
        const int options = 160;
        var all = Enumerable.Range(0, cats.Count).SelectMany(i => Enumerable.Range(0, classes.Count).Select(j => (Cat: i, Class: j)))
            .OrderByDescending(x => score[x.Cat][x.Class].Total + teamBonus([(cats[x.Cat], classes[x.Class])]))
            .ThenBy(x => x.Cat).ThenBy(x => x.Class)
            .Take(options)
            .ToList();
        var known = new Dictionary<string, (Partial Partial, double Bonus)>(StringComparer.Ordinal);

        // One more start: the options in order, each cat and class once.
        var greedy = new List<(int Cat, int Class)>();
        foreach (var o in all.Where(_ => starts.Count > 0))
        {
            if (greedy.Count < starts[0].Picks.Count && greedy.All(g => g.Cat != o.Cat && g.Class != o.Class))
            {
                greedy.Add(o);
            }
        }

        var from = starts.Select(s => s.Picks).ToList();
        if (starts.Count > 0 && greedy.Count == starts[0].Picks.Count)
        {
            from.Add(greedy);
        }

        foreach (var start in from)
        {
            var at = Value(start);
            for (var step = 0; step < 50; step++)
            {
                var best = at;
                var picks = at.Partial.Picks;
                for (var m = 0; m < picks.Count; m++)
                {
                    foreach (var o in all)
                    {
                        if (picks.Where((p, i) => i != m).All(p => p.Cat != o.Cat && p.Class != o.Class))
                        {
                            Try([.. picks.Select((p, i) => i == m ? o : p)]);
                        }
                    }

                    for (var n = m + 1; n < picks.Count; n++)
                    {
                        Try([.. picks.Select((p, i) => i == m ? (p.Cat, picks[n].Class) : i == n ? (p.Cat, picks[m].Class) : p)]);
                    }
                }

                if (Sum(best) <= Sum(at) + 1e-9)
                {
                    break;
                }

                at = best;

                void Try(IReadOnlyList<(int Cat, int Class)> next)
                {
                    var v = Value(next);
                    if (Sum(v) > Sum(best) + 1e-9)
                    {
                        best = v;
                    }
                }
            }
        }

        return [.. known.Values.OrderByDescending(Sum).ThenBy(v => v.Partial.Key, StringComparer.Ordinal)];

        static double Sum((Partial Partial, double Bonus) v) => v.Partial.Score + v.Bonus;

        (Partial Partial, double Bonus) Value(IReadOnlyList<(int Cat, int Class)> picks)
        {
            var p = new Partial(picks.Sum(x => score[x.Cat][x.Class].Total), [.. picks.OrderBy(x => x.Cat)]);
            return known.TryGetValue(p.Key, out var v) ? v
                : known[p.Key] = (p, teamBonus([.. p.Picks.Select(x => (cats[x.Cat], classes[x.Class]))]));
        }
    }

    /// <summary>How many cats can go and what keeps others home, and what is missing for a full team.</summary>
    public static string Summary(TeamResult result, TeamOptions options)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(options);
        var can = result.Candidates.Count + result.LeftHome;
        var size = options.Size;
        var text = string.Create(CultureInfo.InvariantCulture, $"{can} cat{(can == 1 ? "" : "s")} can take a class now (collarless, in the house, not retired, not a kitten)");
        text += result.LeftHome > 0 ? string.Create(CultureInfo.InvariantCulture, $", {result.LeftHome} left home as breeders") : "";
        text += result.Kittens > 0
            ? string.Create(CultureInfo.InvariantCulture, $"; {result.Kittens} kitten{(result.Kittens == 1 ? " is" : "s are")} too young to go (at most {KittenMaxAgeDays} day old).")
            : ".";
        if (options.Classes.Count == 0)
        {
            text += " Tick the classes you have unlocked.";
        }
        else if (result.Teams.Count > 0 && result.Teams[0].Members.Count is var has && has < size)
        {
            text += string.Create(CultureInfo.InvariantCulture, $" A team of {size} needs {size} cats and {size} classes; this one has {has}.");
        }

        return text;
    }

    /// <summary>
    /// A cat's ability bonus for a class: <see cref="TeamAbilityWeights.Active"/> for each active ability of that class
    /// (an upgraded "+" ability without its own class takes its base ability's), <see cref="TeamAbilityWeights.Passive"/>
    /// for each passive of that class (disorders excluded), and <see cref="TeamAbilityWeights.Role"/> for each active
    /// ability of another class whose effect suits the class's role (<see cref="HouseDefence.ClassRole"/>). Unknown ids add nothing.
    /// </summary>
    public static ClassAbilityFit AbilityFit(CatOverview cat, ClassInfo cls, IGameCatalog catalog, TeamAbilityWeights weights)
    {
        ArgumentNullException.ThrowIfNull(cat);
        ArgumentNullException.ThrowIfNull(cls);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(weights);
        if (!weights.WeighAbilities)
        {
            return ClassAbilityFit.None;
        }

        var bonus = 0.0;
        var parts = new List<string>();
        var own = new List<string>();
        var classRole = HouseDefence.ClassRole(cls.Id);
        foreach (var id in cat.ActiveAbilities)
        {
            if (catalog.Ability(id) is not { } a)
            {
                continue;
            }

            if (Same(AbilityClass(a, catalog), cls.Id))
            {
                bonus += weights.Active;
                own.Add(a.Name);
                Add($"{a.Name} ({cls.Name})", weights.Active);
            }
            else if ((HouseDefence.AbilityRole(a) & classRole) is var role && role != TeamRole.None)
            {
                bonus += weights.Role;
                Add($"{a.Name} suits {HouseDefence.RoleNames(role)}", weights.Role);
            }
        }

        foreach (var slot in cat.Passives)
        {
            if (catalog.Passive(slot.Id) is { IsDisorder: false } p && Same(p.Class, cls.Id))
            {
                bonus += weights.Passive;
                own.Add(p.Name);
                Add($"{p.Name} ({cls.Name} passive)", weights.Passive);
            }
        }

        return new ClassAbilityFit(bonus, parts, own);

        void Add(string what, double each)
        {
            if (each != 0)
            {
                parts.Add(string.Create(CultureInfo.InvariantCulture, $"{what} {each:+0.##;-0.##}"));
            }
        }
    }

    /// <summary>The class an ability belongs to: its own <c>class</c>, else that of the ability it upgrades.</summary>
    private static string? AbilityClass(AbilityInfo a, IGameCatalog catalog)
    {
        var at = a;
        for (var hops = 0; at is not null && hops < 8; hops++)
        {
            if (at.Class is { Length: > 0 } c)
            {
                return c;
            }

            at = at.VariantOf is { } v ? catalog.Ability(v) : null;
        }

        return null;
    }

    private static bool Same(string? a, string b) => a is not null && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>Other real classes the cat has abilities of, with their names, e.g. "Cleric: Rally".</summary>
    private static IReadOnlyList<string> OtherClassAbilities(CatOverview cat, ClassInfo chosen, IGameCatalog catalog, TeamAbilityWeights weights) =>
        !weights.WeighAbilities
            ? []
            : [.. catalog.Classes
                .Where(c => !ClassAdvisor.IsCollarless(c.Id) && !Same(c.Id, chosen.Id))
                .Select(c => (c.Name, Fit: AbilityFit(cat, c, catalog, weights with { Role = 0 })))
                .Where(x => x.Fit.Own.Count > 0)
                .Select(x => $"{x.Name}: {string.Join(", ", x.Fit.Own)}")];

    private static TeamMember Member(CatOverview cat, ClassInfo cls, ClassProfile profile, Fit fit, IReadOnlyList<Fit> ranking, TeamOptions options,
        IReadOnlyList<string> otherClasses)
    {
        var me = fit.Candidate;
        var rank = ranking.Count(c => c.Total > fit.Total + 1e-9) + 1;
        var better = ranking.Where(c => c.Total > fit.Total + 1e-9).Select(c => c.Candidate.Cat.Name).ToList();
        var notes = new List<PairReason>();
        var main = string.Join(" and ", profile.Weights.Where(w => w.Value > 0).OrderByDescending(w => w.Value).Take(2)
            .Select(w => string.Create(CultureInfo.InvariantCulture, $"{ClassProfile.Abbreviation(w.Key)} {me.Stats[w.Key].Effective}")));
        if (fit.Abilities.Own.Count > 0)
        {
            main += $", and its own {cls.Name} abilities ({string.Join(", ", fit.Abilities.Own)})";
        }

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

        if (fit.Abilities.Parts.Count > 0)
        {
            notes.Add(new PairReason(ReasonKind.Good, "Abilities fit",
                string.Create(CultureInfo.InvariantCulture,
                    $"{string.Join("; ", fit.Abilities.Parts)}. A class is offered more of its own abilities after fights, so these build on what the cat has (estimated weight)."), 0.8));
        }

        var against = options.AgainstLabel == "route" ? "On this route" : "Health";
        foreach (var h in fit.Against.Helps)
        {
            notes.Add(new PairReason(ReasonKind.Good, against, h + ".", 0.85));
        }

        foreach (var h in fit.Against.Hurts)
        {
            notes.Add(new PairReason(ReasonKind.Bad, against, h + ".", 0.7));
        }

        if (otherClasses.Count > 0)
        {
            notes.Add(new PairReason(ReasonKind.Mixed, "Other class abilities",
                $"Also has abilities of another class ({string.Join("; ", otherClasses)}). The team as a whole scores higher with it as {cls.Name}, or that class is taken or not ticked.", 0.45));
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

        return new TeamMember(cat, cls, profile, me, rank, ranking.Count, notes, better, fit.Abilities) { Against = fit.Against, AgainstLabel = options.AgainstLabel };
    }

    private static string Join(List<string> names) => names.Count switch
    {
        0 => "",
        1 => names[0],
        <= 3 => string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1],
        _ => string.Create(CultureInfo.InvariantCulture, $"{names[0]}, {names[1]} and {names.Count - 2} more"),
    };

    /// <summary>One cat's score for one class: stats and abilities.</summary>
    private sealed record Fit(ClassCandidate Candidate, ClassAbilityFit Abilities, BossFit Against)
    {
        public double Total => Candidate.Score + Abilities.Bonus + Against.Points;
    }

    private sealed record Partial(double Score, IReadOnlyList<(int Cat, int Class)> Picks)
    {
        public string Key { get; } = string.Join(",", Picks.Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.Cat}:{p.Class}")));
    }
}
