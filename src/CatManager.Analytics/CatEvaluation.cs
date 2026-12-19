using CatManager.Core.Colony;
using CatManager.Core.Models;

namespace CatManager.Analytics;

/// <summary>
/// A role and how much each factor counts for it. The default weights are subjective starting points, not game
/// mechanics: the game data has no role scores. The user can change every weight.
/// </summary>
/// <param name="StatWeights">Weight per base stat.</param>
/// <param name="Classes">Collar classes that fit the role (class ids, e.g. "Tank").</param>
/// <param name="ClassWeight">Weight of "has a fitting collar".</param>
/// <param name="DisorderWeight">Weight of "has no disorders" (each disorder halves this part).</param>
public sealed record RoleProfile(string Name, IReadOnlyDictionary<StatKind, double> StatWeights, IReadOnlyList<string> Classes, double ClassWeight, double DisorderWeight)
{
    public double TotalWeight => StatWeights.Values.Sum() + ClassWeight + DisorderWeight;

    private static Dictionary<StatKind, double> W(double str = 0, double dex = 0, double con = 0, double intel = 0, double spd = 0, double cha = 0, double lck = 0) => new()
    {
        [StatKind.Strength] = str,
        [StatKind.Dexterity] = dex,
        [StatKind.Constitution] = con,
        [StatKind.Intelligence] = intel,
        [StatKind.Speed] = spd,
        [StatKind.Charisma] = cha,
        [StatKind.Luck] = lck,
    };

    /// <summary>Starting profiles. The Tank profile is the example from the project specification.</summary>
    public static IReadOnlyList<RoleProfile> Defaults { get; } =
    [
        new("Tank", W(str: 25, con: 35, spd: 10, dex: 2.5, intel: 2.5, cha: 2.5, lck: 2.5), ["Tank"], 10, 10),
        new("Fighter", W(str: 35, dex: 10, con: 15, spd: 10, lck: 5), ["Fighter"], 15, 10),
        new("Hunter / Archer", W(dex: 35, spd: 15, lck: 15, str: 5, con: 5), ["Hunter"], 15, 10),
        new("Cleric / Healer", W(intel: 25, cha: 25, con: 15, spd: 10), ["Medic"], 15, 10),
        new("Mage", W(intel: 40, spd: 15, lck: 10, dex: 10), ["Mage"], 15, 10),
        new("Thief", W(spd: 30, lck: 25, dex: 20), ["Thief"], 15, 10),
    ];
}

/// <summary>One part of a role score, so the score can be explained.</summary>
/// <param name="Value">0–1 before weighting.</param>
public sealed record ScoreComponent(string Name, double Weight, double Value, string Explanation)
{
    public double Points => Weight * Value;
}

public sealed record RoleScore(RoleProfile Role, double Score, IReadOnlyList<ScoreComponent> Components)
{
    /// <summary>One line per weighted component: its value, its weight and its share of the score.</summary>
    public string Explain() => string.Join("; ", Components.Where(c => c.Weight > 0)
        .OrderByDescending(c => c.Points).Select(c => $"{c.Name} {c.Value * 100:0}% × {c.Weight:0.#} ({c.Explanation})"));
}

/// <summary>
/// Scores cats for roles. Each stat is the cat's base stat plus the stat changes of its mutations (game data), scaled
/// 0–1 between the lowest and highest value among the cats being compared. The score is the weighted mean, 0–100.
/// It is a comparison aid with subjective weights, not a game value.
/// </summary>
public sealed class CatEvaluator
{
    private readonly Dictionary<StatKind, (int Min, int Max)> _range;

    /// <summary>Prepares the stat ranges of the compared cats; every stat component is scaled between their minimum and maximum (BREEDING_FORMULAS.md §19).</summary>
    public CatEvaluator(IEnumerable<CatOverview> comparedCats)
    {
        ArgumentNullException.ThrowIfNull(comparedCats);
        var list = comparedCats.ToList();
        _range = Enum.GetValues<StatKind>().ToDictionary(k => k, k => list.Count == 0
            ? (0, 0)
            : (list.Min(c => EffectiveStat(c, k)), list.Max(c => EffectiveStat(c, k))));
    }

    /// <summary>Base stat plus the stat change of every mutation the cat carries (per the game data; unknown mutations add nothing).</summary>
    public static int EffectiveStat(CatOverview cat, StatKind k)
    {
        ArgumentNullException.ThrowIfNull(cat);
        return cat.Record.Stats.Heritable[k] + cat.Mutations.Sum(m => m.Info?.StatModifiers.GetValueOrDefault(k) ?? 0);
    }

    /// <summary>Score 0–100 of one cat for one role: the weighted mean of its components. Relative to the compared cats, not a game value.</summary>
    public RoleScore Score(CatOverview cat, RoleProfile role)
    {
        ArgumentNullException.ThrowIfNull(cat);
        ArgumentNullException.ThrowIfNull(role);
        var parts = new List<ScoreComponent>();
        foreach (var (k, w) in role.StatWeights)
        {
            var v = EffectiveStat(cat, k);
            var (lo, hi) = _range[k];
            var scaled = hi == lo ? 1 : (double)(v - lo) / (hi - lo);
            parts.Add(new ScoreComponent(k.ToString(), w, scaled, $"{v}, range {lo}–{hi}"));
        }

        var fits = role.Classes.Contains(cat.Record.Collar, StringComparer.OrdinalIgnoreCase);
        parts.Add(new ScoreComponent("Class", role.ClassWeight, fits ? 1 : 0, fits ? $"{cat.Record.Collar} collar fits" : $"{cat.Record.Collar} collar"));
        var disorders = cat.Disorders.Count;
        parts.Add(new ScoreComponent("No disorders", role.DisorderWeight, Math.Pow(0.5, disorders), disorders == 0 ? "none" : $"{disorders} disorder(s)"));

        var total = role.TotalWeight;
        return new RoleScore(role, total <= 0 ? 0 : 100 * parts.Sum(p => p.Points) / total, parts);
    }

    /// <summary>Scores the cat for every role.</summary>
    public IReadOnlyList<RoleScore> ScoreAll(CatOverview cat, IEnumerable<RoleProfile> roles) => roles.Select(r => Score(cat, r)).ToList();
}
