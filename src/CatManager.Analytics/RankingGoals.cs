using CatManager.Core.Colony;
using CatManager.Core.Models;

namespace CatManager.Analytics;

/// <summary>A preset of objective weights, by <see cref="PairObjective.Title"/>; objectives it does not name get 0.</summary>
public sealed record ObjectivePreset(string Name, IReadOnlyDictionary<string, double> Weights);

/// <summary>What Pair Ranking can optimise, the same on the desktop and the phone.</summary>
public static class RankingGoals
{
    /// <summary>Weight a specific trait starts with when the user adds it.</summary>
    public const double TraitWeight = 30;

    public static IReadOnlyList<ObjectivePreset> Presets { get; } =
    [
        new("Balanced", new Dictionary<string, double> { ["Expected total base stats"] = 40, ["Low inbreeding"] = 30, ["Low disorder risk"] = 20, ["Few birth defects"] = 10 }),
        new("Tank bloodline", new Dictionary<string, double> { ["Tank stats"] = 60, ["Low inbreeding"] = 20, ["Low disorder risk"] = 10, ["Few birth defects"] = 10 }),
        new("Mutation collector", new Dictionary<string, double> { ["Many mutations"] = 50, ["Low inbreeding"] = 20, ["Few birth defects"] = 30 }),
        new("Safe outcross", new Dictionary<string, double> { ["Low inbreeding"] = 60, ["Low disorder risk"] = 20, ["Few birth defects"] = 20 }),
    ];

    /// <summary>The general objectives, with the weights of the first preset.</summary>
    public static IReadOnlyList<(PairObjective Objective, string Group)> Standard { get; } =
    [
        (new(ObjectiveKind.ExpectedTotal, 40), "Stats"),
        .. Enum.GetValues<StatKind>().Select(k => (new PairObjective(ObjectiveKind.ExpectedStat, 0, k.ToString(), k.ToString()), "Stats")),
        .. RoleProfile.Defaults.Select(role => (new PairObjective(ObjectiveKind.RoleFit, 0, Role: role), "Bloodline")),
        (new(ObjectiveKind.ManyMutations, 0), "Mutations"),
        (new(ObjectiveKind.LowInbreeding, 30), "Risk"),
        (new(ObjectiveKind.LowDisorderRisk, 20), "Risk"),
        (new(ObjectiveKind.LowBirthDefects, 10), "Risk"),
    ];

    /// <summary>The mutations, passives and abilities of the living cats, each as an objective (weight 0) with a label.</summary>
    public static IReadOnlyList<(string Label, PairObjective Objective)> Traits(ColonyModel colony)
    {
        ArgumentNullException.ThrowIfNull(colony);
        var living = colony.Cats.Values.Where(ColonyStatistics.IsLiving).ToList();
        string Passive(string id) => colony.Catalog.Passive(id)?.Name ?? id;
        string Ability(string id) => colony.Catalog.Ability(id)?.Name ?? id;
        return
        [
            .. PairRanker.MutationTargets(living).Select(m => ("Mutation: " + m.Label, new PairObjective(ObjectiveKind.KeepMutation, 0, m.Key, m.Label)))
                .Concat(living.SelectMany(c => c.Passives.Select(p => p.Id)).Distinct().Order(StringComparer.Ordinal)
                    .Select(id => ("Passive: " + Passive(id), new PairObjective(ObjectiveKind.InheritPassive, 0, id, Passive(id)))))
                .Concat(living.SelectMany(c => c.ActiveAbilities).Distinct().Order(StringComparer.Ordinal)
                    .Select(id => ("Ability: " + Ability(id), new PairObjective(ObjectiveKind.InheritActive, 0, id, Ability(id)))))
                .DistinctBy(t => t.Item1),
        ];
    }
}
