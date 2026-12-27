using System.Globalization;

namespace CatManager.Analytics;

/// <summary>An <see cref="ExpeditionForecast"/> in words that cannot be taken for a promise: rounded ranges, never one exact number.</summary>
public static class ForecastText
{
    /// <summary>Shown with every forecast.</summary>
    public const string Disclaimer = "An estimate, not a guarantee. The app plays the route thousands of times with dice, against the enemies the areas can bring. "
        + "Where the cats stand, items, statuses, events and how you play are not in it, so a team with a low chance can win and one with a high chance can lose.";

    /// <summary>
    /// "about 30–70 %": five points wider than simulated on both sides, outwards to the nearest 5, at least 15 wide and never above 95.
    /// Wider than the simulation says on purpose: it gave 96–100 % to a team that lost (§30).
    /// </summary>
    public static string Range(ChanceRange range)
    {
        ArgumentNullException.ThrowIfNull(range);
        var low = (5 * (int)Math.Floor((20 * range.Low) + 1e-9)) - 5;
        var high = Math.Min(95, (5 * (int)Math.Ceiling((20 * range.High) - 1e-9)) + 5);
        low = Math.Min(low, high - 15);
        return low <= 0 ? string.Create(CultureInfo.InvariantCulture, $"under {Math.Max(15, high)} %")
            : string.Create(CultureInfo.InvariantCulture, $"about {low}–{high} %");
    }

    public static ReasonKind Kind(ChanceRange range)
    {
        ArgumentNullException.ThrowIfNull(range);
        return range.Middle >= 0.7 ? ReasonKind.Good : range.Middle >= 0.4 ? ReasonKind.Mixed : ReasonKind.Bad;
    }

    public static string Headline(ExpeditionForecast forecast)
    {
        ArgumentNullException.ThrowIfNull(forecast);
        return $"Estimated chance to finish this route: {Range(forecast.Success)}";
    }

    /// <summary>The chance area by area, the fights that end most expeditions, and where going home is the safer choice.</summary>
    public static IReadOnlyList<PairReason> Lines(ExpeditionForecast forecast)
    {
        ArgumentNullException.ThrowIfNull(forecast);
        var list = new List<PairReason>();
        if (forecast.Areas.Count > 1)
        {
            list.AddRange(forecast.Areas.Select((a, i) => new PairReason(Kind(a.Reached), "Area",
                $"{(i == 0 ? "Through" : "And through")} {a.Chapter.Name}: {Range(a.Reached)}.", a.Reached.Middle)));
        }

        var dangers = forecast.Dangers.Where(d => d.Share >= 0.03).Take(2).ToList();
        if (dangers.Count > 0)
        {
            list.Add(new PairReason(ReasonKind.Bad, "Most dangerous", $"Most simulated expeditions that fail end against {string.Join(" or ", dangers.Select(d => $"{d.Name} ({d.Area})"))}.", 0.8));
        }

        // Going home is possible after an area's boss (wiki: Chapters, 18 Sep 2026).
        for (var i = 1; i < forecast.Areas.Count; i++)
        {
            if (forecast.Areas[i].Here.Middle < 0.5)
            {
                list.Add(new PairReason(ReasonKind.Mixed, "Going home", $"Consider going home after {forecast.Areas[i - 1].Chapter.Name}: {forecast.Areas[i].Chapter.Name} stops at least half of the simulated teams that get there. If everybody is downed, the cats and what they carry are lost.", 0.7));
                break;
            }
        }

        return list;
    }
}
