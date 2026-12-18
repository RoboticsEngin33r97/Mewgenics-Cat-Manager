using System.Collections.ObjectModel;
using System.Globalization;
using CatManager.Analytics;
using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CatManager.Core.Models;
using CatManager.WPF.Portraits;
using CatManager.WPF.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CatManager.WPF.ViewModels;

/// <summary>One stat weight of the chosen class.</summary>
public sealed partial class StatWeightRow(StatKind stat, double weight, Action changed) : ObservableObject
{
    public StatKind Stat { get; } = stat;
    public string Name => ClassProfile.Abbreviation(Stat);

    [ObservableProperty] public partial double Weight { get; set; } = weight;

    partial void OnWeightChanged(double value) => changed();
}

/// <summary>One of the best cats for the class.</summary>
public sealed partial class ClassCatRow(int rank, CatId id, string name, string details, string score, string baseScore, string explanation) : ObservableObject
{
    public int Rank { get; } = rank;
    public CatId Id { get; } = id;
    public string Name { get; } = name;
    public string Details { get; } = details;
    public string Score { get; } = score;
    public string BaseScore { get; } = baseScore;
    public string Explanation { get; } = explanation;

    /// <summary>The look of a living cat, for the blinking portrait.</summary>
    [ObservableProperty] public partial CatManager.Core.Models.CatAppearance? LiveAppearance { get; set; }

    [ObservableProperty] public partial System.Windows.Media.ImageSource? Portrait { get; set; }
}

/// <summary>A pair and its chance of a kitten suitable for the class.</summary>
public sealed record ClassPairRow(int Rank, CatId A, CatId B, string Pair, string Chance, string StatChance, string Expected, string Range,
    string Disorder, string Inbreeding, string Stimulation, string Explanation);

/// <summary>
/// Class Advisor: pick a collar class; the page lists the three cats that fit it best and the pairs most likely to have
/// a kitten that fits it. Fit is a weighted mean of stats with weights taken from the game's class data (editable).
/// </summary>
public sealed partial class ClassAdvisorViewModel : ObservableObject
{
    private readonly ColonyService _colony;
    private readonly PortraitService _portraits;
    private IReadOnlyList<ClassCandidate> _ranked = [];
    private bool _suspend;

    public ClassAdvisorViewModel(ColonyService colony, PortraitService portraits)
    {
        _colony = colony;
        _portraits = portraits;
        _colony.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ColonyService.Colony))
            {
                LoadClasses();
            }
        };
        LoadClasses();
    }

    public event EventHandler<(CatId A, CatId B)>? PlannerRequested;
    public event EventHandler<CatId>? DetailsRequested;

    public ObservableCollection<ClassInfo> Classes { get; } = [];
    public ObservableCollection<StatWeightRow> Weights { get; } = [];
    public ObservableCollection<ClassCatRow> BestCats { get; } = [];
    public ObservableCollection<ClassPairRow> BestPairs { get; } = [];

    [ObservableProperty] public partial ClassInfo? SelectedClass { get; set; }
    [ObservableProperty] public partial string ClassSource { get; private set; } = "";
    [ObservableProperty] public partial bool IncludeAdventurers { get; set; } = true;
    [ObservableProperty] public partial bool SkipCatsWithDisorders { get; set; }
    [ObservableProperty] public partial string CatsSummary { get; private set; } = "";
    [ObservableProperty] public partial string ThresholdText { get; set; } = "";
    [ObservableProperty] public partial string ThresholdNote { get; private set; } = "";
    [ObservableProperty] public partial bool RequireNoDisorder { get; set; } = true;
    [ObservableProperty] public partial string FallbackStimulationText { get; set; } = "";
    [ObservableProperty] public partial ClassPairRow? SelectedPair { get; set; }
    [ObservableProperty] public partial bool IsSearching { get; private set; }
    [ObservableProperty] public partial double Progress { get; private set; }
    [ObservableProperty] public partial string PairsSummary { get; private set; } = "";
    [ObservableProperty] public partial string? Unavailable { get; private set; }

    private ClassProfile? Profile => SelectedClass is null ? null
        : new ClassProfile(SelectedClass, Weights.ToDictionary(w => w.Stat, w => w.Weight));

    partial void OnSelectedClassChanged(ClassInfo? value)
    {
        _suspend = true;
        Weights.Clear();
        if (value is not null)
        {
            var start = ClassProfile.FromGameData(value);
            foreach (var k in Enum.GetValues<StatKind>())
            {
                Weights.Add(new StatWeightRow(k, start.Weights[k], WeightsChanged));
            }

            ClassSource = $"Starting weights from the game's class data: {start.DescribeSource()}. A stat counts its collar bonus plus 1 if the class offers it on level-up. "
                + "Collar penalties: " + (value.StatModifiers.Any(m => m.Value < 0)
                    ? string.Join(", ", value.StatModifiers.Where(m => m.Value < 0).Select(m => $"{ClassProfile.Abbreviation(m.Key)} {m.Value}"))
                    : "none") + ".";
        }

        _suspend = false;
        Recompute(resetThreshold: true);
        if (SearchPairsCommand.IsRunning)
        {
            SearchPairsCommand.Cancel();
        }
        else
        {
            SearchPairsCommand.Execute(null);
        }
    }

    partial void OnIncludeAdventurersChanged(bool value) => Recompute(resetThreshold: true);
    partial void OnSkipCatsWithDisordersChanged(bool value) => Recompute(resetThreshold: true);
    partial void OnThresholdTextChanged(string value) => MarkPairsStale();
    partial void OnRequireNoDisorderChanged(bool value) => MarkPairsStale();
    partial void OnFallbackStimulationTextChanged(string value) => MarkPairsStale();

    private void MarkPairsStale()
    {
        if (!IsSearching && BestPairs.Count > 0)
        {
            BestPairs.Clear();
            PairsSummary = "Settings changed: press Find pairs.";
        }
    }

    [RelayCommand]
    private void ResetWeights()
    {
        if (SelectedClass is { } c)
        {
            OnSelectedClassChanged(c);
        }
    }

    [RelayCommand]
    private void OpenDetails(ClassCatRow? row)
    {
        if (row is not null)
        {
            DetailsRequested?.Invoke(this, row.Id);
        }
    }

    [RelayCommand]
    private void OpenInPlanner(ClassPairRow? row)
    {
        if ((row ?? SelectedPair) is { } r)
        {
            PlannerRequested?.Invoke(this, (r.A, r.B));
        }
    }

    private void WeightsChanged()
    {
        if (!_suspend)
        {
            Recompute(resetThreshold: true);
        }
    }

    private void LoadClasses()
    {
        Classes.Clear();
        BestCats.Clear();
        BestPairs.Clear();
        if (_colony.Colony is not { } colony)
        {
            Unavailable = "Open a save first.";
            return;
        }

        foreach (var c in colony.Catalog.Classes)
        {
            Classes.Add(c);
        }

        Unavailable = Classes.Count == 0
            ? "The class data comes from the game installation (data/classes). Set the game folder in Settings to use this page."
            : null;
        SelectedClass = Classes.FirstOrDefault(c => c.Id == SelectedClass?.Id) ?? Classes.FirstOrDefault();
    }

    private List<CatOverview> Candidates()
    {
        if (_colony.Colony is not { } colony)
        {
            return [];
        }

        return [.. colony.Cats.Values.Where(c => c.Whereabouts.Status == CatStatus.InHouse || (IncludeAdventurers && ColonyStatistics.IsLiving(c)))
            .Where(c => !SkipCatsWithDisorders || c.Disorders.Count == 0)];
    }

    private void Recompute(bool resetThreshold)
    {
        BestCats.Clear();
        if (Profile is not { } profile)
        {
            CatsSummary = "";
            return;
        }

        var cats = Candidates();
        _ranked = ClassAdvisor.RankCats(cats, profile);
        var catalog = _colony.Colony?.Catalog;
        var rank = 0;
        foreach (var c in _ranked.Take(3))
        {
            var r = c.Cat.Record;
            var disorders = c.Cat.Disorders.Count == 0 ? "no disorders" : $"{c.Cat.Disorders.Count} disorder(s)";
            var row = new ClassCatRow(++rank, c.Cat.Id, $"{c.Cat.Name} {Formatting.SexGlyph(r.Sex)}",
                $"{catalog?.ClassName(r.Collar) ?? r.Collar} · {Formatting.StatusShort(c.Cat.Whereabouts.Status)} · {disorders}",
                c.Score.ToString("0.00", CultureInfo.InvariantCulture), c.BaseScore.ToString("0.00", CultureInfo.InvariantCulture), c.Explain(profile));
            BestCats.Add(row);
            _ = LoadPortraitAsync(row, c.Cat);
        }

        CatsSummary = cats.Count == 0
            ? "No cats match."
            : $"Compared {cats.Count} living cats. The class score is the weighted mean of the cat's stats including the stat changes of its mutations; base score = base stats only, which is what a kitten inherits. The collar's own stat changes are the same for every cat and are left out.";

        if (resetThreshold && ClassAdvisor.DefaultThreshold(_ranked) is { } t)
        {
            ThresholdText = t.ToString("0.00", CultureInfo.InvariantCulture);
            ThresholdNote = _ranked.Count >= 3
                ? "Default: the base score of the third best cat, so a suitable kitten would join today's top 3."
                : "Default: the base score of the weakest of the compared cats (fewer than 3).";
        }
    }

    private async Task LoadPortraitAsync(ClassCatRow row, CatOverview cat)
    {
        try
        {
            row.LiveAppearance = cat.Whereabouts.Status == CatManager.Core.Models.CatStatus.Dead ? null : CatManager.WPF.Portraits.CatColours.Of(cat.Record);
            row.Portrait = await _portraits.GetAsync(CatManager.WPF.Portraits.CatColours.Of(cat.Record), wholeBody: false);
        }
        catch (InvalidOperationException)
        {
            // Portraits are optional; the row keeps the fallback icon.
        }
    }

    [RelayCommand(IncludeCancelCommand = true)]
    private async Task SearchPairsAsync(CancellationToken ct = default)
    {
        BestPairs.Clear();
        if (_colony.Colony is not { } colony || _colony.Kinship is not { } kin || Profile is not { } profile)
        {
            PairsSummary = "";
            return;
        }

        if (!double.TryParse(ThresholdText.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var threshold))
        {
            PairsSummary = "Enter the class score a kitten must reach (a number, e.g. 6.5).";
            return;
        }

        int? fallback = null;
        if (FallbackStimulationText.Trim().Length > 0)
        {
            if (!int.TryParse(FallbackStimulationText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var f))
            {
                PairsSummary = "The Stimulation for pairs in different rooms must be a whole number, or empty to skip those pairs.";
                return;
            }

            fallback = f;
        }

        IsSearching = true;
        Progress = 0;
        PairsSummary = "Searching…";
        var target = new ClassTarget(profile, threshold, RequireNoDisorder);
        var rooms = _colony.Rooms;
        var options = new PairRankingOptions(UseSharedRoom: true, FallbackStimulation: fallback, LivingOnly: true, CompatibleSexOnly: true, Keep: 10);
        var progress = new Progress<double>(v => Progress = v);
        try
        {
            var result = await Task.Run(() => ClassAdvisor.BestPairs(colony, kin, rooms, target, options, progress, ct), CancellationToken.None);
            var rank = 0;
            foreach (var p in result.Pairs)
            {
                var o = p.Outlook;
                var pair = p.Pair;
                BestPairs.Add(new ClassPairRow(++rank, pair.A.Id, pair.B.Id,
                    $"{pair.A.Name} {Formatting.SexGlyph(pair.A.Record.Sex)} × {pair.B.Name} {Formatting.SexGlyph(pair.B.Record.Sex)}",
                    Formatting.Percent(o.ChanceSuitable), Formatting.Percent(o.ChanceAtLeast),
                    o.Expected.ToString("0.00", CultureInfo.InvariantCulture),
                    string.Create(CultureInfo.InvariantCulture, $"{o.Min:0.00}–{o.Max:0.00}"),
                    Formatting.Percent(o.DisorderChance), Formatting.Percent(pair.Prediction.Conditions.Inbreeding),
                    $"{pair.Stimulation} ({pair.StimulationSource})",
                    Explain(pair, o, target)));
            }

            SelectedPair = BestPairs.FirstOrDefault();
            var skipped = new List<string>();
            if (result.SkippedSameSex > 0)
            {
                skipped.Add($"{result.SkippedSameSex} same-sex pairs");
            }

            if (result.SkippedNoStimulation > 0)
            {
                skipped.Add($"{result.SkippedNoStimulation} pairs in different rooms (enter a Stimulation for them to include them)");
            }

            PairsSummary = (result.Cancelled ? "Cancelled. " : "")
                + $"{result.Evaluated:N0} pairs of living cats evaluated; showing the best {result.Pairs.Count}."
                + (skipped.Count > 0 ? " Skipped: " + string.Join("; ", skipped) + "." : "")
                + (result.Pairs.Count > 0 && result.Pairs[0].Outlook.ChanceSuitable == 0 ? " No pair can reach the threshold: lower it, or change the weights." : "");
        }
        finally
        {
            IsSearching = false;
        }
    }

    private static string Explain(Analytics.RankedPair pair, KittenClassOutlook o, ClassTarget target)
    {
        var stats = string.Join(", ", pair.Prediction.Stats
            .Where(s => target.Profile.Weights.GetValueOrDefault(s.Stat) > 0)
            .OrderByDescending(s => target.Profile.Weights[s.Stat])
            .Select(s => s.FromA == s.FromB
                ? $"{ClassProfile.Abbreviation(s.Stat)} {s.FromA} (both)"
                : string.Create(CultureInfo.InvariantCulture, $"{ClassProfile.Abbreviation(s.Stat)} {s.FromA} or {s.FromB} ({s.ChanceFromA * 100:0}/{s.ChanceFromB * 100:0} %)")));
        return string.Create(CultureInfo.InvariantCulture,
            $"Kitten class score {o.Expected:0.00} expected, {o.Min:0.00}–{o.Max:0.00} possible; reaches {target.Threshold:0.00} with {o.ChanceAtLeast * 100:0.0} %")
            + (target.RequireNoDisorder ? string.Create(CultureInfo.InvariantCulture, $", and has no disorder with {(1 - o.DisorderChance) * 100:0.0} %: together {o.ChanceSuitable * 100:0.0} %.") : ".")
            + $" Inherited stats: {stats}. Stimulation {pair.Stimulation} ({pair.StimulationSource}).";
    }
}
