using System.Globalization;
using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CatManager.Core.Models;

namespace CatManager.Analytics;

/// <summary>One thing that helps in a fight. Any of <paramref name="Tools"/> answers it.</summary>
/// <param name="Label">What to bring, for the user, e.g. "Stun, sleep or Freeze".</param>
/// <param name="Tools">
/// Statuses and elements by the game's names (Stun, Bleed, Holy, …), ability ids (Reap), or this app's own words for what an
/// ability does: Ranged, Area, Heal, FrontLine, Knockback, Summon.
/// </param>
/// <param name="FromWiki">True: the fight's wiki page says so (DOCUMENTED). False: read from the enemy's data (what helps against it is ESTIMATED).</param>
public sealed record FightNeed(string Label, IReadOnlyList<string> Tools, double Weight, bool FromWiki);

/// <summary>Who in the team answers a need.</summary>
/// <param name="Coverage">0..1: 1 when a cat has it already, less when it is only a chance that a class is offered it.</param>
/// <param name="By">"Uguette: Cleanse", or the class that may be offered it; empty when nobody.</param>
public sealed record NeedAnswer(FightNeed Need, double Coverage, string By)
{
    /// <summary>What to tell the user instead of who has it, for an answer the whole team gives together (damage); null for the others.</summary>
    public string? Detail { get; init; }

    /// <summary>A cat in the team has the answer now.</summary>
    public bool Sure => Coverage >= 0.999;

    /// <summary>For the user: green when a cat has it, amber when a class may be offered it, red when nobody can.</summary>
    public PairReason Describe(string label) =>
        Detail is not null ? new PairReason(Sure ? ReasonKind.Good : Coverage >= 0.6 ? ReasonKind.Mixed : ReasonKind.Bad, Need.Label, $"{label}. {Detail}.", Coverage) :
        Sure ? new PairReason(ReasonKind.Good, Need.Label, $"{label}. {By}.", 1)
        : Coverage >= 0.1 ? new PairReason(ReasonKind.Mixed, Need.Label, string.Create(CultureInfo.InvariantCulture, $"{label}. No cat has it yet; {By} (about {100 * Coverage:0} %)."), 0.5)
        : new PairReason(ReasonKind.Bad, Need.Label, $"{label}. Nobody in the team.", 0);
}

/// <summary>How well a team is prepared for one fight. Not a chance of winning.</summary>
public sealed record FightReadiness(RouteEncounter Fight, double Share, IReadOnlyList<NeedAnswer> Answers);

/// <summary>
/// Path Guide's fight-by-fight view (BREEDING_FORMULAS.md §26a). Every boss and miniboss the route can bring asks for some
/// things: from the enemy's data (statuses it inflicts, weakness, size, summons, health) and from its wiki page
/// (<see cref="WikiNeeds"/>). A team is worth as much as it can answer in all of these fights, the worst prepared one counted
/// extra, because one lost boss ends the adventure. The enemies' traits and the cats' abilities are read from the game data;
/// the needs, the weights and the chance of being offered a class ability are ESTIMATED.
/// </summary>
public sealed class FightPlan
{
    /// <summary>Points for a team that answers everything in every fight, in class-score points.</summary>
    public const double ReadinessWeight = 12;

    /// <summary>Extra points for a team whose worst prepared fight is fully answered.</summary>
    public const double WeakestWeight = 6;

    /// <summary>A boss counts more than a miniboss: it always comes, at the end of its area.</summary>
    public const double BossWeight = 1.5;

    /// <summary>
    /// Class abilities a cat is offered on level-ups before it meets a boss, besides the one it gets with the collar. ESTIMATED;
    /// on one campaign cats at level 2 and 3 had one or two.
    /// </summary>
    public const int LevelUpDraws = 1;

    /// <summary>Having enough damage, against 1 for something the wiki names: without it the other answers only make the loss slower. ESTIMATED.</summary>
    public const double DamageWeight = 2;

    /// <summary>What each extra turn a round adds to a fight's weight (at most three count): the team has less time and takes more hits. ESTIMATED.</summary>
    public const double ExtraTurnWeight = 0.15;

    /// <summary>A fight's weight for the turns its main enemy takes: 1 for one a round, up to 1.45.</summary>
    public static double TurnWeight(int extraTurns) => 1 + (ExtraTurnWeight * Math.Clamp(extraTurns, 0, 3));

    private static readonly HashSet<string> OwnBoosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "StrengthUp", "DexterityUp", "ConstitutionUp", "IntelligenceUp", "SpeedUp", "CharismaUp", "LuckUp", "AllStatsUp",
    };

    private static readonly string[] ToughKeys = ["Shield", "Brace", "DodgeChance", "HealthGain", "AddMaxHealth", "DivineShield", "NonStackingDivineShield"];

    private static readonly string[] SpawnPassives = ["SpawnThingOnDamage", "Divide4OnDeath", "SpawnOnDeath", "MotherTumorSpawnInCapture"];

    private readonly IGameCatalog _catalog;
    private readonly List<(RouteEncounter Fight, double Weight, List<FightNeed> Needs)> _fights = [];
    private readonly List<(int Health, int ExtraTurns, int Brace, bool BraceComesOff)> _bodies = [];
    private readonly Dictionary<(CatId, string), double[]> _damage = [];
    private readonly Dictionary<(CatId, string), double[]> _coverage = [];
    private readonly Dictionary<string, List<List<HashSet<string>>>> _classTools = new(StringComparer.OrdinalIgnoreCase);
    private readonly int _needs;

    private readonly double _weakestWeight;

    /// <param name="weakestWeight">Points for the worst prepared fight; 0 when the fights are not one route (<see cref="AdventureGuide"/>).</param>
    /// <param name="difficulty">What the bosses' health is multiplied by; null for Normal.</param>
    public FightPlan(IEnumerable<RouteEncounter> encounters, IGameCatalog catalog, double weakestWeight = WeakestWeight, DifficultyInfo? difficulty = null)
    {
        _weakestWeight = weakestWeight;
        ArgumentNullException.ThrowIfNull(encounters);
        ArgumentNullException.ThrowIfNull(catalog);
        _catalog = catalog;
        foreach (var e in encounters.Where(e => e.Chance > 0))
        {
            var needs = NeedsOf(e, catalog);
            if (needs.Count > 0)
            {
                var enemies = e.Encounter.Enemies.Select(catalog.Enemy).OfType<EnemyInfo>().ToList();
                var extra = enemies.OrderByDescending(x => x.Health ?? 0).Select(x => x.ExtraTurns).FirstOrDefault();
                _fights.Add((e, e.Chance * (e.Encounter.Kind == EncounterKind.Boss ? BossWeight : 1) * TurnWeight(extra), needs));
                var brace = enemies.OrderByDescending(x => x.Health ?? 0).Select(x => x.PassiveValue("Brace")).FirstOrDefault();
                _bodies.Add(((int)Math.Round(DamageEstimate.Health(enemies) * (difficulty?.BossHealth ?? 1)), extra, int.TryParse(brace, CultureInfo.InvariantCulture, out var b) ? b : 0,
                    WikiNeeds.BraceComesOff(e.Chapter.Id, e.Encounter.Id)));
                _needs += needs.Count;
            }
        }
    }

    /// <summary>Fights that can be met and that something helps in.</summary>
    public int FightCount => _fights.Count;

    /// <summary>What helps in a fight: from the enemies' data, then from the wiki. A wiki need that repeats a data need replaces it.</summary>
    public static List<FightNeed> NeedsOf(RouteEncounter fight, IGameCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(fight);
        ArgumentNullException.ThrowIfNull(catalog);
        var enemies = fight.Encounter.Enemies.Select(catalog.Enemy).OfType<EnemyInfo>().ToList();
        var needs = new List<FightNeed>();
        var statuses = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var spawns = false;
        foreach (var e in enemies)
        {
            spawns |= SpawnPassives.Any(e.HasPassive);
            foreach (var a in e.Abilities.Select(catalog.Ability).OfType<AbilityInfo>())
            {
                statuses.UnionWith(a.Effects.Where(PathGuide.HarmfulStatuses.Contains));
                spawns |= a.Functions.HasFlag(AbilityFunction.Spawn) || a.Id.Contains("Spawn", StringComparison.OrdinalIgnoreCase) || a.Effects.Contains("PopAndSpawn");
            }
        }

        if (enemies.Any(e => e.HasPassive("Undead")))
        {
            needs.Add(new("Holy damage (it is Undead)", ["Holy"], 1, false));
        }

        foreach (var w in enemies.Select(e => e.PassiveValue("ElementWeakness")).OfType<string>().Where(w => w.Length > 0).Distinct())
        {
            needs.Add(new($"{w} (its weakness)", [w], 1, false));
        }

        if (statuses.Count > 0)
        {
            // A cat immune to one of them answers it too, but only that one: Cleanse is the full answer.
            needs.Add(new($"Cleanse, against {string.Join(", ", statuses.Select(PathGuide.Status).Take(4))}", ["Cleanse"], Math.Min(1, 0.4 + (0.2 * statuses.Count)), false));
        }

        if (enemies.Any(e => e.Large || e.HasPassive("Trample")))
        {
            needs.Add(new("A front line for its trample", ["FrontLine"], 0.7, false));
        }

        if (spawns)
        {
            needs.Add(new("Area or ranged damage for what it summons", ["Area", "Ranged"], 0.6, false));
        }

        if (enemies.Any(e => e.HasPassive("Thorns")))
        {
            needs.Add(new("Ranged damage (it has Thorns)", ["Ranged"], 0.5, false));
        }

        if (enemies.Count > 0)
        {
            needs.Add(new("Healing for a long fight", ["Heal"], fight.Encounter.Kind == EncounterKind.Boss ? 0.8 : 0.5, false));
        }

        foreach (var (label, tools) in WikiNeeds.For(fight.Chapter.Id, fight.Encounter.Id))
        {
            needs.RemoveAll(n => !n.FromWiki && n.Tools.SequenceEqual(tools, StringComparer.OrdinalIgnoreCase));
            needs.Add(new(label, tools, 1, true));
        }

        return needs;
    }

    /// <summary>The tools an active ability gives (see <see cref="FightNeed.Tools"/>).</summary>
    public static IEnumerable<string> ToolsOf(AbilityInfo a)
    {
        ArgumentNullException.ThrowIfNull(a);
        yield return a.VariantOf ?? a.Id;
        // A holy heal (Booster) hurts nobody.
        var onlyHeals = a.Functions.HasFlag(AbilityFunction.Heal) && !a.Functions.HasFlag(AbilityFunction.Damage);
        foreach (var e in a.Elements.Where(e => !(onlyHeals && string.Equals(e, "Holy", StringComparison.OrdinalIgnoreCase))))
        {
            yield return e;
        }

        // A status counts against the enemy only when the ability reaches others and does not boost its target (Enrage).
        var forOwnSide = a.SelfOnly || a.Effects.Any(OwnBoosts.Contains);
        foreach (var e in a.Effects.Where(e => !(forOwnSide && (PathGuide.HarmfulStatuses.Contains(e) || e is "Petrify" or "Fear")) && !(a.SelfOnly && e is "Cleanse")))
        {
            yield return e;
        }

        if (a.HitsFromAfar || a.Functions.HasFlag(AbilityFunction.RangedDamage))
        {
            yield return "Ranged";
        }

        if (a.HitsArea)
        {
            yield return "Area";
        }

        // A heal the cat can only give itself (Soothing Glow) does not make it the team's healer.
        if (a.Functions.HasFlag(AbilityFunction.Heal) && !a.SelfOnly)
        {
            yield return "Heal";
        }

        if (a.Functions.HasFlag(AbilityFunction.Defense) || a.Effects.Contains("Shield") || a.Effects.Contains("Brace"))
        {
            yield return "FrontLine";
        }

        if (a.Knockback)
        {
            yield return "Knockback";
        }

        if (a.Functions.HasFlag(AbilityFunction.Spawn) || a.Effects.Contains("Reanimate"))
        {
            yield return "Summon";
        }
    }

    /// <summary>The tools a passive gives at its level: statuses it puts on enemies, healing and toughness.</summary>
    public static IEnumerable<string> ToolsOf(PassiveInfo p, int level)
    {
        ArgumentNullException.ThrowIfNull(p);
        var t = p.Traits(level);
        yield return p.Id;
        foreach (var s in t.Inflicts)
        {
            yield return s;
        }

        if (t.Keys.Contains("AutoReanimate") || t.Keys.Contains("SpawnOnBattleStart"))
        {
            yield return "Summon";
        }

        if (t.Keys.Contains("ShareHealthRegen"))
        {
            yield return "Heal";
        }

        if (t.Keys.Contains("Shield") || t.Keys.Contains("Brace"))
        {
            yield return "FrontLine";
        }
    }

    /// <summary>True when a passive makes the cat harder to kill (health, shields, dodging, regeneration).</summary>
    public static bool IsTough(PassiveInfo p, int level)
    {
        ArgumentNullException.ThrowIfNull(p);
        var t = p.Traits(level);
        return ToughKeys.Any(t.Keys.Contains) || t.Keys.Contains("HealthRegenUp");
    }

    /// <summary>What the cat has now that answers a need: ability or passive names, or its class for a role; empty when nothing.</summary>
    private static List<string> Has(CatKit kit, FightNeed need) =>
        [.. kit.Tools.Where(t => need.Tools.Any(t.Tools.Contains)).Select(t => t.Name).Distinct().Take(2)];

    private sealed record CatKit(List<(string Name, HashSet<string> Tools)> Tools);

    private readonly Dictionary<(CatId, string), CatKit> _kits = [];

    private CatKit Kit(CatOverview cat, ClassInfo cls)
    {
        if (_kits.TryGetValue((cat.Id, cls.Id), out var kit))
        {
            return kit;
        }

        var tools = new List<(string, HashSet<string>)>();
        foreach (var a in cat.ActiveAbilities.Select(_catalog.Ability).OfType<AbilityInfo>())
        {
            tools.Add((a.Name, new HashSet<string>(ToolsOf(a), StringComparer.OrdinalIgnoreCase)));
        }

        foreach (var slot in cat.Passives.Concat(cat.Disorders))
        {
            if (_catalog.Passive(slot.Id) is { } p)
            {
                tools.Add((p.Name, new HashSet<string>(ToolsOf(p, slot.Level), StringComparer.OrdinalIgnoreCase)));
            }
        }

        // The class itself: its basic attack, and a front-line class stands in front.
        var basic = new HashSet<string>(cls.ExtraAttacks.Concat(cls.AttackPool.Count == 1 ? cls.AttackPool : []).SelectMany(BasicTools), StringComparer.OrdinalIgnoreCase);
        if (basic.Count > 0)
        {
            tools.Add(($"{cls.Name} basic attack", basic));
        }

        var role = HouseDefence.ClassRole(cls.Id);
        var own = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (role.HasFlag(TeamRole.FrontLine))
        {
            own.Add("FrontLine");
        }

        if (role.HasFlag(TeamRole.Ranged) && !basic.Contains("Ranged"))
        {
            own.Add("Ranged");
        }

        if (own.Count > 0)
        {
            tools.Add(($"{cls.Name} class", own));
        }

        return _kits[(cat.Id, cls.Id)] = new CatKit(tools);
    }

    /// <summary>
    /// The chance that a cat of this class gets an answer before the boss: 1 − Π(1 − share) over what it draws, where share is the
    /// part of the list that answers the need: one ability of the class's starter list and one of its passives with the collar
    /// (TESTED: all 84 cats with such a class on one campaign), and <see cref="LevelUpDraws"/> of its other abilities. ESTIMATED:
    /// that all in a list are as likely; on a level-up the player chooses among several, so the real chance is likely higher.
    /// </summary>
    public double ClassChance(ClassInfo cls, FightNeed need)
    {
        ArgumentNullException.ThrowIfNull(cls);
        ArgumentNullException.ThrowIfNull(need);
        if (!_classTools.TryGetValue(cls.Id, out var pool))
        {
            _classTools[cls.Id] = pool = Draws(cls);
        }

        return 1 - pool.Aggregate(1.0, (left, list) => left * (1 - ((double)list.Count(t => need.Tools.Any(t.Contains)) / list.Count)));
    }

    /// <summary>What a basic attack does. A weak heal (the Druid's song, 1 health) does not make a healer; the Cleric's attack heals fully.</summary>
    private IEnumerable<string> BasicTools(string id) =>
        _catalog.Ability(id) is not { } a ? []
        : a.Effects.Contains("ContextualHeal") ? ToolsOf(a).Append("Heal") : ToolsOf(a).Where(t => t != "Heal");

    /// <summary>The lists a cat of the class draws one thing from each, as what each thing answers.</summary>
    private List<List<HashSet<string>>> Draws(ClassInfo cls)
    {
        var all = Abilities(cls.AbilityPool);
        if (all.Count == 0)
        {
            all = [.. _catalog.AllAbilities
                .Where(a => a.VariantOf is null && string.Equals(a.Class, cls.Id, StringComparison.OrdinalIgnoreCase))
                .Select(a => Set(ToolsOf(a)))];
        }

        var starters = Abilities(cls.StarterAbilities);
        var draws = new List<List<HashSet<string>>> { starters.Count > 0 ? starters : all };
        draws.AddRange(Enumerable.Repeat(all, LevelUpDraws));
        draws.Add([.. cls.PassivePool.Select(_catalog.Passive).OfType<PassiveInfo>().Select(p => Set(ToolsOf(p, 1)))]);
        if (cls.AttackPool.Count > 1)
        {
            draws.Add([.. cls.AttackPool.Select(a => Set(BasicTools(a)))]);
        }

        return [.. draws.Where(d => d.Count > 0)];

        List<HashSet<string>> Abilities(IEnumerable<string> ids) => [.. ids.Select(_catalog.Ability).OfType<AbilityInfo>().Select(a => Set(ToolsOf(a)))];

        static HashSet<string> Set(IEnumerable<string> tools) => new(tools, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>One cat's coverage of every need of every fight, in order.</summary>
    private double[] Coverage(CatOverview cat, ClassInfo cls)
    {
        if (_coverage.TryGetValue((cat.Id, cls.Id), out var c))
        {
            return c;
        }

        var kit = Kit(cat, cls);
        return _coverage[(cat.Id, cls.Id)] = [.. _fights.SelectMany(f => f.Needs).Select(n => Has(kit, n).Count > 0 ? 1 : ClassChance(cls, n))];
    }

    /// <summary>One cat's damage per turn in every fight, in order (<see cref="DamageEstimate"/>).</summary>
    private double[] Damage(CatOverview cat, ClassInfo cls)
    {
        if (_damage.TryGetValue((cat.Id, cls.Id), out var d))
        {
            return d;
        }

        var byBrace = _bodies.Select(b => b.Brace).Append(0).Distinct().ToDictionary(b => b, b => DamageEstimate.PerTurn(cat, cls, _catalog, b, DamageEstimate.AdventureTurns));
        return _damage[(cat.Id, cls.Id)] = [.. _bodies.Select(b => b.BraceComesOff ? (byBrace[b.Brace] + byBrace[0]) / 2 : byBrace[b.Brace])];
    }

    private NeedAnswer DamageAnswer(IReadOnlyList<(CatOverview Cat, ClassInfo Class)> team, int fight)
    {
        var (health, extra, brace, off) = _bodies[fight];
        var perTurn = team.Sum(m => Damage(m.Cat, m.Class)[fight]);
        var need = new FightNeed(brace == 0 ? "Damage" : string.Create(CultureInfo.InvariantCulture, $"Damage (Brace {brace}: every hit does {brace} less, at least 1)"), [], DamageWeight, false);
        var text = "The team does " + DamageEstimate.Text(perTurn, health);
        if (extra > 0)
        {
            text += string.Create(CultureInfo.InvariantCulture, $"; it takes {extra + 1} turns a round");
        }

        return new NeedAnswer(need, DamageEstimate.Share(perTurn, health, DamageEstimate.AdventureTurns), "")
        {
            Detail = off ? text + ", when the Brace is off half the time" : text,
        };
    }

    /// <summary>
    /// What a team's answers are worth: <see cref="ReadinessWeight"/> × the mean share of needs answered over the fights (by
    /// chance, bosses × <see cref="BossWeight"/>) + <see cref="WeakestWeight"/> × the share in the worst prepared fight. In one need the
    /// cats add up as 1 − Π(1 − coverage): a second Cleanse adds nothing.
    /// </summary>
    public double Points(IReadOnlyList<(CatOverview Cat, ClassInfo Class)> team)
    {
        ArgumentNullException.ThrowIfNull(team);
        if (_fights.Count == 0 || team.Count == 0)
        {
            return 0;
        }

        Span<double> missing = _needs <= 256 ? stackalloc double[_needs] : new double[_needs];
        missing.Fill(1);
        foreach (var (cat, cls) in team)
        {
            var c = Coverage(cat, cls);
            for (var i = 0; i < c.Length; i++)
            {
                missing[i] *= 1 - c[i];
            }
        }

        Span<double> damage = _fights.Count <= 256 ? stackalloc double[_fights.Count] : new double[_fights.Count];
        damage.Clear();
        foreach (var (cat, cls) in team)
        {
            var d = Damage(cat, cls);
            for (var i = 0; i < d.Length; i++)
            {
                damage[i] += d[i];
            }
        }

        double sum = 0, total = 0, worst = 1;
        int at = 0, fight = 0;
        foreach (var (_, weight, needs) in _fights)
        {
            double got = 0, all = 0;
            if (_bodies[fight].Health > 0)
            {
                got = DamageWeight * DamageEstimate.Share(damage[fight], _bodies[fight].Health, DamageEstimate.AdventureTurns);
                all = DamageWeight;
            }

            fight++;
            foreach (var n in needs)
            {
                got += n.Weight * (1 - missing[at++]);
                all += n.Weight;
            }

            var share = got / all;
            sum += weight * share;
            total += weight;
            worst = Math.Min(worst, share);
        }

        return (ReadinessWeight * sum / total) + (_weakestWeight * worst);
    }

    /// <summary>How the team is prepared for each fight, and who answers what.</summary>
    public IReadOnlyList<FightReadiness> Readiness(IReadOnlyList<(CatOverview Cat, ClassInfo Class)> team)
    {
        ArgumentNullException.ThrowIfNull(team);
        var list = new List<FightReadiness>();
        for (var i = 0; i < _fights.Count; i++)
        {
            var (fight, _, needs) = _fights[i];
            var answers = needs.Select(n => Answer(team, n)).ToList();
            if (_bodies[i].Health > 0 && team.Count > 0)
            {
                answers.Insert(0, DamageAnswer(team, i));
            }

            list.Add(new FightReadiness(fight, answers.Sum(a => a.Need.Weight * a.Coverage) / answers.Sum(a => a.Need.Weight), answers));
        }

        return list;
    }

    private NeedAnswer Answer(IReadOnlyList<(CatOverview Cat, ClassInfo Class)> team, FightNeed n)
    {
        var sure = team.Select(m => (m.Cat.Name, Has: Has(Kit(m.Cat, m.Class), n))).Where(x => x.Has.Count > 0).ToList();
        if (sure.Count > 0)
        {
            return new NeedAnswer(n, 1, string.Join("; ", sure.Take(3).Select(x => $"{x.Name}: {string.Join(", ", x.Has)}")));
        }

        var chances = team.Select(m => (m.Class.Name, P: ClassChance(m.Class, n))).Where(x => x.P > 0).OrderByDescending(x => x.P).ToList();
        var p = 1 - chances.Aggregate(1.0, (q, x) => q * (1 - x.P));
        return new NeedAnswer(n, p, chances.Count == 0 ? "" : $"{string.Join(" or ", chances.Take(2).Select(x => x.Name))} may get it");
    }

    private static readonly FightNeed[] Common =
    [
        new("Healing", ["Heal"], 1, false),
        new("Cleanse", ["Cleanse"], 1, false),
        new("A front line", ["FrontLine"], 1, false),
        new("Ranged damage", ["Ranged"], 1, false),
        new("Area damage", ["Area"], 1, false),
        new("Stun, sleep, Freeze or Slow", ["Stun", "Sleep", "Freeze", "Slow"], 1, false),
    ];

    /// <summary>The things that help in the most fights, how many each helps in, and who in the team has them.</summary>
    public IReadOnlyList<PairReason> General(IReadOnlyList<(CatOverview Cat, ClassInfo Class)> team)
    {
        ArgumentNullException.ThrowIfNull(team);
        var fights = Enumerable.Range(0, _fights.Count).Where(i => _bodies[i].Health > 0).Select(i => DamageAnswer(team, i)).ToList();
        var short_ = fights.Count(a => !a.Sure);
        List<PairReason> damage = fights.Count == 0 || team.Count == 0 ? [] :
        [
            new(short_ == 0 ? ReasonKind.Good : 2 * short_ <= fights.Count ? ReasonKind.Mixed : ReasonKind.Bad, "Damage", string.Create(CultureInfo.InvariantCulture,
                $"Damage: about {team.Sum(m => DamageEstimate.PerTurn(m.Cat, m.Class, _catalog, turns: DamageEstimate.AdventureTurns)):0} a turn, enough for {fights.Count - short_} of {fights.Count} fights in {DamageEstimate.AdventureTurns} turns."), 1),
        ];
        return [.. damage, .. Common
            .Select(n => (Need: n, Fights: _fights.Count(f => f.Needs.Any(x => x.Tools.Any(t => n.Tools.Contains(t, StringComparer.OrdinalIgnoreCase))))))
            .Where(x => x.Fights > 0)
            .OrderByDescending(x => x.Fights)
            .Select(x => Answer(team, x.Need).Describe(string.Create(CultureInfo.InvariantCulture, $"{x.Need.Label} (helps in {x.Fights} of {_fights.Count} fights)")))];
    }

    /// <summary>What one cat brings to the route, one line per ability or passive: "Cleanse: Gambit, Johnny".</summary>
    public IReadOnlyList<string> Brings(CatOverview cat, ClassInfo cls)
    {
        ArgumentNullException.ThrowIfNull(cat);
        ArgumentNullException.ThrowIfNull(cls);
        var kit = Kit(cat, cls);
        return [.. _fights
            .SelectMany(f => f.Needs.SelectMany(n => Has(kit, n).Select(name => (name, f.Fight.Encounter.Name))))
            .GroupBy(x => x.name)
            .Select(g => (g.Key, Fights: g.Select(x => x.Name).Distinct().ToList()))
            .OrderByDescending(g => g.Fights.Count)
            .Take(4)
            .Select(g => $"{g.Key} helps against {string.Join(", ", g.Fights.Take(4))}{(g.Fights.Count > 4 ? string.Create(CultureInfo.InvariantCulture, $" and {g.Fights.Count - 4} more") : "")}")];
    }
}

/// <summary>
/// The answers named on each fight's wiki page (the same pages and dates as <see cref="EnemyNotes"/>), as tools an ability can
/// have. DOCUMENTED. Advice no ability can meet (where to stand, what to hit first) is only in the note's text.
/// </summary>
public static class WikiNeeds
{
    private static readonly string[] Disable = ["Stun", "Freeze", "Sleep", "Petrify"];

    public static IReadOnlyList<(string Label, IReadOnlyList<string> Tools)> For(string chapterId, string encounterId) =>
        Needs.GetValueOrDefault(encounterId == "boss" ? chapterId + "/boss" : encounterId) ?? [];

    /// <summary>Things that do nothing against a fight, per its wiki page: statuses, or Knockback.</summary>
    public static IReadOnlyList<string> Useless(string chapterId, string encounterId) =>
        NoUse.GetValueOrDefault(encounterId == "boss" ? chapterId + "/boss" : encounterId) ?? [];

    /// <summary>The boss starts with Brace that the player can take off (wiki: The Man in the Moon, last edited 2 Dec 2026: lure its hands into its face).</summary>
    public static bool BraceComesOff(string chapterId, string encounterId) => chapterId == "moon" && encounterId == "boss";

    public static IEnumerable<string> Keys => Needs.Keys.Concat(NoUse.Keys).Distinct();

    private static readonly Dictionary<string, IReadOnlyList<string>> NoUse = new(StringComparer.Ordinal)
    {
        ["flushmaster"] = ["Burn"],
        ["infestedduo"] = ["Poison"],
        ["bunker/boss"] = ["Knockback"],
        ["bumblefoot"] = ["Knockback"],
        ["lenny"] = ["Charmed"],
        ["caves/boss"] = ["Webbed"],
    };

    private static readonly Dictionary<string, IReadOnlyList<(string, IReadOnlyList<string>)>> Needs = new(StringComparer.Ordinal)
    {
        ["radicalrat"] = [("A front line to close in", ["FrontLine"])],
        ["queenhippo"] = [("Bloodletting or Reset against her Brace", ["Bloodletting", "Reset"]), ("Ranged damage", ["Ranged"]), ("Slow, Stun, Freeze or knockback", ["Slow", "Stun", "Freeze", "Knockback"])],
        ["huntercat"] = [("Fire, wind or ice against the tall grass", ["Fire", "Wind", "Ice"]), ("Marked", ["Marked", "FleaShot"])],
        ["magecat"] = [("Stun, sleep, Freeze or Petrify", Disable), ("Knockback, so her spells miss", ["Knockback"])],
        ["tankcat"] = [("Stun, Immobile, Freeze or Charm", ["Stun", "Immobile", "Freeze", "Charmed"])],
        ["jestercat"] = [("Stun, sleep, Freeze or Petrify", Disable)],
        ["sewers/boss"] = [("Stun, sleep or Immobile", ["Stun", "Sleep", "Immobile"]), ("Poison, Burn or Bleed", ["Poison", "Burn", "Bleed"]), ("Knockback", ["Knockback"]), ("Ranged damage", ["Ranged"])],
        ["flushmaster"] = [("Ice or Freeze (it is always Wet)", ["Ice", "Freeze"]), ("Marked", ["Marked"])],
        ["ratking"] = [("Stun, Freeze or Petrify", Disable), ("Bloodletting", ["Bloodletting"]), ("Knockback", ["Knockback"])],
        ["junkyard/boss"] = [("Knockback, one into the other", ["Knockback"])],
        ["cancreeper"] = [("Electric damage", ["Electric"])],
        ["trampy"] = [("Cleanse", ["Cleanse"])],
        ["caves/boss"] = [("Fire against the webs", ["Fire"]), ("Knockback to free webbed cats", ["Knockback"])],
        ["slime"] = [("Area damage for the splits", ["Area"])],
        ["boneyard/boss"] = [("Holy damage", ["Holy"]), ("Poison, Burn or Bleed", ["Poison", "Burn", "Bleed"]), ("Thorns or Reap", ["Thorns", "Reap"])],
        ["mamamaggot"] = [("Area damage for the maggots", ["Area"])],
        ["meatworld/boss"] = [("Poison, Burn or Bleed", ["Poison", "Burn", "Bleed"]), ("Holy Shield or a sturdy cat", ["DivineShield", "FrontLine"]), ("Immobile, Stun or Slow for phase 2", ["Immobile", "Stun", "Slow"])],
        ["zodiac"] = [("Stun or sleep", ["Stun", "Sleep"]), ("Summons as bait", ["Summon"]), ("Ranged damage", ["Ranged"])],
        ["gambit"] = [("Confusion", ["Confusion"])],
        ["thiefcat"] = [("Area damage or summons to use up his backflips", ["Area", "Summon"])],
        ["clericcat"] = [("Slow, Immobile or Fear", ["Slow", "Immobile", "Fear"])],
        ["butchercat"] = [("Ranged damage (he moves one tile)", ["Ranged"])],
        ["necrocat"] = [("Area damage", ["Area"])],
        ["crater/boss"] = [("Fear", ["Fear"]), ("Stun to reset its attacks", ["Stun"])],
        ["rockybobo"] = [("Poison, Burn or Bleed through its shield", ["Poison", "Burn", "Bleed"])],
        ["infestedduo"] = [("Fire", ["Fire"]), ("Stun", ["Stun"]), ("Ranged damage", ["Ranged"])],
        ["bunker/boss"] = [("Cleanse against Mind Control", ["Cleanse"])],
        ["lenny"] = [("Stun or Slow", ["Stun", "Slow"])],
        ["bumblefoot"] = [("Blind", ["Blind"])],
        ["moon/boss"] = [("Bruise", ["Bruise"])],
        ["abandonedones"] = [("Ranged damage (the bodies are slow)", ["Ranged"]), ("Holy (they are Undead)", ["Holy"])],
        ["core/boss"] = [("Water or wind for the candles", ["Water", "Wind"]), ("Stun or Confusion", ["Stun", "Confusion"])],
        ["cerberubs"] = [("Stun", ["Stun"]), ("Water or Cleanse for the Burn", ["Water", "Cleanse"]), ("Fear", ["Fear"])],
        ["dimensionx/boss"] = [("Stun or Freeze", ["Stun", "Freeze"]), ("Mountain Form", ["MountainForm"])],
        ["stacy"] = [("Ranged damage for her Ice form", ["Ranged"])],
        ["druidcat"] = [("Charm or Immobile for the crows", ["Charmed", "Immobile"]), ("Gravity", ["Gravity"])],
        ["monkcat"] = [("Stun", ["Stun"])],
        ["psychiccat"] = [("Melee cats in front", ["FrontLine"]), ("Gravity", ["Gravity"])],
        ["iceage/boss"] = [("Entangle or bear traps", ["Entangle", "BearTrap"]), ("Knockback", ["Knockback"]), ("Ice tiles", ["Ice"])],
        ["iceelemental"] = [("Fire or Burn", ["Fire", "Burn"]), ("Ranged damage", ["Ranged"])],
        ["cavecatfamily"] = [("Area damage, spread over the family", ["Area"])],
        ["future/boss"] = [("Stun", ["Stun"]), ("Area damage for the fetuses", ["Area"])],
        ["lightningelemental"] = [("Immobile", ["Immobile"]), ("Poison", ["Poison"])],
        ["drmangler"] = [("Knockback immunity (Mountain Form)", ["MountainForm"])],
        ["jurassic/boss"] = [("Immobile", ["Immobile"]), ("Reap or Entangle", ["Reap", "Entangle"])],
        ["dinocouple"] = [("Grapple, Charm or Fear", ["Grapple", "Charmed", "Fear"]), ("Knockback to part them", ["Knockback"])],
        ["theend/boss"] = [("Scatter Shot or area damage", ["ScatterShot", "Area"]), ("Ranged damage to free captured cats", ["Ranged"]), ("Thorns", ["Thorns"])],
        ["thebloat"] = [("Stun or sleep", ["Stun", "Sleep"]), ("Mountain Form", ["MountainForm"])],
        ["endoftime/boss"] = [("Stun", ["Stun"])],
    };
}
