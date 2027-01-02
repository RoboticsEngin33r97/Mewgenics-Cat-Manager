using System.Globalization;
using CatManager.Breeding.Genetics;
using CatManager.Core.Colony;
using CatManager.Core.Models;

namespace CatManager.Analytics;

/// <summary>A goal the player can choose on the Today page.</summary>
public sealed record GoalChoice(GoalKind Kind, string Name, string Text);

/// <summary>A heading with the cats it is about.</summary>
/// <param name="IsWarning"><paramref name="Note"/> holds a warning.</param>
public sealed record TodayPart(string Title, string Note, bool IsWarning, IReadOnlyList<CatAdvice> Cats);

/// <summary>The Today page in words, the same on the computer and the phone: <see cref="DayAdvisor"/>'s plan in the order to do it.</summary>
/// <param name="Status">Food, coins and places, one piece each.</param>
/// <param name="GoalText">What the player breeds for, and the classes.</param>
/// <param name="Progress">How close the cats are to 7 in every stat, or what is left to choose; empty for nothing.</param>
public sealed record TodaySheet(string Title, IReadOnlyList<string> Status, DayHeadline Headline, string GoalText, string Progress, IReadOnlyList<TodayPart> Parts)
{
    public static IReadOnlyList<GoalChoice> Goals { get; } =
    [
        new(GoalKind.Strong, "Strong all-round cats", "Every stat counts the same."),
        new(GoalKind.Classes, "Cats for the classes I choose", "Pairs and cats count by the stats your classes use."),
        new(GoalKind.Perfect, "The very best: 7 in every stat", "A 7 counts far more than a 6, and no stat you have at 7 is given away. This takes many generations."),
    ];

    public static TodaySheet Of(ColonyModel colony, KinshipCalculator? kinship, Func<CatId, bool>? isFavourite, DayWishes wishes)
    {
        ArgumentNullException.ThrowIfNull(colony);
        ArgumentNullException.ThrowIfNull(wishes);
        var goal = wishes.Goal ?? BreedingGoal.Default;
        var plan = DayAdvisor.Plan(colony, kinship, isFavourite, wishes);
        var names = colony.Catalog.Classes.Where(c => goal.Classes.Contains(c.Id, StringComparer.OrdinalIgnoreCase)).OrderBy(c => c.Advanced)
            .ThenBy(c => c.Name, StringComparer.CurrentCulture).Select(c => c.Name).ToList();

        var status = new[]
        {
            plan.Food is { } food ? Inv($"{food} food") + (plan.Nights is { } n ? n < 1 ? ", not enough for tonight" : Inv($", about {n} night{(n == 1 ? "" : "s")}") : "") : null,
            plan.Coins is { } coins ? Inv($"{coins} coins") : null,
            Inv($"{plan.CatsAtHome} cat{(plan.CatsAtHome == 1 ? "" : "s")} at home, good places for {plan.Keep.Capacity}"),
        };

        var parts = new List<TodayPart>();
        if (plan.GiveAway.Count > 0)
        {
            parts.Add(new("Give away", "Send them through the pipe before the night.", false, plan.GiveAway));
        }

        if (plan.Strays.Count > 0)
        {
            parts.Add(new("At the door", "Strays leave tomorrow if you do not take them in.", false, plan.Strays));
        }

        parts.Add(new(plan.TeamIsOut ? "On an expedition" : "Go on expedition", string.Join(" ", plan.TeamWarnings.Select(w => w.Text).Prepend(plan.TeamNote).Where(t => t.Length > 0)),
            plan.TeamWarnings.Count > 0, plan.Team));
        parts.AddRange(plan.Rooms.Select(r => new TodayPart("Tonight: " + r.Room.DisplayName, r.Note, r.Risky, r.Cats)));

        return new TodaySheet(plan.Day is { } day ? Inv($"Today, day {day}") : "Today", [.. status.OfType<string>()], plan.Headline,
            $"Your goal: {Goals.First(g => g.Kind == goal.Kind).Name}.  Classes: {(names.Count == 0 ? "none chosen" : string.Join(", ", names))}.",
            plan.Perfect is { } perfect ? Describe(perfect) : goal.Kind == GoalKind.Classes && names.Count == 0 ? "Choose at least one class; until then every stat counts the same." : "", parts);
    }

    /// <summary>The next best partners, e.g. "Good partners: Vianco (up to 45), Nephilim (up to 45, about 15% risk of a birth defect)."; empty for none.</summary>
    public static string Partners(CatAdvice a)
    {
        ArgumentNullException.ThrowIfNull(a);
        return a.Keep.Litters.Count == 0 ? "" : "Good partners: " + string.Join(", ", a.Keep.Litters.Take(3).Select(l =>
            Inv($"{l.PartnerOf(a.Cat.Id).Name} (up to {l.Best}") + (l.DefectChance > 0 ? Inv($", about {100 * l.DefectChance:0}% risk of a birth defect") : "") + ")")) + ".";
    }

    private static string Describe(PerfectProgress p)
    {
        var text = p.Closest is { } c ? Inv($"Closest now: {c.Name}, with 7 in {p.ClosestCount} of 7 stats. ") : "";
        return text + (p.Missing.Count == 0
            ? "Your cats have a 7 in every stat between them: pair them until one kitten has them all."
            : $"No cat here has 7 in {string.Join(", ", p.Missing.Select(m => Inv($"{ClassProfile.Abbreviation(m.Stat)} (highest {m.Highest})")))}. A kitten never gets more than its better parent, so look for a stray with it."
                + (p.Present.Count > 0 ? $" You have a 7 in {string.Join(", ", p.Present.Select(ClassProfile.Abbreviation))}." : ""));
    }

    private static string Inv(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);
}
