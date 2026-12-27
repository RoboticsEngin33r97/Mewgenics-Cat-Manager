using CatManager.Core.GameData;

namespace CatManager.Analytics;

/// <summary>A share of the simulated expeditions as a range: the lowest and highest of the paces tried.</summary>
public sealed record ChanceRange(double Low, double High)
{
    public double Middle => (Low + High) / 2;
}

/// <summary>One area of the route.</summary>
/// <param name="Reached">Chance that the team gets through this area and every one before it.</param>
/// <param name="Here">Chance to get through this area for a team that starts it.</param>
public sealed record AreaForecast(ChapterInfo Chapter, ChanceRange Reached, ChanceRange Here);

/// <summary>Where simulated expeditions end.</summary>
/// <param name="Share">Of all simulated expeditions, the share that ended in this fight.</param>
/// <param name="LostWhenMet">Of the times the fight was met, the share lost.</param>
public sealed record DangerousFight(string Name, string Area, double Share, double LostWhenMet);

/// <summary>What the simulation makes of a team on a route (BREEDING_FORMULAS.md §30). An ESTIMATE, never a promise.</summary>
public sealed record ExpeditionForecast(ChanceRange Success, IReadOnlyList<AreaForecast> Areas, IReadOnlyList<DangerousFight> Dangers, int Runs)
{
    /// <summary>
    /// Three sets of the numbers the game data does not give, the hopeful, the likely and the careful one; the range shown is
    /// what they span.
    /// </summary>
    public static readonly IReadOnlyList<SimPace> Paces = [new(1.2, 0.3, 0.55, 0.7), new(1.2, 0.3, 0.7, 0.7), new(1.1, 0.4, 0.85, 0.7)];

    /// <summary>Common battles before and after an area's miniboss. TESTED on one campaign's log: two and one in every area without the hard path.</summary>
    public const int BattlesBefore = 2, BattlesAfter = 1;

    /// <summary>
    /// Plays the route <paramref name="runs"/> times per pace: in each area two common battles, a miniboss, a common battle and the
    /// boss, each drawn from what the area can bring (<see cref="ChapterInfo.Battles"/>, <see cref="PathGuide.Encounters"/>).
    /// Null when the levels are not there or the team is empty. The dice start the same each time, so the same question gets the same answer.
    /// </summary>
    public static ExpeditionForecast? Of(IReadOnlyList<SimCat> team, IReadOnlyList<RouteEncounter> encounters, IReadOnlyList<ChapterInfo> route, IGameCatalog catalog,
        DifficultyInfo? difficulty = null, int runs = 1000, IReadOnlyList<SimPace>? paces = null, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(team);
        ArgumentNullException.ThrowIfNull(encounters);
        ArgumentNullException.ThrowIfNull(route);
        ArgumentNullException.ThrowIfNull(catalog);
        if (team.Count == 0 || route.Count == 0 || runs <= 0)
        {
            return null;
        }

        var areas = route.Select(c => Area.Of(c, encounters, catalog, difficulty)).ToList();
        if (areas.Any(a => a.Battles.Count == 0 || a.Bosses.Count == 0))
        {
            return null;
        }

        paces ??= Paces;
        var through = new int[paces.Count, areas.Count];
        var met = new Dictionary<(int Area, string Name), (int Met, int Lost)>();
        for (var p = 0; p < paces.Count; p++)
        {
            var dice = new Random(17);
            for (var run = 0; run < runs; run++)
            {
                cancel.ThrowIfCancellationRequested();
                var cats = team.Select(c => new ExpeditionSim.Fighter(c)).ToArray();
                for (var a = 0; a < areas.Count; a++)
                {
                    if (!Play(areas[a], a, cats, paces[p], dice))
                    {
                        break;
                    }

                    through[p, a]++;
                }
            }
        }

        var list = new List<AreaForecast>();
        for (var a = 0; a < areas.Count; a++)
        {
            var reached = Enumerable.Range(0, paces.Count).Select(p => through[p, a] / (double)runs).ToList();
            var here = Enumerable.Range(0, paces.Count).Select(p => (Started: a == 0 ? runs : through[p, a - 1], Through: through[p, a]))
                .Where(x => x.Started > 0).Select(x => x.Through / (double)x.Started).DefaultIfEmpty(0).ToList();
            list.Add(new AreaForecast(areas[a].Chapter, new ChanceRange(reached.Min(), reached.Max()), new ChanceRange(here.Min(), here.Max())));
        }

        var dangers = met.Where(m => m.Value.Lost > 0).OrderByDescending(m => m.Value.Lost)
            .Select(m => new DangerousFight(m.Key.Name, areas[m.Key.Area].Chapter.Name, m.Value.Lost / (double)(runs * paces.Count), m.Value.Lost / (double)m.Value.Met)).ToList();
        return new ExpeditionForecast(list[^1].Reached, list, dangers, runs * paces.Count);

        bool Play(Area area, int index, ExpeditionSim.Fighter[] cats, SimPace pace, Random dice)
        {
            for (var i = 0; i < BattlesBefore; i++)
            {
                if (!Fight(Common, area.Battles[dice.Next(area.Battles.Count)], 0))
                {
                    return false;
                }
            }

            if (area.Minibosses.Count > 0 && !Boss(area.Minibosses[dice.Next(area.Minibosses.Count)]))
            {
                return false;
            }

            for (var i = 0; i < BattlesAfter; i++)
            {
                if (!Fight(Common, area.Battles[dice.Next(area.Battles.Count)], 0))
                {
                    return false;
                }
            }

            return Boss(area.Bosses[dice.Next(area.Bosses.Count)]);

            bool Boss((string Name, SimEnemy[] Enemies) f) => Fight(f.Name, f.Enemies, difficulty?.BossEliteTraits ?? 0);

            bool Fight(string name, SimEnemy[] enemies, int elite)
            {
                var result = ExpeditionSim.Battle(cats, enemies, pace, dice, elite, area.Chapter.Chapter);
                var (m, l) = met.GetValueOrDefault((index, name));
                met[(index, name)] = (m + 1, l + (result.Won ? 0 : 1));
                if (result.Won)
                {
                    ExpeditionSim.AfterBattle(cats, result, dice);
                }

                return result.Won;
            }
        }
    }

    /// <summary>What <see cref="DangerousFight.Name"/> says for a battle that is no boss or miniboss.</summary>
    public const string Common = "the common battles";

    private sealed record Area(ChapterInfo Chapter, IReadOnlyList<SimEnemy[]> Battles, IReadOnlyList<(string Name, SimEnemy[] Enemies)> Minibosses, IReadOnlyList<(string Name, SimEnemy[] Enemies)> Bosses)
    {
        public static Area Of(ChapterInfo chapter, IReadOnlyList<RouteEncounter> encounters, IGameCatalog catalog, DifficultyInfo? difficulty)
        {
            var known = new Dictionary<string, SimEnemy?>(StringComparer.Ordinal);
            SimEnemy? Common(string id) => known.TryGetValue(id, out var e) ? e : known[id] = SimEnemy.Of(catalog.Enemy(id), catalog);
            return new Area(chapter, [.. chapter.Battles.Select(b => b.Select(Common).OfType<SimEnemy>().ToArray()).Where(b => b.Length > 0)], Fights(EncounterKind.Miniboss), Fights(EncounterKind.Boss));

            List<(string, SimEnemy[])> Fights(EncounterKind kind) =>
                [.. encounters.Where(e => e.Chapter.Id == chapter.Id && e.Encounter.Kind == kind && e.Chance > 0)
                    .Select(e => (e.Encounter.Name, Enemies: Main(e.Encounter.Enemies.Select(catalog.Enemy).OfType<EnemyInfo>().ToList())
                        .Select(x => SimEnemy.Of(x, catalog, difficulty?.BossHealth ?? 1, boss: true)).OfType<SimEnemy>().ToArray()))
                    .Where(e => e.Enemies.Length > 0)];
        }

        /// <summary>The enemies that count as the boss, as in <see cref="DamageEstimate.Health"/>: its levels also list what it may bring along.</summary>
        private static IEnumerable<EnemyInfo> Main(List<EnemyInfo> all)
        {
            var most = all.Select(e => e.Health ?? 0).DefaultIfEmpty(0).Max();
            return all.Where(e => 2 * (e.Health ?? 0) >= most);
        }
    }
}
