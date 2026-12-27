using System.Globalization;
using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CatManager.Core.Models;
using CatManager.Core.Save;

namespace CatManager.Analytics;

/// <summary>
/// The adventure map: the chapters from the game data and which of them the save has unlocked (BREEDING_FORMULAS.md §26).
/// An area is unlocked when the save's <c>properties</c> table holds its flag (data/chapter_id_enum.gon <c>map_areas</c>,
/// "which save file flag needs to be checked for showing this area on the map": <c>departed_first_real_adventure</c> for
/// the Alley, <c>mapflag_&lt;Area&gt;Unlocked</c> for the others) with a value other than 0. TESTED on one campaign:
/// day 27 holds the flags of the Sewers, the Junkyard, the Caves and the Boneyard and none of acts 2 and 3.
/// </summary>
public sealed record RouteMap(IReadOnlyList<ChapterInfo> Chapters, IReadOnlySet<string> Unlocked)
{
    public static RouteMap Empty { get; } = new([], new HashSet<string>());

    /// <summary>
    /// The gated bosses and minibosses (<see cref="EncounterGate"/>) the save has unlocked (files/unlocks, list 4); null when
    /// the save does not say, and then every gated fight is counted as possible.
    /// </summary>
    public IReadOnlySet<string>? UnlockedFights { get; init; }

    /// <summary>How far each unlock has come (the save's sfunlockcounter_&lt;unlock id&gt;), for unlocks that need repeats.</summary>
    public IReadOnlyDictionary<string, int> UnlockProgress { get; init; } = new Dictionary<string, int>();

    /// <summary>Whether a fight can be met: not gated, or its unlock has fired (or the save does not say).</summary>
    public bool IsAvailable(EncounterInfo fight) => fight?.Gate is null || UnlockedFights is null || UnlockedFights.Contains(fight.Id);

    /// <summary>Reads the unlocked areas from a save (never written).</summary>
    public static RouteMap Read(IGameCatalog catalog, SaveSnapshot? snapshot)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        var unlocked = new HashSet<string>(StringComparer.Ordinal);
        foreach (var c in catalog.Chapters)
        {
            if (snapshot is not null && c.UnlockFlag is { } flag && IsSet(snapshot, flag))
            {
                unlocked.Add(c.Id);
            }
        }

        var progress = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var gate in catalog.Chapters.SelectMany(c => c.Encounters).Select(e => e.Gate).OfType<EncounterGate>())
        {
            if (snapshot?.Properties.TryGetValue("sfunlockcounter_" + gate.UnlockId, out var p) == true && p.IntValue is { } n)
            {
                progress[gate.UnlockId] = (int)n;
            }
        }

        return new RouteMap(catalog.Chapters, unlocked)
        {
            UnlockedFights = snapshot?.Unlocks is { } u ? new HashSet<string>(u.Bosses, StringComparer.Ordinal) : null,
            UnlockProgress = progress,
        };
    }

    /// <summary>A flag in the save's properties is set: present and not 0 (or a non-empty text).</summary>
    public static bool IsSet(SaveSnapshot snapshot, string flag)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return snapshot.Properties.TryGetValue(flag, out var p)
            && (p.IntValue is { } i ? i != 0 : p.RealValue is { } r ? r != 0 : !string.IsNullOrEmpty(p.TextValue));
    }

    public ChapterInfo? Find(string? id) => Chapters.FirstOrDefault(c => c.Id == id);

    public bool IsUnlocked(string id) => Unlocked.Contains(id);

    /// <summary>The acts in the game data, in order.</summary>
    public IReadOnlyList<int> Acts => [.. Chapters.Select(c => c.Act).Distinct().Order()];

    public IEnumerable<ChapterInfo> InAct(int act) => Chapters.Where(c => c.Act == act);

    /// <summary>Where an adventure into an act begins: its chapter 1.</summary>
    public ChapterInfo? Start(int act) => InAct(act).OrderBy(c => c.Chapter).FirstOrDefault();

    /// <summary>The chapters that lead into this one.</summary>
    public IEnumerable<ChapterInfo> Before(string id) => Chapters.Where(c => c.Next.Contains(id, StringComparer.Ordinal));

    /// <summary>
    /// Every route from the act's first chapter to <paramref name="id"/> along the map's exits, each a list of chapter
    /// ids; only routes whose every chapter is unlocked when <paramref name="unlockedOnly"/>.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<string>> RoutesTo(string id, bool unlockedOnly = true)
    {
        if (Find(id) is not { } target || Start(target.Act) is not { } start)
        {
            return [];
        }

        var found = new List<IReadOnlyList<string>>();
        var path = new List<string>();
        Walk(start.Id);
        return found;

        void Walk(string at)
        {
            if ((unlockedOnly && !IsUnlocked(at)) || path.Contains(at, StringComparer.Ordinal) || path.Count > 16)
            {
                return;
            }

            path.Add(at);
            if (at == id)
            {
                found.Add([.. path]);
            }
            else
            {
                foreach (var n in Find(at)?.Next ?? [])
                {
                    Walk(n);
                }
            }

            path.RemoveAt(path.Count - 1);
        }
    }

    /// <summary>
    /// The route that ends at a clicked chapter: of the unlocked routes to it, the one sharing the most chapters with
    /// <paramref name="current"/> (so clicking the act's last chapter keeps the branch already chosen), else the first.
    /// Null when the chapter cannot be reached through unlocked chapters.
    /// </summary>
    public IReadOnlyList<string>? RouteTo(string id, IReadOnlyList<string>? current = null)
    {
        var routes = RoutesTo(id);
        return routes.Count == 0 ? null
            : routes.OrderByDescending(r => current?.Count(r.Contains) ?? 0).First();
    }

    /// <summary>
    /// The route to suggest first: in the highest act whose first chapter is unlocked, follow unlocked exits (the first
    /// one listed) as far as they go. Empty when nothing is unlocked.
    /// </summary>
    public IReadOnlyList<string> DefaultRoute()
    {
        foreach (var act in Acts.Reverse())
        {
            if (Start(act) is not { } start || !IsUnlocked(start.Id))
            {
                continue;
            }

            var route = new List<string> { start.Id };
            for (var at = start; at is not null;)
            {
                at = at.Next.Select(Find).FirstOrDefault(n => n is not null && IsUnlocked(n.Id) && !route.Contains(n.Id));
                if (at is not null)
                {
                    route.Add(at.Id);
                }
            }

            return route;
        }

        return [];
    }
}

/// <summary>A fight the route may bring and how likely it is.</summary>
/// <param name="Chance">
/// The chance of meeting it on this route. A chapter ends with one boss from its pool and has one miniboss node
/// (data/maps/standard_nodes.gon) filled from its miniboss pool. The pools are the map file's bosses and minibosses
/// minus the gated ones the save has not unlocked (VERIFIED: game data and save; the wiki's area pages list the same
/// pools and conditions). Within a pool each fight is taken as equally likely: ESTIMATED, as the data gives no weights
/// and the wiki only says the pick is random.
/// </param>
public sealed record RouteEncounter(ChapterInfo Chapter, EncounterInfo Encounter, double Chance)
{
    public IReadOnlyList<string> Portraits { get; init; } = [];

    /// <summary>False while the fight is gated and the save has not unlocked it: it cannot be met yet (chance 0).</summary>
    public bool Available { get; init; } = true;

    /// <summary>For a gated fight: the save's count towards its unlock (see <see cref="EncounterGate.Repeat"/>).</summary>
    public int Progress { get; init; }
}

/// <summary>What a route asks of a team (BREEDING_FORMULAS.md §26).</summary>
/// <param name="Route">The chapter ids, in order.</param>
/// <param name="Counters">What helps or hurts against the route's enemies, as a boss profile (scored by <see cref="HouseBosses.Fit"/>).</param>
/// <param name="StatEmphasis">Extra weight per fight stat above the average (5); empty for none.</param>
/// <param name="RoleNeeds">How much each team role is worth on this route (1 for every role, more when the route calls for it).</param>
/// <param name="Threats">What the route's enemies do, one line each, for the user.</param>
public sealed record RouteProfile(IReadOnlyList<string> Route, IReadOnlyList<RouteEncounter> Encounters, HouseBossProfile Counters,
    IReadOnlyDictionary<StatKind, double> StatEmphasis, IReadOnlyDictionary<TeamRole, double> RoleNeeds, IReadOnlyList<PairReason> Threats)
{
    /// <summary>The highest total boss health on the route (the sum over its chapters of the strongest boss each).</summary>
    public int BossHealth { get; init; }
}

/// <summary>Cats outside the suggested team that suit one class on this route.</summary>
/// <param name="Need">Why this class matters on the route (or an empty string when it does nothing special).</param>
/// <param name="Cats">The best cats for it outside the team, with their scores, best first.</param>
public sealed record RouteRoleOption(ClassInfo Class, double Relevance, string Need, bool InTeam, IReadOnlyList<RouteCatOption> Cats);

/// <param name="Score">Class score + abilities + route points + what the cat alone would answer in the fights.</param>
public sealed record RouteCatOption(CatOverview Cat, double Score, BossFit Route)
{
    /// <summary>What it brings to the route's fights (<see cref="FightPlan.Brings"/>).</summary>
    public IReadOnlyList<string> Brings { get; init; } = [];
}

/// <param name="Team">The suggested team: the best by class scores, route points and what the team answers in every fight.</param>
/// <param name="Covered">Roles the team covers (class and abilities), for display.</param>
/// <param name="FightPoints">What the team's answers in the fights add (<see cref="FightPlan.Points"/>).</param>
/// <param name="Others">Every unlocked class with the best cats outside the team, the classes that matter most first.</param>
public sealed record PathGuideResult(RouteProfile Profile, TeamResult Planner, TeamSuggestion? Team, TeamRole Covered, double FightPoints,
    IReadOnlyList<RouteRoleOption> Others)
{
    /// <summary>How the team is prepared for each fight that can be met, and who answers what.</summary>
    public IReadOnlyList<FightReadiness> Readiness { get; init; } = [];

    /// <summary>Cats that can hurt the team with electricity, for a route through the Sewers (<see cref="AdventureHazards"/>); null without.</summary>
    public PairReason? Electric { get; init; }

    /// <summary>The best pair to breed, named when the team is weak (<see cref="BreedingAdvisor"/>).</summary>
    public BreedPair? BreedFirst { get; init; }
}

/// <summary>
/// Path Guide: the four cats to take on a chosen route, from what the route's bosses and minibosses are (game data) and
/// what helps against them (BREEDING_FORMULAS.md §26). The enemies, their passives and the statuses their abilities apply
/// are read as the game data states them (VERIFIED against the files); turning them into counters, stat weights and role
/// needs, and the weights themselves, is this app's ESTIMATE. Items, events and the common enemies are not weighed.
/// </summary>
public static class PathGuide
{
    /// <summary>Statuses an enemy ability can put on a cat that a cleanse or a healer deals with.</summary>
    public static readonly IReadOnlySet<string> HarmfulStatuses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Poison", "Burn", "Bleed", "Blind", "Bruise", "Charmed", "Confusion", "Freeze", "Slow", "Sleep", "Stun", "Tangled",
        "Tarred", "Webbed", "Immobile", "GenericDebuff", "SpecificInjury", "Leech",
    };

    /// <summary>Passives that make more enemies appear during the fight.</summary>
    private static readonly string[] SpawnPassives = ["SpawnThingOnDamage", "Divide4OnDeath", "SpawnOnDeath", "MotherTumorSpawnInCapture"];

    /// <summary>Counter totals are kept within this range, so one route cannot outweigh the cats' stats.</summary>
    public const double CounterCap = 2.5;

    /// <summary>The chance of meeting each fight on a route (see <see cref="RouteEncounter.Chance"/>).</summary>
    public static IReadOnlyList<RouteEncounter> Encounters(RouteMap map, IReadOnlyList<string> route)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(route);
        var list = new List<RouteEncounter>();
        foreach (var c in route.Select(map.Find).OfType<ChapterInfo>())
        {
            foreach (var pool in new[] { c.Bosses.ToList(), c.Minibosses.ToList() })
            {
                var open = pool.Count(map.IsAvailable);
                list.AddRange(pool.Select(e => new RouteEncounter(c, e, map.IsAvailable(e) && open > 0 ? 1.0 / open : 0)
                {
                    Available = map.IsAvailable(e),
                    Progress = e.Gate is { } g ? map.UnlockProgress.GetValueOrDefault(g.UnlockId) : 0,
                }));
            }
        }

        return list;
    }

    /// <summary>
    /// What the route asks of a team. Per enemy (weighted by the chance of the fight; the fight's other enemies count half):
    /// <list type="bullet">
    /// <item>Undead (passive) → Holy damage helps (+1.5).</item>
    /// <item>ElementImmune / TileElementDamageImmunity X → abilities of element X hurt (−1.5); ElementWeakness X → they help (+1.5).</item>
    /// <item>StatusImmunity X, StunImmunity, CCImmunity, DebuffImmunity → abilities that apply those do nothing (−1).</item>
    /// <item>Its abilities apply a harmful status (<see cref="HarmfulStatuses"/>) → Cleanse helps (+0.6 per status) and a healer is worth more;
    /// Burn → Water helps (+0.5).</item>
    /// <item>Brace n (takes n less damage per hit) → STR and INT count more; Thorns → ranged attacks help (+0.5).</item>
    /// <item>Large or Trample → a front line is worth more; spawns more enemies → ranged damage is worth more and SPD counts more.</item>
    /// </list>
    /// </summary>
    public static RouteProfile Profile(RouteMap map, IReadOnlyList<string> route, IGameCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(route);
        ArgumentNullException.ThrowIfNull(catalog);
        var encounters = Encounters(map, route)
            .Select(e => e with { Portraits = [.. e.Encounter.Enemies.Take(2).Select(id => catalog.Enemy(id)?.Portrait).OfType<string>()] })
            .ToList();
        var counters = new Dictionary<(CounterKind, string), (double Points, List<string> Who, string Why)>();
        var stats = new Dictionary<StatKind, double>();
        var roles = new Dictionary<TeamRole, double> { [TeamRole.FrontLine] = 1, [TeamRole.Healer] = 1, [TeamRole.Ranged] = 1 };
        var threats = new Dictionary<string, (double Weight, List<string> Who, ReasonKind Kind)>(StringComparer.Ordinal);

        foreach (var e in encounters.Where(e => e.Chance > 0))
        {
            for (var i = 0; i < e.Encounter.Enemies.Count; i++)
            {
                if (catalog.Enemy(e.Encounter.Enemies[i]) is not { } enemy)
                {
                    continue;
                }

                var w = e.Chance * (i == 0 ? 1 : 0.5);
                var who = $"{enemy.Name} ({e.Chapter.Name})";
                Read(enemy, w, who);
            }
        }

        // What the wiki says does nothing against a fight.
        foreach (var e in encounters.Where(e => e.Chance > 0))
        {
            foreach (var s in WikiNeeds.Useless(e.Chapter.Id, e.Encounter.Id))
            {
                var knock = s == "Knockback";
                Counter(knock ? CounterKind.Knockback : CounterKind.Effect, knock ? "" : s, -0.5 * e.Chance, $"{e.Encounter.Name} ({e.Chapter.Name})", $"immune to {(knock ? "knockback" : Status(s))}");
            }
        }

        var counterList = counters
            .Select(kv => (kv.Key, Points: Math.Clamp(kv.Value.Points, -CounterCap, CounterCap), kv.Value.Who, kv.Value.Why))
            .Where(c => Math.Abs(c.Points) >= 0.2)
            .OrderByDescending(c => Math.Abs(c.Points))
            .Select(c => new BossCounter(c.Key.Item1, c.Key.Item2, Math.Round(c.Points, 2), $"{c.Why}: {Names(c.Who)}"))
            .ToList();
        foreach (var k in roles.Keys.ToList())
        {
            roles[k] = Math.Min(3, roles[k]);
        }

        var profile = new HouseBossProfile("route", "this route", 0, "", "", "game data (data/maps, data/characters, levels)",
            new Dictionary<StatKind, double>(), counterList, new Dictionary<TeamRole, double>());
        var bossHealth = route.Select(map.Find).OfType<ChapterInfo>()
            .Sum(c => c.Bosses.Where(map.IsAvailable).Select(b => b.Enemies.Sum(id => catalog.Enemy(id)?.Health ?? 0)).DefaultIfEmpty(0).Max());
        var threatList = threats
            .OrderByDescending(t => t.Value.Weight)
            .Select(t => new PairReason(t.Value.Kind, t.Key, $"{t.Key}: {Names(t.Value.Who)}.", Math.Min(1, t.Value.Weight)))
            .ToList();
        return new RouteProfile([.. route], encounters, profile, stats.ToDictionary(kv => kv.Key, kv => Math.Min(0.3, kv.Value)), roles, threatList)
        {
            BossHealth = bossHealth,
        };

        void Read(EnemyInfo enemy, double w, string who)
        {
            if (enemy.HasPassive("Undead"))
            {
                Counter(CounterKind.Element, "Holy", 1.5 * w, who, "Holy damage hurts the Undead");
                Threat("Undead", w, who, ReasonKind.Mixed);
            }

            foreach (var key in new[] { "ElementImmune", "TileElementDamageImmunity" })
            {
                if (enemy.PassiveValue(key) is { Length: > 0 } el && el != "Creep")
                {
                    Counter(CounterKind.Element, el, -1.5 * w, who, $"immune to {el}");
                    Threat($"Immune to {el}", w, who, ReasonKind.Bad);
                }
            }

            if (enemy.PassiveValue("ElementWeakness") is { Length: > 0 } weak)
            {
                Counter(CounterKind.Element, weak, 1.5 * w, who, $"weak to {weak}");
                Threat($"Weak to {weak}", w, who, ReasonKind.Good);
            }

            if (enemy.PassiveValue("StatusImmunity") is { Length: > 0 } st)
            {
                Counter(CounterKind.Effect, st, -1 * w, who, $"immune to {st}");
            }

            if (enemy.HasPassive("StunImmunity") || enemy.HasPassive("CCImmunity"))
            {
                Counter(CounterKind.Effect, "Stun", -1 * w, who, "immune to stuns");
                Threat("Cannot be stunned", w, who, ReasonKind.Bad);
            }

            if (enemy.HasPassive("CCImmunity"))
            {
                Counter(CounterKind.Effect, "Freeze", -1 * w, who, "immune to crowd control");
                Counter(CounterKind.Effect, "Immobile", -1 * w, who, "immune to crowd control");
            }

            if (enemy.HasPassive("DebuffImmunity"))
            {
                Counter(CounterKind.Function, nameof(AbilityFunction.Debuff), -1 * w, who, "immune to debuffs");
            }

            if (int.TryParse(enemy.PassiveValue("Brace"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var brace) && brace > 0)
            {
                Stat(StatKind.Strength, 0.02 * brace * w);
                Stat(StatKind.Intelligence, 0.02 * brace * w);
                Threat("Brace: takes less damage from every hit, so fewer and harder hits work best", w, $"{who}, Brace {brace}", ReasonKind.Mixed);
            }

            if (enemy.HasPassive("Thorns"))
            {
                Counter(CounterKind.Function, nameof(AbilityFunction.RangedDamage), 0.5 * w, who, "Thorns hurt cats that hit it up close");
            }

            if (enemy.Large || enemy.HasPassive("Trample"))
            {
                roles[TeamRole.FrontLine] += 0.5 * w;
                Threat("Large and tramples through the line: a front line takes the hits", w, who, ReasonKind.Mixed);
            }

            var spawns = SpawnPassives.Any(enemy.HasPassive);
            foreach (var a in enemy.Abilities.Select(catalog.Ability).OfType<AbilityInfo>())
            {
                spawns |= a.Functions.HasFlag(AbilityFunction.Spawn) || a.Id.Contains("Spawn", StringComparison.OrdinalIgnoreCase)
                    || a.Effects.Contains("PopAndSpawn");
                foreach (var s in a.Effects.Where(HarmfulStatuses.Contains))
                {
                    Counter(CounterKind.Effect, "Cleanse", 0.6 * w, who, "removes the statuses they inflict");
                    roles[TeamRole.Healer] += 0.4 * w;
                    Threat($"Inflicts {Status(s)}", w, who, ReasonKind.Bad);
                    if (s == "Burn")
                    {
                        Counter(CounterKind.Element, "Water", 0.5 * w, who, "water puts out Burn");
                    }
                }
            }

            if (spawns)
            {
                roles[TeamRole.Ranged] += 0.4 * w;
                Stat(StatKind.Speed, 0.03 * w);
                Threat("Brings more enemies into the fight", w, who, ReasonKind.Mixed);
            }
        }

        void Counter(CounterKind kind, string value, double points, string who, string why)
        {
            var key = (kind, value);
            var (p, list, _) = counters.TryGetValue(key, out var v) ? v : (0, [], why);
            if (!list.Contains(who))
            {
                list.Add(who);
            }

            counters[key] = (p + points, list, v.Why ?? why);
        }

        void Stat(StatKind k, double add) => stats[k] = stats.GetValueOrDefault(k) + add;

        void Threat(string what, double w, string who, ReasonKind kind)
        {
            var (p, list, _) = threats.TryGetValue(what, out var v) ? v : (0, [], kind);
            if (!list.Contains(who))
            {
                list.Add(who);
            }

            threats[what] = (p + w, list, kind);
        }
    }

    /// <summary>"Charmed" → "Charm", "GenericDebuff" → "debuffs", others as the game names them.</summary>
    internal static string Status(string s) => s switch
    {
        "GenericDebuff" => "debuffs",
        "SpecificInjury" => "injuries",
        "Charmed" => "Charm",
        _ => s,
    };

    private static string Names(List<string> who) => who.Count <= 3 ? string.Join(", ", who) : string.Join(", ", who.Take(3)) + string.Create(CultureInfo.InvariantCulture, $" and {who.Count - 3} more");

    /// <summary>Health per point of CON. DOCUMENTED: the wiki's Stats page (last edited 11 Dec 2026), max health = CON × 4.</summary>
    public const int HealthPerCon = 4;

    /// <summary>The CON (24 health) below which a cat loses points for being frail, and what each missing point costs. ESTIMATED.</summary>
    public const int SafeCon = 6;

    public const double FrailPenalty = 0.7;

    /// <summary>Points per passive that makes the cat harder to kill, at most two. ESTIMATED.</summary>
    public const double ToughBonus = 0.5;

    /// <summary>
    /// A cat's own points in a class on this route, before what it answers in each fight (<see cref="FightPlan"/>): minus the
    /// abilities the route's enemies are immune to (<see cref="HouseBosses.Fit"/>), plus each stat emphasis × (the stat it fights
    /// with − 5), and how much it can take: −<see cref="FrailPenalty"/> per CON below <see cref="SafeCon"/>, +0.2 per CON above it (at
    /// most 4), +<see cref="ToughBonus"/> per passive that gives health, shields, dodging or regeneration (at most two).
    /// </summary>
    public static BossFit Fit(CatOverview cat, ClassInfo cls, RouteProfile profile, IGameCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(cat);
        ArgumentNullException.ThrowIfNull(cls);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(catalog);
        var fit = HouseBosses.Fit(cat, cls, profile.Counters with { Counters = [.. profile.Counters.Counters.Where(c => c.Points < 0)] }, catalog);
        var points = fit.Points;
        var parts = fit.Parts.ToList();
        var helps = fit.Helps.ToList();
        var hurts = fit.Hurts.ToList();
        foreach (var (k, e) in profile.StatEmphasis.Where(x => x.Value > 0.005))
        {
            var v = HouseDefence.FightStat(cat, k, cls);
            var p = e * (v - 5);
            if (Math.Abs(p) >= 0.01)
            {
                points += p;
                parts.Add(string.Create(CultureInfo.InvariantCulture, $"{ClassProfile.Abbreviation(k)} {v} {p:+0.##;-0.##}"));
            }
        }

        var con = HouseDefence.FightStat(cat, StatKind.Constitution, cls);
        var take = con < SafeCon ? -FrailPenalty * (SafeCon - con) : 0.2 * Math.Min(4, con - SafeCon);
        if (take != 0)
        {
            points += take;
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"about {Math.Max(1, con * HealthPerCon)} health {take:+0.##;-0.##}"));
        }

        if (con < SafeCon - 1)
        {
            hurts.Add(string.Create(CultureInfo.InvariantCulture, $"Frail: CON {con} is about {Math.Max(1, con * HealthPerCon)} health, so keep it at the back"));
        }

        var tough = cat.Passives.Select(s => (Info: catalog.Passive(s.Id), s.Level)).Where(s => s.Info is not null && FightPlan.IsTough(s.Info, s.Level))
            .Select(s => s.Info!.Name).Distinct().Take(2).ToList();
        if (tough.Count > 0)
        {
            points += ToughBonus * tough.Count;
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{string.Join(", ", tough)} (toughness) {ToughBonus * tough.Count:+0.##}"));
            helps.Add($"{string.Join(" and ", tough)} {(tough.Count == 1 ? "makes" : "make")} it harder to kill");
        }

        return new BossFit(points, parts, helps, hurts);
    }

    /// <summary>
    /// The team for the route: the team with the highest Σ (class score + abilities + <see cref="Fit"/>) + what the team as a
    /// whole can answer in every fight (<see cref="FightPlan.Points"/>), searched from the planner's best teams. Then, per unlocked
    /// class, the best cats outside the team, by their own score plus what they alone would answer.
    /// </summary>
    public static PathGuideResult Suggest(ColonyModel colony, RouteProfile profile, TeamOptions options, int othersPerClass = 3)
    {
        ArgumentNullException.ThrowIfNull(colony);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(options);
        var catalog = colony.Catalog;
        var plan = new FightPlan(profile.Encounters, catalog, difficulty: options.Difficulty);
        var opts = options with
        {
            Alternatives = Math.Max(options.Alternatives, 8),
            Against = (cat, cls) => Fit(cat, cls, profile, catalog),
            TeamBonus = plan.Points,
        };
        var planner = TeamPlanner.Suggest(colony, opts);
        var team = planner.Teams.Count > 0 ? planner.Teams[0] : null;
        var readiness = team is null ? [] : plan.Readiness([.. team.Members.Select(m => (m.Cat, m.Class))]);
        if (team is not null)
        {
            // Say per member what it brings to which fight.
            team = team with
            {
                Members = [.. team.Members.Select(m => m with
                {
                    Notes = [.. plan.Brings(m.Cat, m.Class).Select(b => new PairReason(ReasonKind.Good, "Against the bosses", b + ".", 0.9)), .. m.Notes],
                })],
            };
        }

        var covered = team?.Members.Aggregate(TeamRole.None, (r, m) => r | HouseDefence.RolesOf(m.Cat, m.Class, catalog).Roles) ?? TeamRole.None;
        var inTeam = team?.Members.Select(m => m.Cat.Id).ToHashSet() ?? [];
        var usedClasses = team?.Members.Select(m => m.Class.Id).ToHashSet(StringComparer.OrdinalIgnoreCase) ?? [];
        var able = colony.Cats.Values.Where(TeamPlanner.CanGo).Where(c => options.LeaveHome?.Contains(c.Id) != true && !inTeam.Contains(c.Id)).ToList();
        var weights = options.Abilities ?? TeamAbilityWeights.Default;
        var others = new List<RouteRoleOption>();
        foreach (var cls in planner.Classes)
        {
            var classProfile = ClassProfile.FromGameData(cls);
            var cats = ClassAdvisor.RankCats(able, classProfile)
                .Select(c => (c, Route: Fit(c.Cat, cls, profile, catalog)))
                .Select(x => new RouteCatOption(x.c.Cat, x.c.Score + TeamPlanner.AbilityFit(x.c.Cat, cls, catalog, weights).Bonus + x.Route.Points, x.Route)
                {
                    Brings = plan.Brings(x.c.Cat, cls),
                })
                .OrderByDescending(o => o.Score + plan.Points([(o.Cat, cls)])).ThenBy(o => o.Cat.Id)
                .Take(othersPerClass)
                .ToList();
            var (relevance, need) = Relevance(cls, profile, catalog);
            others.Add(new RouteRoleOption(cls, relevance, need, usedClasses.Contains(cls.Id), cats));
        }

        others = [.. others.OrderBy(o => o.InTeam).ThenByDescending(o => o.Relevance).ThenByDescending(o => o.Cats.Count > 0 ? o.Cats[0].Score : 0)];
        return new PathGuideResult(profile, planner, team, covered, team?.Bonus ?? 0, others) { Readiness = readiness, Electric = AdventureHazards.Electric(team, profile.Route, catalog), BreedFirst = BreedingAdvisor.BestPair(colony) };
    }

    /// <summary>The warnings that need no route: a short team, no cats to choose between, weak cats and what to breed, frail cats.</summary>
    /// <param name="able">How many cats could go.</param>
    public static IReadOnlyList<PairReason> TeamWarnings(TeamSuggestion team, int able, TeamOptions options, int leftHome = 0, BreedPair? breedFirst = null)
    {
        ArgumentNullException.ThrowIfNull(team);
        ArgumentNullException.ThrowIfNull(options);
        var list = new List<PairReason>();
        if (team.Members.Count < options.Size)
        {
            list.Add(new PairReason(ReasonKind.Bad, "Short team", string.Create(CultureInfo.InvariantCulture,
                $"Only {team.Members.Count} of {options.Size}: {(leftHome > 0 ? string.Create(CultureInfo.InvariantCulture, $"{leftHome} stay{(leftHome == 1 ? "s" : "")} home as breeders and no others can go now") : "no more cats can go now")}. Waiting a day or more for kittens to grow up, or taking in strays, is safer than going short."), 1));
        }
        else if (able <= options.Size)
        {
            list.Add(new PairReason(ReasonKind.Bad, "No choice", string.Create(CultureInfo.InvariantCulture,
                $"Only {able} cats can go now, so all of them are in the team and the guide can only choose their classes, not better cats."), 0.9));
        }

        if (AdventureHazards.Harder(options.Difficulty) is { } harder)
        {
            list.Add(harder);
        }

        list.AddRange(BreedingAdvisor.Warnings(team, breedFirst));
        var frail = team.Members.Select(m => (m.Cat.Name, Con: HouseDefence.FightStat(m.Cat, StatKind.Constitution, m.Class))).Where(m => m.Con < SafeCon - 1).ToList();
        if (frail.Count > 0)
        {
            list.Add(new PairReason(frail.Count > 1 ? ReasonKind.Bad : ReasonKind.Mixed, "Frail cats",
                $"{string.Join(", ", frail.Select(f => string.Create(CultureInfo.InvariantCulture, $"{f.Name} (about {Math.Max(1, f.Con * HealthPerCon)} health)")))}: keep {(frail.Count == 1 ? "it" : "them")} behind the others.", 0.8));
        }

        return list;
    }

    /// <summary>
    /// What the player should know before sending the team: too few cats to choose from, a short team, frail cats, and the fights
    /// the team is least prepared for. Facts about the team and the save; how much they matter is ESTIMATED.
    /// </summary>
    public static IReadOnlyList<PairReason> Warnings(PathGuideResult result, TeamOptions options)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(options);
        var list = new List<PairReason>();
        if (result.Team is not { } team)
        {
            return list;
        }

        list.AddRange(TeamWarnings(team, result.Planner.Candidates.Count, options, result.Planner.LeftHome, result.BreedFirst));
        if (result.Electric is { } electric)
        {
            list.Add(electric);
        }

        foreach (var r in result.Readiness.Where(r => r.Share < 0.5).OrderByDescending(r => r.Fight.Encounter.Kind == EncounterKind.Boss).ThenBy(r => r.Share).Take(3))
        {
            var missing = r.Answers.Where(a => a.Coverage < 0.5).OrderByDescending(a => a.Need.Weight).Select(a => a.Need.Label).Take(3).ToList();
            list.Add(new PairReason(ReasonKind.Bad, "Weak point", $"{r.Fight.Encounter.Name} ({r.Fight.Chapter.Name}): the team lacks {string.Join("; ", missing)}. Take it if a cat is offered it on the way.", 0.7));
        }

        return list;
    }

    /// <summary>
    /// Why a class matters on the route: the roles it plays that the route calls for, and the route's class counters
    /// for it (e.g. the Butcher); its relevance is the sum. Empty text when nothing stands out.
    /// </summary>
    public static (double Relevance, string Need) Relevance(ClassInfo cls, RouteProfile profile, IGameCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(cls);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(catalog);
        var relevance = 0.0;
        var why = new List<string>();
        var has = new List<string>();
        var role = HouseDefence.ClassRole(cls.Id);
        foreach (var (r, need) in profile.RoleNeeds.Where(r => role.HasFlag(r.Key)))
        {
            relevance += need;
            if (need > 1.05)
            {
                why.Add(string.Create(CultureInfo.InvariantCulture, $"{HouseDefence.RoleName(r)} (route need {need:0.#} of 3)"));
            }
        }

        // Counters the class's own abilities can meet (abilities whose class is this one).
        foreach (var c in profile.Counters.Counters.Where(c => c.Points > 0 && c.Kind is CounterKind.Element or CounterKind.Effect))
        {
            if (ClassHas(cls, c, catalog))
            {
                relevance += c.Points;
                has.Add($"{c.Value} abilities ({c.Why.Split(':')[0]})");
            }
        }

        var text = new List<string>();
        if (why.Count > 0)
        {
            text.Add("Plays " + string.Join(" and ", why));
        }

        if (has.Count > 0)
        {
            text.Add("has " + string.Join(", ", has));
        }

        return (relevance, string.Join("; ", text));
    }

    /// <summary>True when some ability of the class (its <c>class</c> in the game data) has the counter's element or effect.</summary>
    private static bool ClassHas(ClassInfo cls, BossCounter c, IGameCatalog catalog) =>
        catalog.AllAbilities.Any(a => string.Equals(a.Class, cls.Id, StringComparison.OrdinalIgnoreCase)
            && (c.Kind == CounterKind.Element ? a.Elements.Contains(c.Value) : a.Effects.Contains(c.Value)));
}
