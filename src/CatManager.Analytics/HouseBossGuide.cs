using System.Globalization;

namespace CatManager.Analytics;

/// <summary>What the House Boss pages of the desktop and the phone say about the coming boss, a chosen boss and the team against it.</summary>
public static class HouseBossGuide
{
    /// <summary>The coming boss in a few words, e.g. "Guillotina is coming in 7 days (around day 41)".</summary>
    public static string Title(HouseBossSchedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        var name = schedule.Boss?.Name ?? schedule.NextId;
        return !schedule.Announced ? "No house boss announced yet" : schedule.Due ? $"{name} is here" : $"{name} is coming {schedule.When}";
    }

    /// <summary>What the coming boss is, and what the save says about when.</summary>
    public static string Text(HouseBossSchedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        if (!schedule.Announced)
        {
            return "The save names no coming boss. The first one, Guillotina, comes after you clear The Boneyard for the first time, and then you get a week to prepare (wiki: House Boss). This card fills in by itself when the save says a boss is coming.";
        }

        return (schedule.Boss is { } b ? Inv($"Act {b.Act}, {b.Health} HP on Normal. {b.Summary} ") : "")
            + Inv($"Read from your save: day {schedule.Today?.ToString(CultureInfo.InvariantCulture) ?? "?"}, the game's countdown at {schedule.DaysLeft?.ToString(CultureInfo.InvariantCulture) ?? "?"}")
            + (schedule.TimesFought is > 0 ? Inv($", fought {schedule.TimesFought} time{(schedule.TimesFought == 1 ? "" : "s")} before") : "")
            + ". The day is an estimate (today plus the days left).";
    }

    /// <summary>How to prepare for the coming boss, each with its source.</summary>
    /// <param name="team">The team against the coming boss; null when it is not known.</param>
    public static IReadOnlyList<PairReason> Tips(HouseBossSchedule schedule, HouseDefenceResult? team)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        return !schedule.Announced ? [] : [.. HouseBossTips.For(schedule, team).Select(t => new PairReason(
            t.Kind switch { BossTipKind.Do => ReasonKind.Good, BossTipKind.Warning => ReasonKind.Bad, _ => ReasonKind.Mixed }, t.Source, $"{t.Text} ({t.Source})"))];
    }

    public static string Description(HouseBossProfile boss)
    {
        ArgumentNullException.ThrowIfNull(boss);
        return HouseBosses.IsAny(boss) ? boss.Summary : Inv($"{boss.Name} (act {boss.Act}, {boss.Health} HP on Normal). {boss.Summary}");
    }

    /// <summary>What helps and hurts against a boss, with the points a cat gets for it.</summary>
    public static IReadOnlyList<PairReason> Counters(HouseBossProfile boss)
    {
        ArgumentNullException.ThrowIfNull(boss);
        return [.. boss.Counters.OrderByDescending(c => c.Points).Select(c => new PairReason(c.Points > 0 ? ReasonKind.Good : ReasonKind.Bad, Label(c),
            Inv($"{Label(c)} {c.Points:+0.#;-0.#}: {c.Why}."), Math.Abs(c.Points)))];
    }

    /// <summary>How many cats can fight and what the suggested team covers.</summary>
    public static string Summary(HouseDefenceResult result, HouseBossProfile boss, bool weighAbilities)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(boss);
        var text = result.Candidates switch
        {
            0 => result.SuperRetired > 0 ? "No retired cats in the house that can still fight." : "No retired cats in the house. A cat retires when it comes back from an adventure.",
            < HouseDefence.PartySize => Inv($"Only {result.Candidates} retired cat{(result.Candidates == 1 ? "" : "s")} in the house can fight; the fight is meant for four."),
            _ => Inv($"{result.Candidates} retired cats in the house can fight. Team score {result.Score:0.#} for the four below."),
        };
        if (result.SuperRetired > 0)
        {
            text += Inv($" {result.SuperRetired} Super Retired cat{(result.SuperRetired == 1 ? " has" : "s have")} already beaten a house boss and cannot defend the house again (they can still breed).");
        }

        if (result.Candidates == 0)
        {
            return text;
        }

        if (weighAbilities)
        {
            text += result.Covered == TeamRole.None ? " Nobody covers front line, healer or ranged damage." : $" Covers {HouseDefence.RoleNames(result.Covered)}.";
            text += result.Missing != TeamRole.None ? $" No {HouseDefence.RoleNames(result.Missing)} among them." : "";
        }

        if (weighAbilities && result.BossHealth > 0)
        {
            text += $" It does {DamageEstimate.Text(result.Damage, result.BossHealth)} (estimate).";
            text += DamageEstimate.Share(result.Damage, result.BossHealth) < 0.8 ? " That is low: a long fight is dangerous, so give them weapons or wait for stronger cats if you can." : "";
        }

        return HouseBosses.IsAny(boss) ? text
            : text + Inv($" {result.Defenders.Count(d => d.Boss.Helps.Count > 0)} of the {result.Defenders.Count} have something that helps against {boss.Name}.");
    }

    /// <summary>A counter in a few words, e.g. "Water abilities", "Butcher", "Mountain Form".</summary>
    private static string Label(BossCounter c) => c.Kind switch
    {
        CounterKind.Element or CounterKind.Effect => $"{c.Value} abilities",
        CounterKind.Knockback => "Knockback abilities",
        CounterKind.Function => c.Value switch { "RangedDamage" => "Ranged attacks", "Spawn" => "Summons", _ => c.Value },
        CounterKind.Class => $"{c.Value} class",
        CounterKind.Ability => $"{c.Value} (ability)",
        CounterKind.Passive => $"{c.Value} (passive)",
        _ => c.Value,
    };

    private static string Inv(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);
}
