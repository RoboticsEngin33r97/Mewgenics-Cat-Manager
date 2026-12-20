using System.Globalization;
using CatManager.Core.Save;

namespace CatManager.Analytics;

/// <summary>
/// Which house boss the save says is coming, and when. Read from the save's <c>properties</c> table (never written):
/// <list type="bullet">
/// <item><c>next_house_boss</c>: the fight's id in data/house_boss_info.gon (e.g. "guillotina_1"); empty while no boss
/// is announced. TESTED: empty in every save of one campaign from day 0 to day 33, "guillotina_1" from day 34, the day
/// after The Boneyard was first cleared (the wiki's trigger for the first boss).</item>
/// <item><c>house_boss_countdown</c>: days left. TESTED: 7 on the day it was announced, which is the fight's
/// <c>lead_time 7</c> in the game data and the wiki's "a week to prepare".</item>
/// <item><c>house_boss_times_fought</c>, <c>house_boss_difficulty</c>: kept as read; -1 before any fight (meaning UNKNOWN).</item>
/// </list>
/// The arrival day is today plus the days left: ESTIMATED, as no save yet shows the counter going down
/// (whether it drops once a day, and whether the fight is on the day it reaches 0, is not stated by the wiki either).
/// </summary>
/// <param name="Today">properties.current_day.</param>
/// <param name="DaysLeft">properties.house_boss_countdown; null when no boss is announced or the value is missing.</param>
public sealed record HouseBossSchedule(string? NextId, HouseBossProfile? Boss, long? Today, long? DaysLeft, long? TimesFought, long? Difficulty)
{
    public const string NextKey = "next_house_boss";
    public const string CountdownKey = "house_boss_countdown";
    public const string TimesFoughtKey = "house_boss_times_fought";
    public const string DifficultyKey = "house_boss_difficulty";

    /// <summary>No boss is announced (or the save does not say).</summary>
    public static HouseBossSchedule None { get; } = new(null, null, null, null, null, null);

    /// <summary>A boss is announced in the save.</summary>
    public bool Announced => !string.IsNullOrEmpty(NextId);

    /// <summary>The day the boss is expected (ESTIMATED: today + days left).</summary>
    public long? ArrivalDay => Announced && Today is { } t && DaysLeft is { } d ? t + d : null;

    /// <summary>The counter is at 0: the boss is due now.</summary>
    public bool Due => Announced && DaysLeft is <= 0;

    /// <summary>Reads the schedule from a snapshot; <see cref="None"/> when no boss is announced.</summary>
    public static HouseBossSchedule Read(SaveSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return Read(snapshot.Properties, snapshot.CurrentDay);
    }

    public static HouseBossSchedule Read(IReadOnlyDictionary<string, SaveProperty> properties, long? today)
    {
        ArgumentNullException.ThrowIfNull(properties);
        var id = properties.GetValueOrDefault(NextKey)?.TextValue?.Trim();
        if (string.IsNullOrEmpty(id))
        {
            return None with { Today = today };
        }

        long? Int(string key) => properties.GetValueOrDefault(key)?.IntValue;
        return new HouseBossSchedule(id, HouseBosses.Find(id), today, Int(CountdownKey), Int(TimesFoughtKey), Int(DifficultyKey));
    }

    /// <summary>"in 7 days (day 41)", "tomorrow (day 35)", "today".</summary>
    public string When => !Announced ? "" : DaysLeft switch
    {
        null => "on an unknown day",
        <= 0 => "now: the counter is at 0",
        1 => Inv($"in 1 day (around day {ArrivalDay})"),
        var d => Inv($"in {d} days (around day {ArrivalDay})"),
    };

    private static string Inv(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);
}

/// <summary>How a tip reads: something to do, a warning, or plain information.</summary>
public enum BossTipKind
{
    Info,
    Do,
    Warning,
}

/// <summary>One preparation tip; <paramref name="Source"/> says where it comes from (wiki page, the save, the suggestion).</summary>
public sealed record BossTip(BossTipKind Kind, string Text, string Source);

/// <summary>
/// Preparation tips for the coming boss. General rules are the wiki's House Boss page (last edited 25 Nov 2026,
/// DOCUMENTED); what helps against the boss is its profile (<see cref="HouseBosses"/>, §25 of BREEDING_FORMULAS.md);
/// the rest is the player's own colony and the suggested team. Advice, not game mechanics.
/// </summary>
public static class HouseBossTips
{
    public const string Wiki = "wiki: House Boss (25 Nov 2026)";

    /// <param name="team">The suggestion against this boss (null when not computed).</param>
    public static IReadOnlyList<BossTip> For(HouseBossSchedule schedule, HouseDefenceResult? team)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        var tips = new List<BossTip>();
        if (!schedule.Announced || schedule.Boss is not { } boss)
        {
            if (schedule.Announced)
            {
                tips.Add(new BossTip(BossTipKind.Warning, $"The save names a boss this app does not know ({schedule.NextId}).", "save"));
            }

            return tips;
        }

        // Time.
        switch (schedule.DaysLeft)
        {
            case <= 0:
                tips.Add(new BossTip(BossTipKind.Warning, "The boss is due now: when the game asks, pick the cats to fight. Everything below is your last chance to check.", "save"));
                break;
            case 1:
                tips.Add(new BossTip(BossTipKind.Warning, "One day left: an adventure now may not bring its cats back in time. Equip the team and keep them home.", "save"));
                break;
            case <= 3:
                tips.Add(new BossTip(BossTipKind.Do, "A few days left: short trips only. Keep the cats you will send at home and give them the best items you can spare.", "save"));
                break;
            default:
                tips.Add(new BossTip(BossTipKind.Do, "Time to prepare: level the cats you will send and collect items for them. Retire cats you want in the fight while you can.", "save"));
                break;
        }

        // The team.
        if (team is not null)
        {
            if (team.Candidates == 0)
            {
                tips.Add(new BossTip(BossTipKind.Warning, team.SuperRetired > 0
                    ? "No retired cats in the house that can still fight: Super Retired cats, which already beat a house boss, cannot defend it again. Any other cat in the house can fight, but losing kills every cat in the fight. Retire some strong cats before the boss comes."
                    : "No retired cats in the house: any cat in the house can fight, but losing kills every cat in the fight. Retire some strong cats before the boss comes.", Wiki));
            }
            else if (team.Candidates < 4)
            {
                tips.Add(new BossTip(BossTipKind.Warning, string.Create(CultureInfo.InvariantCulture,
                    $"Only {team.Candidates} retired cat{(team.Candidates == 1 ? "" : "s")} in the house can fight{(team.SuperRetired > 0 ? $" ({team.SuperRetired} more are Super Retired)" : "")}. The wiki suggests four; retire more or send active cats."), Wiki));
            }

            if (team.Missing != TeamRole.None && team.Candidates > 0)
            {
                tips.Add(new BossTip(BossTipKind.Warning, $"The suggested team has no {HouseDefence.RoleNames(team.Missing)}.", "suggestion"));
            }

            var helping = team.Defenders.Where(d => d.Boss.Helps.Count > 0).Select(d => d.Cat.Name).ToList();
            if (team.Defenders.Count > 0 && helping.Count == 0)
            {
                tips.Add(new BossTip(BossTipKind.Warning, $"None of the suggested cats has anything that helps against {boss.Name}: look for the abilities below in your other cats or on items.", "suggestion"));
            }

            var hurting = team.Defenders.Where(d => d.Boss.Hurts.Count > 0).Select(d => d.Cat.Name).ToList();
            if (hurting.Count > 0)
            {
                tips.Add(new BossTip(BossTipKind.Warning, $"{string.Join(", ", hurting)} {(hurting.Count == 1 ? "has" : "have")} something that works badly against {boss.Name} (see their cards).", "suggestion"));
            }
        }

        // The boss.
        foreach (var c in boss.Counters.Where(c => c.Points > 0).OrderByDescending(c => c.Points).Take(3))
        {
            tips.Add(new BossTip(BossTipKind.Do, $"Bring {Label(c)}: {c.Why}.", boss.Source));
        }

        foreach (var c in boss.Counters.Where(c => c.Points < 0).OrderBy(c => c.Points).Take(2))
        {
            tips.Add(new BossTip(BossTipKind.Warning, $"Avoid {Label(c)}: {c.Why}.", boss.Source));
        }

        // General rules.
        tips.Add(new BossTip(BossTipKind.Info, "Losing kills every cat in the fight and destroys the items they wear. If you cannot win, you can concede or send a cat you do not need; the boss comes back a few days later.", Wiki));
        tips.Add(new BossTip(BossTipKind.Info, "Loot Corpse and The Box do not work in house boss fights, and collarless cats cannot be given a collar for it.", Wiki));
        tips.Add(new BossTip(BossTipKind.Info, "Winning gives a quest item and fills your food storage.", Wiki));
        return tips;
    }

    private static string Label(BossCounter c) => c.Kind switch
    {
        CounterKind.Element or CounterKind.Effect => $"{c.Value} abilities",
        CounterKind.Knockback => "knockback",
        CounterKind.Function => c.Value switch { "RangedDamage" => "ranged attacks", "Spawn" => "summons", _ => c.Value },
        CounterKind.Class => $"a {c.Value}",
        _ => c.Value,
    };
}
