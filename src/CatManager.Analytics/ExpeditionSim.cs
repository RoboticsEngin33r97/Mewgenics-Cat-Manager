using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CatManager.Core.Models;

namespace CatManager.Analytics;

/// <summary>A cat as the simulation sees it.</summary>
/// <param name="Damage">Damage per turn (<see cref="DamageEstimate"/>) against Brace 0, 1, 2, …; the last value holds beyond.</param>
/// <param name="Heal">What it heals a turn when somebody needs it; 0 when it cannot heal others.</param>
/// <param name="FrontLine">It stands in front, so enemies pick it more often.</param>
public sealed record SimCat(string Name, int Constitution, IReadOnlyList<double> Damage, double Heal, bool FrontLine)
{
    /// <summary>Highest Brace <see cref="Of"/> works out.</summary>
    public const int MaxBrace = 12;

    public static SimCat Of(CatOverview cat, ClassInfo cls, IGameCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(cat);
        ArgumentNullException.ThrowIfNull(cls);
        ArgumentNullException.ThrowIfNull(catalog);
        var damage = Enumerable.Range(0, MaxBrace + 1).Select(b => DamageEstimate.PerTurn(cat, cls, catalog, b, DamageEstimate.AdventureTurns)).ToArray();
        var stats = Enum.GetValues<StatKind>().ToDictionary(k => k, k => HouseDefence.FightStat(cat, k, cls));

        // A basic attack that heals allies (the Cleric's) heals as much as it would hurt; another heal counts as one a turn of 4.
        var basic = cls.AttackPool.Count == 1 ? catalog.Ability(cls.AttackPool[0]) : null;
        var heal = basic?.Effects.Contains("ContextualHeal") == true ? basic.Attack is { } a ? DamageEstimate.PerUse(a, stats) : ExpeditionSim.PlainHeal
            : cat.ActiveAbilities.Select(catalog.Ability).OfType<AbilityInfo>().Any(x => FightPlan.ToolsOf(x).Contains("Heal")) ? ExpeditionSim.PlainHeal : 0;
        return new SimCat(cat.Name, stats[StatKind.Constitution], damage, heal, HouseDefence.ClassRole(cls.Id).HasFlag(TeamRole.FrontLine));
    }
}

/// <summary>An enemy as the simulation sees it: its health, what a turn of it does, and its turns a round.</summary>
public sealed record SimEnemy(string Name, double Health, double Damage, int Turns, int Brace, bool Spawns, bool Boss)
{
    public static SimEnemy? Of(EnemyInfo? enemy, IGameCatalog catalog, double health = 1, bool boss = false)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        if (enemy is null)
        {
            return null;
        }

        var hp = enemy.Health ?? (enemy.Stats.TryGetValue(StatKind.Constitution, out var con) ? Math.Max(1, con * PathGuide.HealthPerCon) : 0);
        if (hp <= 0)
        {
            return null;
        }

        var stats = Enum.GetValues<StatKind>().ToDictionary(k => k, k => enemy.Stats.GetValueOrDefault(k, 5));
        var abilities = enemy.Abilities.Select(catalog.Ability).OfType<AbilityInfo>().ToList();
        var hits = abilities.Select(a => a.Attack).OfType<AttackDamage>().Select(a => DamageEstimate.PerUse(a, stats)).Where(d => d is > 0 and < KillHit).ToList();

        // One that acts but whose damage the data does not say plainly gets a usual hit; one that only stands there does none.
        var damage = hits.Count > 0 ? hits.Average() : abilities.Any(a => a.Id != "DefaultMove") ? ExpeditionSim.UnknownHit : 0;
        var spawns = SpawnPassives.Any(enemy.HasPassive) || abilities.Any(a => a.Functions.HasFlag(AbilityFunction.Spawn) || a.Effects.Contains("PopAndSpawn"));
        return new SimEnemy(enemy.Name, hp * health, damage, 1 + enemy.ExtraTurns,
            int.TryParse(enemy.PassiveValue("Brace"), System.Globalization.CultureInfo.InvariantCulture, out var b) ? b : 0, spawns, boss);
    }

    /// <summary>From this much one hit is a kill the game means to be dodged (Crater Maker's Consume, 50 000), not a usual turn.</summary>
    public const double KillHit = 100;

    private static readonly string[] SpawnPassives = ["SpawnThingOnDamage", "Divide4OnDeath", "SpawnOnDeath", "MotherTumorSpawnInCapture"];
}

/// <summary>How much of what is possible each side gets done; the unknowns of the simulation in two numbers.</summary>
/// <param name="Cats">Share of a cat's damage that lands (the rest: moving, out of reach, wasted).</param>
/// <param name="Enemies">Share of the common enemies' turns that hurt somebody.</param>
/// <param name="Bosses">The same for bosses and minibosses: they reach further, and add statuses this does not play.</param>
/// <param name="Swing">How much fights differ for reasons that are not played (positions, statuses, mistakes): the spread of a factor on the enemies' damage, drawn once a fight (log-normal, mean 1).</param>
public sealed record SimPace(double Cats, double Enemies, double Bosses, double Swing);

/// <summary>One simulated fight.</summary>
public sealed record SimFight(bool Won, int Rounds, IReadOnlyList<int> Downed);

/// <summary>
/// Plays an expedition with dice (BREEDING_FORMULAS.md §30). Positions, items, statuses, events and the player's choices are not in
/// it, so what comes out is a rough ESTIMATE: never show it as one exact number.
/// </summary>
public static class ExpeditionSim
{
    /// <summary>A hit whose size the game data does not say plainly: the usual basic attack. ESTIMATED.</summary>
    public const double UnknownHit = 5;

    public const double PlainHeal = 4;

    /// <summary>Rounds after which a fight counts as lost: the team cannot hurt the enemy enough.</summary>
    public const int MaxRounds = 30;

    /// <summary>Health a cat gets back after a battle, also when it was downed. DOCUMENTED (wiki: Health, 4 Nov 2026).</summary>
    public static int Regen(int constitution) => Math.Max(1, constitution <= 5 ? constitution : 5 + ((constitution - 5) / 2));

    /// <summary>A cat during an expedition.</summary>
    public sealed class Fighter
    {
        public Fighter(SimCat cat)
        {
            ArgumentNullException.ThrowIfNull(cat);
            Cat = cat;
            Constitution = cat.Constitution;
            Health = MaxHealth;
        }

        public SimCat Cat { get; }
        public int Constitution { get; private set; }
        public int MaxHealth => Math.Max(1, PathGuide.HealthPerCon * Constitution);
        public double Health { get; set; }

        /// <summary>Damage against a full-strength self: levels raise it, injuries lower it.</summary>
        public double Power { get; private set; } = 1;
        public int Levels { get; private set; }
        public bool Up => Health > 0;

        /// <summary>A level: +1 to a stat of the class and, every other level, an ability or passive. Counted as 6 % more damage each. ESTIMATED.</summary>
        public void LevelUp()
        {
            Levels++;
            Power *= 1.06;
        }

        /// <summary>Being downed costs a point of a random stat: one in seven CON, else counted as 4 % of the damage.</summary>
        public void Injure(Random dice)
        {
            ArgumentNullException.ThrowIfNull(dice);
            if (dice.Next(7) == 0)
            {
                Constitution--;
            }
            else
            {
                Power *= 0.96;
            }
        }
    }

    private sealed class Foe(SimEnemy enemy)
    {
        public SimEnemy Enemy { get; } = enemy;
        public double Health { get; set; } = enemy.Health;
        public double Shield { get; set; }
        public double Damage { get; set; } = enemy.Damage;
        public int Brace { get; set; } = enemy.Brace;
        public double ShieldEachRound { get; set; }
    }

    private static readonly SimEnemy Spawned = new("Spawned", 5, 3, 1, 0, false, false);

    /// <summary>
    /// One battle. Each round everybody acts in a random order; a cat hits the enemy with the least health left, or heals; an enemy
    /// hits a random cat, one in front twice as often. The cats keep the health they end with.
    /// </summary>
    /// <param name="eliteTraits">Elite traits each boss gets (<see cref="DifficultyInfo.BossEliteTraits"/>).</param>
    public static SimFight Battle(IReadOnlyList<Fighter> team, IEnumerable<SimEnemy> enemies, SimPace pace, Random dice, int eliteTraits = 0, int chapter = 1)
    {
        ArgumentNullException.ThrowIfNull(team);
        ArgumentNullException.ThrowIfNull(enemies);
        ArgumentNullException.ThrowIfNull(pace);
        ArgumentNullException.ThrowIfNull(dice);
        var foes = enemies.Select(e => new Foe(e)).ToList();
        foreach (var f in foes.Where(f => f.Enemy.Boss))
        {
            for (var i = 0; i < eliteTraits; i++)
            {
                Elite(f, chapter, dice);
            }
        }

        var normal = Math.Sqrt(-2 * Math.Log(1 - dice.NextDouble())) * Math.Cos(2 * Math.PI * dice.NextDouble());
        var swing = Math.Exp((pace.Swing * normal) - (pace.Swing * pace.Swing / 2));
        var downed = new List<int>();
        var order = new List<int>();
        for (var round = 1; round <= MaxRounds; round++)
        {
            order.Clear();
            for (var c = 0; c < team.Count; c++)
            {
                order.Add(-1 - c);
            }

            for (var f = 0; f < foes.Count; f++)
            {
                foes[f].Shield = Math.Max(foes[f].Shield, foes[f].ShieldEachRound);
                for (var t = 0; t < foes[f].Enemy.Turns; t++)
                {
                    order.Add(f);
                }
            }

            for (var i = order.Count - 1; i > 0; i--)
            {
                var j = dice.Next(i + 1);
                (order[i], order[j]) = (order[j], order[i]);
            }

            foreach (var who in order)
            {
                if (who < 0)
                {
                    if (team[-1 - who].Up)
                    {
                        CatTurn(team[-1 - who], team, foes, pace, dice);
                        if (foes.All(f => f.Health <= 0))
                        {
                            return new SimFight(true, round, downed);
                        }
                    }
                }
                else if (foes[who].Health > 0 && foes[who].Damage > 0 && dice.NextDouble() < (foes[who].Enemy.Boss ? pace.Bosses : pace.Enemies))
                {
                    var target = Target(team, dice);
                    team[target].Health -= swing * foes[who].Damage;
                    if (!team[target].Up)
                    {
                        team[target].Health = 0;
                        downed.Add(target);
                        if (team.All(c => !c.Up))
                        {
                            return new SimFight(false, round, downed);
                        }
                    }
                }
            }

            if (foes.Any(f => f.Enemy.Spawns && f.Health > 0) && foes.Count(f => f.Health > 0) < 8)
            {
                foes.Add(new Foe(Spawned));
            }
        }

        return new SimFight(false, MaxRounds, downed);
    }

    /// <summary>After a won battle: downed cats come back hurt, everybody regains a little, and the lowest-level cat that stood levels up. DOCUMENTED (wiki: Battle, Health, Adventure).</summary>
    public static void AfterBattle(IReadOnlyList<Fighter> team, SimFight fight, Random dice)
    {
        ArgumentNullException.ThrowIfNull(team);
        ArgumentNullException.ThrowIfNull(fight);
        ArgumentNullException.ThrowIfNull(dice);
        foreach (var c in fight.Downed)
        {
            team[c].Injure(dice);
        }

        team.Where(c => c.Up).OrderBy(c => c.Levels).ThenBy(_ => dice.Next()).FirstOrDefault()?.LevelUp();
        foreach (var c in team)
        {
            c.Health = Math.Min(c.MaxHealth, c.Health + Regen(c.Constitution));
        }
    }

    private static void CatTurn(Fighter cat, IReadOnlyList<Fighter> team, List<Foe> foes, SimPace pace, Random dice)
    {
        if (cat.Cat.Heal > 0)
        {
            var worst = team.Where(c => c.Up).MinBy(c => c.Health / c.MaxHealth)!;
            if (worst.MaxHealth - worst.Health >= cat.Cat.Heal && worst.Health < 0.6 * worst.MaxHealth)
            {
                worst.Health = Math.Min(worst.MaxHealth, worst.Health + cat.Cat.Heal);
                return;
            }
        }

        var left = pace.Cats * cat.Power * (0.5 + dice.NextDouble());
        for (var hits = 0; hits < 3 && left > 0; hits++)
        {
            Foe? target = null;
            foreach (var f in foes)
            {
                if (f.Health > 0 && (target is null || f.Health + f.Shield < target.Health + target.Shield))
                {
                    target = f;
                }
            }

            if (target is null)
            {
                return;
            }

            var perTurn = cat.Cat.Damage[Math.Min(target.Brace, cat.Cat.Damage.Count - 1)];
            var damage = left * perTurn;
            var need = target.Health + target.Shield;
            if (damage < need || perTurn <= 0)
            {
                var onShield = Math.Min(target.Shield, damage);
                target.Shield -= onShield;
                target.Health -= damage - onShield;
                return;
            }

            // Half of what is left after a kill reaches the next enemy.
            target.Health = 0;
            left = (left - (need / perTurn)) / 2;
        }
    }

    private static int Target(IReadOnlyList<Fighter> team, Random dice)
    {
        var total = 0;
        foreach (var c in team)
        {
            total += !c.Up ? 0 : c.Cat.FrontLine ? 2 : 1;
        }

        var pick = dice.Next(total);
        for (var i = 0; i < team.Count; i++)
        {
            pick -= !team[i].Up ? 0 : team[i].Cat.FrontLine ? 2 : 1;
            if (pick < 0)
            {
                return i;
            }
        }

        return team.Count - 1;
    }

    /// <summary>
    /// One elite trait (data/boss_elite_buffs.gon), each of about sixteen as likely (ESTIMATED). Only those that change health or
    /// damage are played: Tough (+1 Brace), Damaging (+2), Shielded (4 × chapter shield every round, −20 % health).
    /// </summary>
    private static void Elite(Foe foe, int chapter, Random dice)
    {
        switch (dice.Next(16))
        {
            case 0:
                foe.Brace++;
                break;
            case 1:
                foe.Damage += 2;
                break;
            case 2:
                foe.ShieldEachRound = 4 * chapter;
                foe.Health *= 0.8;
                break;
        }
    }
}
