using System.Globalization;
using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CatManager.Core.Models;

namespace CatManager.Analytics;

/// <summary>A team for the next adventure when no route is chosen.</summary>
/// <param name="Answers">What helps in most fights and who in the team has it, the most useful first.</param>
/// <param name="Warnings">What to know before sending it: a short team, no choice, weak cats and what to breed, frail cats.</param>
public sealed record AdventureTeam(TeamSuggestion Team, IReadOnlyList<PairReason> Answers, IReadOnlyList<PairReason> Warnings);

/// <param name="Fights">Bosses and minibosses that can be met in the unlocked areas; 0 when the abilities are not weighed or nothing is unlocked.</param>
/// <param name="Areas">Unlocked areas those fights are in.</param>
public sealed record AdventureResult(TeamResult Planner, IReadOnlyList<AdventureTeam> Teams, int Fights, int Areas);

/// <summary>
/// The Adventure Team (BREEDING_FORMULAS.md §23a): the class search of <see cref="TeamPlanner"/>, with each cat's health and what
/// the team as a whole can answer in the bosses and minibosses of every area the save has unlocked. No route is known, so no
/// single fight counts extra and immunities of single enemies are left to <see cref="PathGuide"/>. Used by the desktop and the phone.
/// </summary>
public static class AdventureGuide
{
    private static readonly RouteProfile NoRoute = new([], [],
        new HouseBossProfile("adventure", "adventures", 0, "", "", "", new Dictionary<StatKind, double>(), [], new Dictionary<TeamRole, double>()),
        new Dictionary<StatKind, double>(), new Dictionary<TeamRole, double>(), []);

    /// <summary>The teams, best first. With abilities not weighed (<see cref="TeamAbilityWeights.WeighAbilities"/>) it is the class scores from stats alone.</summary>
    public static AdventureResult Suggest(ColonyModel colony, TeamOptions options) =>
        Suggest(colony, options, RouteMap.Read((colony ?? throw new ArgumentNullException(nameof(colony))).Catalog, colony.Snapshot));

    public static AdventureResult Suggest(ColonyModel colony, TeamOptions options, RouteMap map)
    {
        ArgumentNullException.ThrowIfNull(colony);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(map);
        var pair = BreedingAdvisor.BestPair(colony);
        if (options.Abilities is { WeighAbilities: false })
        {
            var stats = TeamPlanner.Suggest(colony, options);
            return new AdventureResult(stats, [.. stats.Teams.Select(t => new AdventureTeam(t, [], PathGuide.TeamWarnings(t, stats.Candidates.Count, options, stats.LeftHome, pair)))], 0, 0);
        }

        var catalog = colony.Catalog;
        var open = map.Chapters.Where(c => map.IsUnlocked(c.Id)).Select(c => c.Id).ToList();
        var plan = new FightPlan(PathGuide.Encounters(map, open), catalog, weakestWeight: 0, options.Difficulty);
        var planner = TeamPlanner.Suggest(colony, options with
        {
            Against = (cat, cls) => PathGuide.Fit(cat, cls, NoRoute, catalog),
            AgainstLabel = "health",
            TeamBonus = plan.Points,
        });
        var teams = planner.Teams.Select(t => new AdventureTeam(
            t with
            {
                Members = [.. t.Members.Select(m => m with
                {
                    Notes = [.. plan.Brings(m.Cat, m.Class).Select(b => new PairReason(ReasonKind.Good, "Against the bosses", b + ".", 0.9)), .. m.Notes],
                })],
            },
            plan.General([.. t.Members.Select(m => (m.Cat, m.Class))]),
            [.. PathGuide.TeamWarnings(t, planner.Candidates.Count, options, planner.LeftHome, pair), .. new[] { AdventureHazards.Electric(t, open, catalog) }.OfType<PairReason>()])).ToList();
        return new AdventureResult(planner, teams, plan.FightCount, open.Count);
    }

    /// <summary>The line above the teams: who can go, and what the teams are measured against.</summary>
    public static string Summary(AdventureResult result, TeamOptions options)
    {
        ArgumentNullException.ThrowIfNull(result);
        var text = TeamPlanner.Summary(result.Planner, options);
        return result.Teams.Count == 0 || result.Fights == 0 ? text
            : text + string.Create(CultureInfo.InvariantCulture, $" The teams are measured against the {result.Fights} bosses and minibosses you can meet in your {result.Areas} unlocked areas. Know where you are going? Path Guide fits the team to the route.");
    }

    /// <summary>One team's score and what it is made of.</summary>
    public static string Explain(TeamSuggestion team)
    {
        ArgumentNullException.ThrowIfNull(team);
        return team.Bonus > 0
            ? string.Create(CultureInfo.InvariantCulture, $"Score {team.Score + team.Bonus:0.00}: the cats in their classes {team.Score:0.00}, plus {team.Bonus:0.00} of {FightPlan.ReadinessWeight:0} for what they can answer in fights. An estimate, not a chance of winning.")
            : string.Create(CultureInfo.InvariantCulture, $"Class score {team.Score:0.00} in all, {team.Mean:0.00} per cat. An estimate.");
    }
}
