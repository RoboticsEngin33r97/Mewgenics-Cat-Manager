using System.Collections.ObjectModel;
using System.Globalization;
using CatManager.Analytics;
using CatManager.Core.Models;
using CatManager.WPF.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CatManager.WPF.ViewModels;

/// <summary>An objective in the list, with its weight slider.</summary>
public sealed partial class ObjectiveRow(PairObjective objective, string group) : ObservableObject
{
    public PairObjective Objective { get; private set; } = objective;
    public string Group { get; } = group;
    public string Title => Objective.Title;
    public string Direction => Objective.LowerIsBetter ? "lower is better" : "higher is better";

    [ObservableProperty] public partial double Weight { get; set; } = objective.Weight;

    partial void OnWeightChanged(double value) => Objective = Objective with { Weight = value };
}

/// <summary>A ranked pair as a grid row.</summary>
public sealed record PairRow(
    int Rank,
    CatId A,
    CatId B,
    string Pair,
    string Score,
    double ScoreValue,
    string Inbreeding,
    string ExpectedTotal,
    string Disorder,
    string Stimulation,
    string Top,
    string Explanation)
{
    /// <summary>The two cats' names and sexes, drawn with the game's sex icons; <see cref="Pair"/> is the plain text for sorting.</summary>
    public string NameA { get; init; } = "";
    public Sex? SexA { get; init; }
    public string NameB { get; init; } = "";
    public Sex? SexB { get; init; }
}

/// <summary>A preset of objective weights.</summary>
public sealed record ObjectivePreset(string Name, IReadOnlyDictionary<string, double> Weights);

/// <summary>
/// Pair Ranking: every eligible pair is run through the breeding engine, scored on the chosen objectives with the
/// chosen weights, and listed with the reason for its score. Scores compare pairs within one run; they are not an
/// objectively best choice.
/// </summary>
public sealed partial class PairRankingViewModel : ObservableObject
{
    private readonly ColonyService _colony;

    public PairRankingViewModel(ColonyService colony)
    {
        _colony = colony;
        _colony.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ColonyService.Colony))
            {
                BuildObjectives();
                Results.Clear();
                Summary = "";
            }
        };
        Presets =
        [
            new("Balanced", new Dictionary<string, double> { ["Expected total base stats"] = 40, ["Low inbreeding"] = 30, ["Low disorder risk"] = 20, ["Few birth defects"] = 10 }),
            new("Tank bloodline", new Dictionary<string, double> { ["Tank stats"] = 60, ["Low inbreeding"] = 20, ["Low disorder risk"] = 10, ["Few birth defects"] = 10 }),
            new("Mutation collector", new Dictionary<string, double> { ["Many mutations"] = 50, ["Low inbreeding"] = 20, ["Few birth defects"] = 30 }),
            new("Safe outcross", new Dictionary<string, double> { ["Low inbreeding"] = 60, ["Low disorder risk"] = 20, ["Few birth defects"] = 20 }),
        ];
        BuildObjectives();
    }

    /// <summary>Open the chosen pair in the Breeding Planner.</summary>
    public event EventHandler<(CatId A, CatId B)>? PlannerRequested;

    public ObservableCollection<ObjectiveRow> Objectives { get; } = [];
    public ObservableCollection<PairRow> Results { get; } = [];
    public IReadOnlyList<ObjectivePreset> Presets { get; }
    public ObservableCollection<string> TraitTargets { get; } = [];

    [ObservableProperty] public partial ObjectivePreset? SelectedPreset { get; set; }
    [ObservableProperty] public partial string FallbackStimulationText { get; set; } = "";
    [ObservableProperty] public partial bool UseSharedRoom { get; set; } = true;
    [ObservableProperty] public partial bool LivingOnly { get; set; } = true;
    [ObservableProperty] public partial bool CompatibleSexOnly { get; set; } = true;
    [ObservableProperty] public partial string? SelectedTrait { get; set; }
    [ObservableProperty] public partial PairRow? SelectedPair { get; set; }
    [ObservableProperty] public partial bool IsRanking { get; private set; }
    [ObservableProperty] public partial double Progress { get; private set; }
    [ObservableProperty] public partial string Summary { get; private set; } = "";
    [ObservableProperty] public partial string RoomsText { get; private set; } = "";

    partial void OnSelectedPresetChanged(ObjectivePreset? value)
    {
        if (value is null)
        {
            return;
        }

        foreach (var o in Objectives)
        {
            o.Weight = value.Weights.GetValueOrDefault(o.Title);
        }
    }

    /// <summary>Adds the selected mutation, passive or ability as an objective.</summary>
    [RelayCommand]
    private void AddTarget()
    {
        if (SelectedTrait is null || _targets.GetValueOrDefault(SelectedTrait) is not { } objective || Objectives.Any(o => o.Title == objective.Title))
        {
            return;
        }

        Objectives.Add(new ObjectiveRow(objective with { Weight = 30 }, "Specific trait"));
    }

    [RelayCommand]
    private void RemoveObjective(ObjectiveRow? row)
    {
        if (row is { Group: "Specific trait" })
        {
            Objectives.Remove(row);
        }
    }

    [RelayCommand]
    private void OpenInPlanner(PairRow? row)
    {
        if ((row ?? SelectedPair) is { } r)
        {
            PlannerRequested?.Invoke(this, (r.A, r.B));
        }
    }

    [RelayCommand(IncludeCancelCommand = true)]
    private async Task RankAsync(CancellationToken ct)
    {
        if (_colony.Colony is not { } colony || _colony.Kinship is not { } kin)
        {
            Summary = "No save loaded.";
            return;
        }

        int? fallback = null;
        if (FallbackStimulationText.Trim().Length > 0)
        {
            if (!int.TryParse(FallbackStimulationText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var f))
            {
                Summary = "The Stimulation for pairs in different rooms must be a whole number, or empty to skip those pairs.";
                return;
            }

            fallback = f;
        }

        var objectives = Objectives.Select(o => o.Objective).Where(o => o.Weight > 0).ToList();
        if (objectives.Count == 0)
        {
            Summary = "Give at least one objective a weight above 0.";
            return;
        }

        IsRanking = true;
        Progress = 0;
        Summary = "Ranking…";
        Results.Clear();
        var options = new PairRankingOptions(UseSharedRoom, fallback, LivingOnly, CompatibleSexOnly);
        var progress = new Progress<double>(v => Progress = v);
        var rooms = _colony.Rooms;
        try
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var result = await Task.Run(() => PairRanker.Rank(colony, kin, rooms, objectives, options, progress, ct), CancellationToken.None);
            var rank = 0;
            foreach (var p in result.Pairs)
            {
                var pred = p.Prediction;
                var top = p.Results.Where(r => r.Objective.Weight > 0).OrderByDescending(r => r.Objective.Weight * r.Normalised).First();
                Results.Add(new PairRow(++rank, p.A.Id, p.B.Id,
                    $"{p.A.Name} × {p.B.Name}",
                    p.Score.ToString("0.0", CultureInfo.InvariantCulture), p.Score,
                    Formatting.Percent(pred.Conditions.Inbreeding), pred.ExpectedTotal.ToString("0.00", CultureInfo.InvariantCulture),
                    Formatting.Percent(pred.AnyDisorderChance), $"{p.Stimulation} ({p.StimulationSource})",
                    $"{top.Objective.Title}: {top.RawText}", p.Explain())
                {
                    NameA = p.A.Name, SexA = p.A.Record.Sex, NameB = p.B.Name, SexB = p.B.Record.Sex,
                });
            }

            SelectedPair = Results.FirstOrDefault();
            var skipped = new List<string>();
            if (result.SkippedSameSex > 0)
            {
                skipped.Add($"{result.SkippedSameSex} same-sex pairs");
            }

            if (result.SkippedNoStimulation > 0)
            {
                skipped.Add($"{result.SkippedNoStimulation} pairs in different rooms (enter a Stimulation for them to include them)");
            }

            Summary = (result.Cancelled ? "Cancelled. " : "") + string.Create(CultureInfo.InvariantCulture,
                $"{result.Evaluated:N0} pairs evaluated in {sw.Elapsed.TotalSeconds:0.0} s; showing the best {result.Pairs.Count}.") +
                (skipped.Count > 0 ? " Skipped: " + string.Join("; ", skipped) + "." : "") +
                " Each objective is scaled between the worst and best pair of this run, so scores compare pairs here and change with the weights.";
        }
        finally
        {
            IsRanking = false;
        }
    }

    private readonly Dictionary<string, PairObjective> _targets = new(StringComparer.Ordinal);

    private void BuildObjectives()
    {
        Objectives.Clear();
        Objectives.Add(new ObjectiveRow(new PairObjective(ObjectiveKind.ExpectedTotal, 40), "Stats"));
        foreach (var k in Enum.GetValues<StatKind>())
        {
            Objectives.Add(new ObjectiveRow(new PairObjective(ObjectiveKind.ExpectedStat, 0, k.ToString(), k.ToString()), "Stats"));
        }

        foreach (var role in RoleProfile.Defaults)
        {
            Objectives.Add(new ObjectiveRow(new PairObjective(ObjectiveKind.RoleFit, 0, Role: role), "Bloodline"));
        }

        Objectives.Add(new ObjectiveRow(new PairObjective(ObjectiveKind.ManyMutations, 0), "Mutations"));
        Objectives.Add(new ObjectiveRow(new PairObjective(ObjectiveKind.LowInbreeding, 30), "Risk"));
        Objectives.Add(new ObjectiveRow(new PairObjective(ObjectiveKind.LowDisorderRisk, 20), "Risk"));
        Objectives.Add(new ObjectiveRow(new PairObjective(ObjectiveKind.LowBirthDefects, 10), "Risk"));

        _targets.Clear();
        TraitTargets.Clear();
        if (_colony.Colony is { } colony)
        {
            var living = colony.Cats.Values.Where(ColonyStatistics.IsLiving).ToList();
            foreach (var (key, label) in PairRanker.MutationTargets(living))
            {
                Register(new PairObjective(ObjectiveKind.KeepMutation, 0, key, label), "Mutation: " + label);
            }

            foreach (var id in living.SelectMany(c => c.Passives.Select(p => p.Id)).Distinct().Order(StringComparer.Ordinal))
            {
                var name = colony.Catalog.Passive(id)?.Name ?? id;
                Register(new PairObjective(ObjectiveKind.InheritPassive, 0, id, name), "Passive: " + name);
            }

            foreach (var id in living.SelectMany(c => c.ActiveAbilities).Distinct().Order(StringComparer.Ordinal))
            {
                var name = colony.Catalog.Ability(id)?.Name ?? id;
                Register(new PairObjective(ObjectiveKind.InheritActive, 0, id, name), "Ability: " + name);
            }

            RoomsText = _colony.Rooms is { } rooms && rooms.Rooms.Count > 0
                ? "Rooms: " + string.Join(", ", rooms.Rooms.Select(r => $"{r.DisplayName} Stimulation {r.Stimulation}"))
                : "No room data.";
        }

        void Register(PairObjective o, string label)
        {
            if (_targets.TryAdd(label, o))
            {
                TraitTargets.Add(label);
            }
        }
    }
}
