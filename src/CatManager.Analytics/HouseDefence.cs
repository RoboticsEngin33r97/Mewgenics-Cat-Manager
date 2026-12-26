using System.Globalization;
using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CatManager.Core.Models;

namespace CatManager.Analytics;

/// <summary>A job in a fight that a team wants someone to do (BREEDING_FORMULAS.md §24).</summary>
[Flags]
public enum TeamRole
{
    None = 0,
    /// <summary>Takes the hits up front: Tank, Fighter, Butcher, Monk, or a cat with a defence ability.</summary>
    FrontLine = 1 << 0,
    /// <summary>Keeps the team alive: Cleric (Medic), or a cat with a healing ability.</summary>
    Healer = 1 << 1,
    /// <summary>Hits from a distance: Hunter, Mage, Psychic, Monk, or a cat with a ranged or magic attack.</summary>
    Ranged = 1 << 2,
}

/// <summary>
/// How much each part counts in the House Boss suggestion, in stat points (one stat point = 1). The defaults are
/// ESTIMATED: the game does not publish how much an ability is worth against a stat point.
/// </summary>
/// <param name="WeighAbilities">False: stats only, no abilities and no class mix (the plain "strongest four").</param>
/// <param name="Active">Per active ability the cat knows.</param>
/// <param name="Upgraded">Extra per upgraded ("+") active ability.</param>
/// <param name="Passive">Per passive.</param>
/// <param name="PassiveLevel">Extra per passive level above 1 (passives upgrade at cat levels 7 and 9).</param>
/// <param name="Disorder">Taken off per disorder.</param>
/// <param name="Role">Added to the team once per role (<see cref="TeamRole"/>) at least one member covers.</param>
/// <param name="Damage">Added to the team when it does enough damage for the boss (<see cref="DamageEstimate"/>), less in proportion when it does not.</param>
public sealed record HouseDefenceWeights(bool WeighAbilities = true, double Active = 1.5, double Upgraded = 1.5, double Passive = 2,
    double PassiveLevel = 1, double Disorder = 2, double Role = 5, double Damage = 100)
{
    public static HouseDefenceWeights Default { get; } = new();
}

/// <summary>One retired cat ranked for a House Boss fight.</summary>
/// <param name="Rank">Place among all retired cats in the house by own score (stats + abilities), 1 = strongest.</param>
/// <param name="Stats">Fight stats per stat: current stats (inherited + levelling + injuries) plus mutation and collar changes.</param>
/// <param name="StatScore">Sum of the seven fight stats.</param>
/// <param name="AbilityScore">Points for abilities and passives, minus disorders (0 when abilities are not weighed).</param>
/// <param name="AbilityParts">How <paramref name="AbilityScore"/> is made up, one line per part.</param>
/// <param name="Roles">The team roles this cat can fill, and <paramref name="RoleReasons"/> why.</param>
/// <param name="Class">The cat's class from its collar; null when collarless or not in the game data.</param>
public sealed record HouseDefender(CatOverview Cat, int Rank, IReadOnlyDictionary<StatKind, int> Stats, int StatScore, double AbilityScore,
    IReadOnlyList<string> AbilityParts, TeamRole Roles, IReadOnlyList<string> RoleReasons, ClassInfo? Class, IReadOnlyList<PairReason> Notes)
{
    /// <summary>Points against the chosen boss (<see cref="HouseBosses.Fit"/>); <see cref="BossFit.None"/> without a boss.</summary>
    public BossFit Boss { get; init; } = BossFit.None;

    /// <summary>About how much damage it does per turn (<see cref="DamageEstimate"/>).</summary>
    public double Damage { get; init; }

    /// <summary>The cat's own score: stats plus abilities, plus its points against the chosen boss.</summary>
    public double Score => StatScore + AbilityScore + Boss.Points;

    /// <summary>The fight stats and the ability points, e.g. "STR 9, DEX 7, … = 45; abilities +8.5 → 53.5".</summary>
    public string Explain()
    {
        var stats = string.Join(", ", Enum.GetValues<StatKind>()
            .Select(k => string.Create(CultureInfo.InvariantCulture, $"{ClassProfile.Abbreviation(k)} {Stats[k]}"))) +
            string.Create(CultureInfo.InvariantCulture, $" = {StatScore}");
        if (AbilityParts.Count == 0 && Boss.Parts.Count == 0)
        {
            return stats;
        }

        if (AbilityParts.Count > 0)
        {
            stats += string.Create(CultureInfo.InvariantCulture, $"; abilities {AbilityScore:+0.#;-0.#;0} ({string.Join(", ", AbilityParts)})");
        }

        if (Boss.Parts.Count > 0)
        {
            stats += string.Create(CultureInfo.InvariantCulture, $"; against the boss {Boss.Points:+0.#;-0.#;0} ({string.Join(", ", Boss.Parts)})");
        }

        return stats + string.Create(CultureInfo.InvariantCulture, $" → {Score:0.#}");
    }
}

/// <param name="Defenders">The suggested team, strongest own score first (at most <see cref="HouseDefence.PartySize"/>).</param>
/// <param name="Reserves">The strongest retired cats outside the team, in case one of the team should stay home.</param>
/// <param name="Candidates">How many retired cats in the house can still defend it (Super Retired ones excluded).</param>
/// <param name="Covered">The roles the team covers; <paramref name="RoleBonus"/> is what they add to <paramref name="Score"/>.</param>
/// <param name="Score">The team's score: Σ own scores + role bonus + damage bonus.</param>
/// <param name="StrongestFourScore">Score the four highest own scores would get as a team, to show what the class mix changed.</param>
/// <param name="SuperRetired">Retired cats in the house that already fought a house boss (<see cref="HouseDefence.IsSuperRetired"/>) and cannot defend it again.</param>
public sealed record HouseDefenceResult(IReadOnlyList<HouseDefender> Defenders, IReadOnlyList<HouseDefender> Reserves, int Candidates,
    TeamRole Covered, double RoleBonus, double Score, double StrongestFourScore, int SuperRetired = 0)
{
    /// <summary>The team's damage per turn and the health it is measured against; <see cref="DamageBonus"/> is what it adds to the score.</summary>
    public double Damage => Defenders.Sum(d => d.Damage);

    public int BossHealth { get; init; }

    public double DamageBonus { get; init; }

    /// <summary>Roles nobody in the team covers.</summary>
    public TeamRole Missing => HouseDefence.AllRoles & ~Covered;
}

/// <summary>
/// Suggests the retired cats to send against a House Boss. On the day the boss arrives the game asks the player to pick a
/// group of cats from the house, retired cats included (wiki: House Boss, last edited 25 Nov 2026); the wiki's tips speak
/// of four retired cats, preferably high-level ones (DOCUMENTED). If the fight is lost every cat in it dies and their
/// items are destroyed.
/// <para>
/// Each cat's own score = its fight stats (<see cref="FightStat"/>) + points for its abilities (<see cref="HouseDefenceWeights"/>).
/// The team is the four cats with the highest Σ own score + a bonus for each role (<see cref="TeamRole"/>) someone covers:
/// and up to <see cref="HouseDefenceWeights.Damage"/> for the damage they do together against the boss's health (§27), so that two
/// healers do not take the place of cats that can win the fight. Roles matter too: a team of four strong hitters without a healer can lose to a slightly weaker team that has one. Roles come from the
/// wiki's class descriptions (Classes, last edited 18 Dec 2026) and from what each of the cat's abilities does in the game
/// data (<see cref="AbilityFunction"/>). The weights are ESTIMATED; items are not weighed.
/// </para>
/// </summary>
public static class HouseDefence
{
    /// <summary>Cats in a fight, per the wiki's tips (4 retired cats).</summary>
    public const int PartySize = 4;

    /// <summary>How many reserves are listed after the team.</summary>
    public const int ReserveCount = 4;

    /// <summary>The team is searched among at most this many cats (the best own scores and the best cats per role).</summary>
    public const int SearchPool = 28;

    public const TeamRole AllRoles = TeamRole.FrontLine | TeamRole.Healer | TeamRole.Ranged;

    // Class roles from the wiki's Classes page: Tank "absorbing damage", Fighter "big strong melee attacks", Butcher
    // "cleaving chunks of meat", Monk "ranged and melee stances", Cleric "keeping your team alive", Hunter "hitting things
    // from a distance", Mage "casting … spells", Psychic "manipulating things from afar".
    private static readonly Dictionary<string, TeamRole> ClassRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Tank"] = TeamRole.FrontLine,
        ["Fighter"] = TeamRole.FrontLine,
        ["Butcher"] = TeamRole.FrontLine,
        ["Monk"] = TeamRole.FrontLine | TeamRole.Ranged,
        ["Medic"] = TeamRole.Healer,
        ["Hunter"] = TeamRole.Ranged,
        ["Mage"] = TeamRole.Ranged,
        ["Psychic"] = TeamRole.Ranged,
    };

    /// <summary>The team roles a class plays, per the wiki's class descriptions; <see cref="TeamRole.None"/> for others.</summary>
    public static TeamRole ClassRole(string? classId) =>
        classId is not null && ClassRoles.TryGetValue(classId, out var r) ? r : TeamRole.None;

    /// <summary>The team roles an ability's effect points to (game data): defence → front line, heal → healer, ranged or magic attack → ranged damage.</summary>
    public static TeamRole AbilityRole(AbilityInfo ability)
    {
        ArgumentNullException.ThrowIfNull(ability);
        var r = TeamRole.None;
        r |= ability.Functions.HasFlag(AbilityFunction.Defense) ? TeamRole.FrontLine : TeamRole.None;
        r |= ability.Functions.HasFlag(AbilityFunction.Heal) && !ability.SelfOnly ? TeamRole.Healer : TeamRole.None;
        r |= ability.HitsFromAfar || ability.Functions.HasFlag(AbilityFunction.RangedDamage) ? TeamRole.Ranged : TeamRole.None;
        return r;
    }

    /// <summary>Living retired cats in the house that are not Super Retired: the cats this suggestion picks from.</summary>
    public static bool CanDefend(CatOverview cat) => IsRetiredAtHome(cat) && !IsSuperRetired(cat);

    /// <summary>
    /// Super Retired: the cat fought a house boss and won, and cannot defend the house again; it can still breed (Butch's
    /// dialogue after the first house boss, NPC_BUTCH_BUTCH_FIRST_HOUSE_BOSS_BEAT_4..7: DOCUMENTED). Read from the record's
    /// <c>house_boss_kills</c> list: TESTED on one campaign, where it was empty for every cat in each backup before the
    /// Guillotina fight (days 34 to 40) and held one entry (0) for exactly the four cats that won it on day 41.
    /// </summary>
    public static bool IsSuperRetired(CatOverview cat)
    {
        ArgumentNullException.ThrowIfNull(cat);
        return Retirement.Of(cat.Record) == RetirementStatus.SuperRetired;
    }

    private static bool IsRetiredAtHome(CatOverview cat)
    {
        ArgumentNullException.ThrowIfNull(cat);
        return cat.Whereabouts.Status == CatStatus.InHouse
            && cat.Record.Flags.HasFlag(CatStatusBits.Retired)
            && !cat.Record.Flags.HasFlag(CatStatusBits.Dead);
    }

    /// <summary>
    /// A stat as the cat would fight with it: its current value (inherited + levelling + injuries, as stored in the save),
    /// plus the stat change of every mutation it carries and of its collar (both from the game data; unknown ones add nothing).
    /// </summary>
    public static int FightStat(CatOverview cat, StatKind k, ClassInfo? cls)
    {
        ArgumentNullException.ThrowIfNull(cat);
        return cat.Record.Stats.Current[k]
            + cat.Mutations.Sum(m => m.Info?.StatModifiers.GetValueOrDefault(k) ?? 0)
            + (cls?.StatModifiers.GetValueOrDefault(k) ?? 0);
    }

    /// <summary>Human name of a role.</summary>
    public static string RoleName(TeamRole role) => role switch
    {
        TeamRole.FrontLine => "front line",
        TeamRole.Healer => "healer",
        TeamRole.Ranged => "ranged damage",
        _ => role.ToString(),
    };

    /// <summary>Names of every role in the set, in a fixed order, e.g. "front line, healer".</summary>
    public static string RoleNames(TeamRole roles) =>
        string.Join(", ", Enum.GetValues<TeamRole>().Where(r => r != TeamRole.None && roles.HasFlag(r)).Select(RoleName));

    /// <summary>
    /// The roles a cat can fill and why: from its class (wiki) and from what its abilities do (game data: a defence ability
    /// → front line, a healing ability → healer, a ranged or magic attack → ranged damage).
    /// </summary>
    public static (TeamRole Roles, IReadOnlyList<string> Reasons) RolesOf(CatOverview cat, ClassInfo? cls, IGameCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(cat);
        ArgumentNullException.ThrowIfNull(catalog);
        var roles = TeamRole.None;
        var reasons = new List<string>();
        if (cls is not null && ClassRoles.TryGetValue(cls.Id, out var byClass))
        {
            roles |= byClass;
            reasons.Add($"{cls.Name}: {RoleNames(byClass)}");
        }

        foreach (var id in cat.ActiveAbilities)
        {
            if (catalog.Ability(id) is not { } a)
            {
                continue;
            }

            var added = AbilityRole(a) & ~roles;
            if (added != TeamRole.None)
            {
                roles |= added;
                reasons.Add($"{a.Name}: {RoleNames(added)}");
            }
        }

        return (roles, reasons);
    }

    /// <summary>
    /// Points for a cat's abilities in stat units: each active ability, more when upgraded ("+"), each passive, more per
    /// passive level above 1, minus each disorder. Unknown ability ids still count as an ability.
    /// </summary>
    public static (double Score, IReadOnlyList<string> Parts) AbilityPoints(CatOverview cat, IGameCatalog catalog, HouseDefenceWeights w)
    {
        ArgumentNullException.ThrowIfNull(cat);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(w);
        if (!w.WeighAbilities)
        {
            return (0, []);
        }

        var parts = new List<string>();
        var actives = cat.ActiveAbilities.Count;
        var upgraded = cat.ActiveAbilities.Count(a => catalog.Ability(a)?.IsUpgraded == true);
        var passives = cat.Passives.Count;
        var passiveLevels = cat.Passives.Sum(p => Math.Max(0, p.Level - 1));
        var disorders = cat.Disorders.Count;
        var score = actives * w.Active + upgraded * w.Upgraded + passives * w.Passive + passiveLevels * w.PassiveLevel - disorders * w.Disorder;
        Add(actives, "active", w.Active);
        Add(upgraded, "upgraded", w.Upgraded);
        Add(passives, "passive", w.Passive);
        Add(passiveLevels, "passive level", w.PassiveLevel);
        Add(disorders, "disorder", -w.Disorder);
        return (score, parts);

        void Add(int n, string what, double each)
        {
            if (n > 0 && each != 0)
            {
                parts.Add(string.Create(CultureInfo.InvariantCulture, $"{n} {what}{(n == 1 ? "" : "s")} {n * each:+0.#;-0.#}"));
            }
        }
    }

    /// <summary>
    /// The best team of up to <see cref="PartySize"/> retired cats in the house (highest Σ own score + role bonus, searched
    /// over every combination of the <see cref="SearchPool"/> most promising cats) and the strongest others as reserves
    /// (BREEDING_FORMULAS.md §24). Ties: higher own score, then higher level, then lower id.
    /// </summary>
    /// <param name="breeders">Cats suggested to keep for breeding: a team member among them gets a warning, since a lost fight kills it.</param>
    /// <param name="boss">A specific boss (§25): each cat also gets its points against it (<see cref="HouseBosses.Fit"/>) and the role
    /// bonus uses the boss's role weights. Null: any boss.</param>
    public static HouseDefenceResult Suggest(ColonyModel colony, IReadOnlySet<CatId>? breeders = null, HouseDefenceWeights? weights = null,
        HouseBossProfile? boss = null)
    {
        ArgumentNullException.ThrowIfNull(colony);
        var w = weights ?? HouseDefenceWeights.Default;
        var superRetired = colony.Cats.Values.Count(c => IsRetiredAtHome(c) && IsSuperRetired(c));
        var cats = colony.Cats.Values.Where(CanDefend)
            .Select(c =>
            {
                var cls = ClassAdvisor.IsCollarless(c.Record.Collar)
                    ? null
                    : colony.Catalog.Classes.FirstOrDefault(x => string.Equals(x.Id, c.Record.Collar, StringComparison.OrdinalIgnoreCase));
                var stats = Enum.GetValues<StatKind>().ToDictionary(k => k, k => FightStat(c, k, cls));
                var (ability, parts) = AbilityPoints(c, colony.Catalog, w);
                var (roles, why) = w.WeighAbilities ? RolesOf(c, cls, colony.Catalog) : (TeamRole.None, []);
                var fit = boss is null ? BossFit.None : HouseBosses.Fit(c, cls, boss, colony.Catalog);
                var statScore = stats.Values.Sum();
                return (Cat: c, Class: cls, Stats: stats, StatScore: statScore, Ability: ability, Parts: parts, Roles: roles, Why: why, Boss: fit,
                    Own: statScore + ability + fit.Points, Damage: w.WeighAbilities ? DamageEstimate.PerTurn(c, cls, colony.Catalog) : 0);
            })
            .OrderByDescending(x => x.Own).ThenByDescending(x => x.Cat.Record.Level).ThenBy(x => x.Cat.Id)
            .ToList();
        if (cats.Count == 0)
        {
            return new HouseDefenceResult([], [], 0, TeamRole.None, 0, 0, 0, superRetired);
        }

        // Pool: the best own scores, plus the best few cats for each role and for damage so a needed specialist is never left out.
        var health = boss?.TotalHealth ?? HouseBosses.UsualHealth;
        double DamageBonus(double perTurn) => w.WeighAbilities ? w.Damage * DamageEstimate.Share(perTurn, health) : 0;
        var pool = cats.Take(SearchPool - 10).ToList();
        pool.AddRange(cats.Where(c => !pool.Contains(c)).OrderByDescending(c => c.Damage).Take(4).ToList());
        foreach (var role in new[] { TeamRole.FrontLine, TeamRole.Healer, TeamRole.Ranged })
        {
            pool.AddRange(cats.Where(c => c.Roles.HasFlag(role) && !pool.Contains(c)).Take(2));
        }

        var own = pool.Select(c => c.Own).ToArray();
        var size = Math.Min(PartySize, pool.Count);
        var best = Enumerable.Range(0, size).ToArray();
        var bestScore = double.NegativeInfinity;
        var pick = new int[size];
        Search(0, 0);

        var team = best.Select(i => pool[i]).ToList();
        var covered = team.Aggregate(TeamRole.None, (r, c) => r | c.Roles);
        var bonus = RoleBonus(covered, w, boss);
        var strongest = cats.Take(size).ToList();
        var strongestScore = strongest.Sum(c => c.Own) + RoleBonus(strongest.Aggregate(TeamRole.None, (r, c) => r | c.Roles), w, boss) + DamageBonus(strongest.Sum(c => c.Damage));

        var rankOf = cats.Select((c, i) => (c.Cat.Id, i + 1)).ToDictionary(x => x.Id, x => x.Item2);
        HouseDefender Make(int i, bool member)
        {
            var c = cats[i];
            return new HouseDefender(c.Cat, i + 1, c.Stats, c.StatScore, c.Ability, c.Parts, c.Roles, c.Why, c.Class,
                Notes(c.Cat, c.Class, c.Roles, c.Why, member, c.Damage, member ? team.Where(t => t.Cat.Id != c.Cat.Id).Aggregate(TeamRole.None, (r, t) => r | t.Roles) : TeamRole.None, breeders, w, c.Boss))
            {
                Boss = c.Boss,
                Damage = c.Damage,
            };
        }

        var inTeam = team.Select(t => t.Cat.Id).ToHashSet();
        var defenders = team.Select(t => Make(rankOf[t.Cat.Id] - 1, true)).OrderBy(d => d.Rank).ToList();
        var reserves = cats.Select((c, i) => (c, i)).Where(x => !inTeam.Contains(x.c.Cat.Id)).Take(ReserveCount).Select(x => Make(x.i, false)).ToList();
        return new HouseDefenceResult(defenders, reserves, cats.Count, covered, bonus, bestScore, strongestScore, superRetired)
        {
            BossHealth = health,
            DamageBonus = DamageBonus(team.Sum(t => t.Damage)),
        };

        // Every combination of `size` cats from the pool (pool ≤ 28: at most 20 475 teams of four).
        void Search(int start, int depth)
        {
            if (depth == size)
            {
                var roles = TeamRole.None;
                double sum = 0, damage = 0;
                foreach (var i in pick)
                {
                    roles |= pool[i].Roles;
                    sum += own[i];
                    damage += pool[i].Damage;
                }

                var score = sum + RoleBonus(roles, w, boss) + DamageBonus(damage);
                if (score > bestScore + 1e-9)
                {
                    bestScore = score;
                    Array.Copy(pick, best, size);
                }

                return;
            }

            for (var i = start; i <= pool.Count - (size - depth); i++)
            {
                pick[depth] = i;
                Search(i + 1, depth + 1);
            }
        }
    }

    /// <summary>Bonus for the roles the team covers: the boss's weight for a role, else <see cref="HouseDefenceWeights.Role"/>.</summary>
    private static double RoleBonus(TeamRole covered, HouseDefenceWeights w, HouseBossProfile? boss) =>
        w.WeighAbilities
            ? Enum.GetValues<TeamRole>().Where(r => r != TeamRole.None && covered.HasFlag(r)).Sum(r => boss?.RoleWeights.GetValueOrDefault(r, w.Role) ?? w.Role)
            : 0;

    private static List<PairReason> Notes(CatOverview cat, ClassInfo? cls, TeamRole roles, IReadOnlyList<string> why, bool member, double damage,
        TeamRole others, IReadOnlySet<CatId>? breeders, HouseDefenceWeights w, BossFit? boss = null)
    {
        var notes = new List<PairReason>
        {
            new(ReasonKind.Good, "Class and level", string.Create(CultureInfo.InvariantCulture,
                $"{cls?.Name ?? (ClassAdvisor.IsCollarless(cat.Record.Collar) ? "Collarless" : cat.Record.Collar)}, level {cat.Record.Level}."), 1),
        };
        if (w.WeighAbilities && roles != TeamRole.None)
        {
            var only = member ? roles & ~others : TeamRole.None;
            notes.Add(new PairReason(ReasonKind.Good, "Role",
                only != TeamRole.None
                    ? $"The team's only {RoleNames(only)} ({string.Join("; ", why)})."
                    : $"Can play {RoleNames(roles)} ({string.Join("; ", why)}).", only != TeamRole.None ? 0.9 : 0.5));
        }

        if (w.WeighAbilities && damage > 0)
        {
            notes.Add(new PairReason(damage >= 10 ? ReasonKind.Good : ReasonKind.Mixed, "Damage", string.Create(CultureInfo.InvariantCulture, $"About {damage:0.#} damage a turn (estimate)."), 0.8));
        }

        foreach (var h in boss?.Helps ?? [])
        {
            notes.Add(new PairReason(ReasonKind.Good, "Against this boss", h + ".", 0.85));
        }

        foreach (var h in boss?.Hurts ?? [])
        {
            notes.Add(new PairReason(ReasonKind.Bad, "Against this boss", h + ".", 0.7));
        }

        if (cat.Disorders.Count > 0)
        {
            notes.Add(new PairReason(ReasonKind.Bad, "Disorders",
                $"{cat.Disorders.Count} disorder{(cat.Disorders.Count == 1 ? "" : "s")}: {string.Join(", ", cat.Disorders.Select(d => d.Id))}.", 0.6));
        }

        if (cat.Record.Injuries.Total > 0)
        {
            notes.Add(new PairReason(ReasonKind.Bad, "Injured", string.Create(CultureInfo.InvariantCulture,
                $"{cat.Record.Injuries.Total} injur{(cat.Record.Injuries.Total == 1 ? "y" : "ies")}; the stats already include what they take away."), 0.4));
        }

        if (member && breeders?.Contains(cat.Id) == true)
        {
            notes.Add(new PairReason(ReasonKind.Mixed, "Good breeder",
                "Suggested to keep for breeding (Keep or Give Away). If the fight is lost every cat in it dies: breed it first, or send a reserve.", 0.5));
        }

        return notes;
    }
}
