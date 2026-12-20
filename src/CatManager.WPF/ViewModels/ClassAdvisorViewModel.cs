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

    /// <summary>Drawn as the game's sex icon after the name.</summary>
    public CatManager.Core.Models.Sex? Sex { get; init; }

    /// <summary>The look of a living cat, for the blinking portrait.</summary>
    [ObservableProperty] public partial CatManager.Core.Models.CatAppearance? LiveAppearance { get; set; }

    [ObservableProperty] public partial System.Windows.Media.ImageSource? Portrait { get; set; }
}

/// <summary>A cat that a class can be chosen for (collarless, in the house).</summary>
public sealed record ClassCatChoice(CatId Id, string Label)
{
    /// <summary>Drawn as the game's sex icon after the label.</summary>
    public CatManager.Core.Models.Sex? Sex { get; init; }

    public override string ToString() => Label;
}

/// <summary>How well the chosen cat fits one class.</summary>
public sealed record ClassFitRow(int Rank, string ClassId, string ClassName, string Score, string BaseScore, string Versus, string Explanation);

/// <summary>A pair and its chance of a kitten suitable for the class.</summary>
public sealed record ClassPairRow(int Rank, CatId A, CatId B, string Pair, string Chance, string StatChance, string Expected, string Range,
    string Disorder, string Inbreeding, string Stimulation, string Explanation, string Pros, string Cons, IReadOnlyList<PairReason> Reasons, bool IsWorst)
{
    /// <summary>The two cats' names (marked when retired) and sexes, drawn with the game's sex icons; <see cref="Pair"/> is the plain text for sorting.</summary>
    public string NameA { get; init; } = "";
    public Sex? SexA { get; init; }
    public string NameB { get; init; } = "";
    public Sex? SexB { get; init; }
}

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
    public ObservableCollection<ClassPairRow> WorstPairs { get; } = [];
    public ObservableCollection<ClassCatChoice> FitCats { get; } = [];
    public ObservableCollection<ClassFitRow> FitRows { get; } = [];

    /// <summary>The collarless cat whose best class is shown.</summary>
    [ObservableProperty] public partial ClassCatChoice? FitCat { get; set; }
    [ObservableProperty] public partial string FitSummary { get; private set; } = "";

    partial void OnFitCatChanged(ClassCatChoice? value) => ComputeFit();

    /// <summary>Shows the clicked class in the rest of the page (best cats and pairs).</summary>
    [RelayCommand]
    private void PickClass(ClassFitRow? row)
    {
        if (row is not null && Classes.FirstOrDefault(c => c.Id == row.ClassId) is { } c)
        {
            SelectedClass = c;
        }
    }

    private void LoadFitCats(ColonyModel colony)
    {
        var keep = FitCat?.Id;
        FitCats.Clear();
        foreach (var c in colony.Cats.Values.Where(ClassAdvisor.CanTakeClass).OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            FitCats.Add(new ClassCatChoice(c.Id, c.Name) { Sex = c.Record.Sex });
        }

        FitCat = FitCats.FirstOrDefault(c => c.Id == keep) ?? FitCats.FirstOrDefault();
        ComputeFit();
    }

    private void ComputeFit()
    {
        FitRows.Clear();
        if (_colony.Colony is not { } colony)
        {
            FitSummary = "";
            return;
        }

        if (FitCat is null || !colony.Cats.TryGetValue(FitCat.Id, out var cat))
        {
            FitSummary = FitCats.Count == 0
                ? "No collarless cats in the house: a class can only be chosen for a collarless cat in the house."
                : "";
            return;
        }

        var rank = 0;
        foreach (var f in ClassAdvisor.ClassesFor(cat, colony.Catalog.Classes, colony.Cats.Values))
        {
            var versus = f.Holders == 0 ? "none of your living cats has this class"
                : f.Holders == 1 ? (f.Beaten == 1 ? $"better than your only living {f.Class.Name}" : $"not better than your only living {f.Class.Name}")
                : f.Beaten == f.Holders ? $"better than all {f.Holders} of your living {f.Class.Name}s"
                : f.Beaten == 0 ? $"below all {f.Holders} of your living {f.Class.Name}s"
                : $"better than {f.Beaten} of your {f.Holders} living {f.Class.Name}s";
            FitRows.Add(new ClassFitRow(++rank, f.Class.Id, f.Class.Name + (f.Class.Advanced ? " (advanced)" : ""),
                f.Candidate.Score.ToString("0.00", CultureInfo.InvariantCulture), f.Candidate.BaseScore.ToString("0.00", CultureInfo.InvariantCulture),
                versus, f.Explain()));
        }

        FitSummary = FitRows.Count == 0 ? "No class data: set the game folder in Settings."
            : $"Best fit for {cat.Name}: {FitRows[0].ClassName}. Each class uses the weights from the game's class data (the sliders on the left change only the class shown below). "
              + "The score is the weighted mean of the cat's stats with its mutations, so the scores of different classes can be compared. Advanced classes must be unlocked in the game first; the save does not tell this app which are. Double-click a class to see the best cats and pairs for it below.";
    }

    [ObservableProperty] public partial ClassInfo? SelectedClass { get; set; }
    [ObservableProperty] public partial string ClassSource { get; private set; } = "";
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

    partial void OnSkipCatsWithDisordersChanged(bool value) => Recompute(resetThreshold: true);
    partial void OnThresholdTextChanged(string value) => MarkPairsStale();
    partial void OnRequireNoDisorderChanged(bool value) => MarkPairsStale();
    partial void OnFallbackStimulationTextChanged(string value) => MarkPairsStale();

    private void MarkPairsStale()
    {
        if (!IsSearching && BestPairs.Count > 0)
        {
            BestPairs.Clear();
            WorstPairs.Clear();
            SelectedPair = null;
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
        WorstPairs.Clear();
        FitCats.Clear();
        FitRows.Clear();
        if (_colony.Colony is not { } colony)
        {
            Unavailable = "Open a save first.";
            return;
        }

        foreach (var c in colony.Catalog.Classes)
        {
            Classes.Add(c);
        }

        LoadFitCats(colony);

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

        return [.. colony.Cats.Values.Where(ClassAdvisor.CanTakeClass)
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
            var row = new ClassCatRow(++rank, c.Cat.Id, c.Cat.Name,
                $"{catalog?.ClassName(r.Collar) ?? r.Collar} · {Formatting.StatusShort(c.Cat.Whereabouts.Status)} · {disorders}",
                c.Score.ToString("0.00", CultureInfo.InvariantCulture), c.BaseScore.ToString("0.00", CultureInfo.InvariantCulture), c.Explain(profile)) { Sex = r.Sex };
            BestCats.Add(row);
            _ = LoadPortraitAsync(row, c.Cat);
        }

        CatsSummary = cats.Count == 0
            ? "No collarless cats in the house. A class can only be chosen for a collarless cat in the house; the pairs below can still give you one."
            : $"Compared {cats.Count} collarless {(cats.Count == 1 ? "cat" : "cats")} in the house: only they can be given a class. Cats with a class, on an adventure or retired are left out here, but can still be parents below. The class score is the weighted mean of the cat's stats including the stat changes of its mutations; base score = base stats only, which is what a kitten inherits. The collar's own stat changes are the same for every cat and are left out.";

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
            row.Portrait = await _portraits.GetAsync(cat, wholeBody: false);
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
        WorstPairs.Clear();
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
                BestPairs.Add(Row(++rank, p, target, worst: false));
            }

            rank = 0;
            foreach (var p in result.Worst)
            {
                WorstPairs.Add(Row(++rank, p, target, worst: true));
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
                + $"{result.Evaluated:N0} pairs of living cats evaluated; showing the best {result.Pairs.Count}" + (result.Worst.Count > 0 ? $" and the worst {result.Worst.Count}." : ".")
                + (skipped.Count > 0 ? " Skipped: " + string.Join("; ", skipped) + "." : "")
                + (result.Pairs.Count > 0 && result.Pairs[0].Outlook.ChanceSuitable == 0 ? " No pair can reach the threshold: lower it, or change the weights." : "");
        }
        finally
        {
            IsSearching = false;
        }
    }

    private static ClassPairRow Row(int rank, ClassPair p, ClassTarget target, bool worst)
    {
        var o = p.Outlook;
        var pair = p.Pair;
        var all = PairReasons.Of(p, target);
        var pros = PairReasons.Pros(all);
        var cons = PairReasons.Cons(all);

        // The panel lists the outcome, then every pro and every con, strongest first.
        IReadOnlyList<PairReason> reasons = [all[0], .. PairReasons.Pros(all, int.MaxValue), .. PairReasons.Cons(all, int.MaxValue)];
        return new ClassPairRow(rank, pair.A.Id, pair.B.Id,
            $"{Parent(pair.A)} × {Parent(pair.B)}",
            Formatting.Percent(o.ChanceSuitable), Formatting.Percent(o.ChanceAtLeast),
            o.Expected.ToString("0.00", CultureInfo.InvariantCulture),
            string.Create(CultureInfo.InvariantCulture, $"{o.Min:0.00}–{o.Max:0.00}"),
            Formatting.Percent(o.DisorderChance), Formatting.Percent(pair.Prediction.Conditions.Inbreeding),
            $"{pair.Stimulation} ({pair.StimulationSource})",
            Explain(pair, o, target),
            PairReasons.Brief(pros), PairReasons.Brief(cons),
            reasons, worst)
        {
            NameA = Parent(pair.A), SexA = pair.A.Record.Sex, NameB = Parent(pair.B), SexB = pair.B.Record.Sex,
        };
    }

    /// <summary>Name, marked when the cat is retired (its sex is drawn as an icon beside it).</summary>
    private static string Parent(CatOverview cat) =>
        cat.Name + (cat.Record.Flags.HasFlag(CatStatusBits.Retired) ? " (retired)" : "");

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
