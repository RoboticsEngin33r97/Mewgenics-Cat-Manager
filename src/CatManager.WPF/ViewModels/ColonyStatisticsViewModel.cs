using System.Collections.ObjectModel;
using System.Globalization;
using CatManager.Analytics;
using CatManager.Core.Colony;
using CatManager.Core.Models;
using CatManager.WPF.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CatManager.WPF.ViewModels;

/// <summary>A toggle in the filter bar.</summary>
public sealed partial class FilterToggle(string label, object value, bool isChecked, Action changed) : ObservableObject
{
    public string Label { get; } = label;
    public object Value { get; } = value;

    [ObservableProperty] public partial bool IsChecked { get; set; } = isChecked;

    partial void OnIsCheckedChanged(bool value) => changed();
}

/// <summary>An editable weight of a role profile.</summary>
public sealed partial class WeightRow(string name, double weight, Action changed) : ObservableObject
{
    public string Name { get; } = name;

    [ObservableProperty] public partial double Weight { get; set; } = weight;

    partial void OnWeightChanged(double value) => changed();
}

/// <summary>A cat's score for each role.</summary>
public sealed record RoleRow(CatId Id, string Name, string Class, string Status, IReadOnlyList<string> Scores, IReadOnlyList<double> Values, string Best, string Explanation)
{
    public string Score0 => Scores.ElementAtOrDefault(0) ?? "";
    public string Score1 => Scores.ElementAtOrDefault(1) ?? "";
    public string Score2 => Scores.ElementAtOrDefault(2) ?? "";
    public string Score3 => Scores.ElementAtOrDefault(3) ?? "";
    public string Score4 => Scores.ElementAtOrDefault(4) ?? "";
    public string Score5 => Scores.ElementAtOrDefault(5) ?? "";
}

/// <summary>
/// Colony Statistics: overview counts, distributions and charts, genetic diversity, history (with what the save
/// cannot tell marked as unavailable), and role evaluation with editable weights. Everything follows the filter bar.
/// </summary>
public sealed partial class ColonyStatisticsViewModel : ObservableObject
{
    private readonly ColonyService _colony;
    private readonly List<RoleProfile> _profiles = RoleProfile.Defaults.ToList();
    private ColonyStatisticsResult? _result;
    private bool _suspend;

    public ColonyStatisticsViewModel(ColonyService colony)
    {
        _colony = colony;
        _colony.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ColonyService.Colony))
            {
                OnColonyChanged();
            }
        };
        foreach (var s in Enum.GetValues<CatStatus>())
        {
            StatusFilters.Add(new FilterToggle(ColonyStatistics.StatusLabel(s), s, true, Refresh));
        }

        foreach (var s in new[] { Sex.Female, Sex.Male, Sex.Neutral })
        {
            SexFilters.Add(new FilterToggle(Formatting.Sex(s), s, true, Refresh));
        }

        RoleNames = _profiles.Select(p => p.Name).ToList();
        SelectedProfile = RoleNames[0];
        OnColonyChanged();
    }

    public ObservableCollection<FilterToggle> StatusFilters { get; } = [];
    public ObservableCollection<FilterToggle> SexFilters { get; } = [];
    public ObservableCollection<string> GenerationChoices { get; } = [];
    public ObservableCollection<string> ClassChoices { get; } = [];
    public IReadOnlyList<StatKind> StatChoices { get; } = Enum.GetValues<StatKind>();
    public IReadOnlyList<string> RoleNames { get; }
    public ObservableCollection<KeyValueRow> Overview { get; } = [];
    public ObservableCollection<KeyValueRow> Genetics { get; } = [];
    public ObservableCollection<KeyValueRow> History { get; } = [];
    public ObservableCollection<UnavailableStatistic> Unavailable { get; } = [];
    public ObservableCollection<WeightRow> Weights { get; } = [];
    public ObservableCollection<RoleRow> Roles { get; } = [];

    [ObservableProperty] public partial string MinGeneration { get; set; } = "Any";
    [ObservableProperty] public partial string MaxGeneration { get; set; } = "Any";
    [ObservableProperty] public partial string ClassFilter { get; set; } = "Any";
    [ObservableProperty] public partial StatKind HistogramStat { get; set; } = StatKind.Strength;
    [ObservableProperty] public partial string SelectedProfile { get; set; } = "";
    [ObservableProperty] public partial RoleRow? SelectedRole { get; set; }
    [ObservableProperty] public partial bool HasColony { get; private set; }
    [ObservableProperty] public partial string Covered { get; private set; } = "";

    [ObservableProperty] public partial IReadOnlyList<DataPoint> ByStatus { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<DataPoint> BySex { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<DataPoint> ByClass { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<DataPoint> ByGeneration { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<DataPoint> StatHistogram { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<DataPoint> TotalHistogram { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<DataPoint> TotalByGeneration { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<DataPoint> MutationFrequency { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<DataPoint> MutationsPerCat { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<DataPoint> MutationsByGeneration { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<DataPoint> InbreedingHistogram { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<DataPoint> InbreedingCategories { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<DataPoint> DisorderFrequency { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<DataPoint> BirthsPerDay { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<DataPoint> DeathsByCause { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<DataPoint> DeathsByClass { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<DataPoint> MostProlific { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<DataPoint> Bloodlines { get; private set; } = [];

    partial void OnMinGenerationChanged(string value) => Refresh();
    partial void OnMaxGenerationChanged(string value) => Refresh();
    partial void OnClassFilterChanged(string value) => Refresh();
    partial void OnHistogramStatChanged(StatKind value) => StatHistogram = _result?.StatHistograms.GetValueOrDefault(value) ?? [];

    partial void OnSelectedProfileChanged(string value)
    {
        var profile = _profiles.FirstOrDefault(p => p.Name == value);
        _suspend = true;
        Weights.Clear();
        if (profile is not null)
        {
            foreach (var (k, w) in profile.StatWeights)
            {
                Weights.Add(new WeightRow(k.ToString(), w, WeightsChanged));
            }

            Weights.Add(new WeightRow("Fitting class", profile.ClassWeight, WeightsChanged));
            Weights.Add(new WeightRow("No disorders", profile.DisorderWeight, WeightsChanged));
        }

        _suspend = false;
        UpdateExplanation();
    }

    partial void OnSelectedRoleChanged(RoleRow? value) => UpdateExplanation();

    [ObservableProperty] public partial string RoleExplanation { get; private set; } = "";

    /// <summary>Restores the profile's starting weights.</summary>
    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void ResetWeights()
    {
        var i = _profiles.FindIndex(p => p.Name == SelectedProfile);
        if (i >= 0)
        {
            _profiles[i] = RoleProfile.Defaults[i];
            OnSelectedProfileChanged(SelectedProfile);
            RefreshRoles();
        }
    }

    private void WeightsChanged()
    {
        if (_suspend)
        {
            return;
        }

        var i = _profiles.FindIndex(p => p.Name == SelectedProfile);
        if (i < 0)
        {
            return;
        }

        var stats = Weights.Take(StatBlock.Count).ToDictionary(w => Enum.Parse<StatKind>(w.Name), w => Math.Max(0, w.Weight));
        _profiles[i] = _profiles[i] with
        {
            StatWeights = stats,
            ClassWeight = Math.Max(0, Weights[StatBlock.Count].Weight),
            DisorderWeight = Math.Max(0, Weights[StatBlock.Count + 1].Weight),
        };
        RefreshRoles();
    }

    private void OnColonyChanged()
    {
        _suspend = true;
        GenerationChoices.Clear();
        ClassChoices.Clear();
        GenerationChoices.Add("Any");
        ClassChoices.Add("Any");
        if (_colony.Colony is { } colony)
        {
            foreach (var g in colony.Cats.Values.Where(c => c.Generation is not null).Select(c => c.Generation!.Value).Distinct().Order())
            {
                GenerationChoices.Add(g.ToString(CultureInfo.InvariantCulture));
            }

            foreach (var c in colony.Cats.Values.Select(c => c.Record.Collar).Distinct().Order(StringComparer.Ordinal))
            {
                ClassChoices.Add(c);
            }
        }

        MinGeneration = MaxGeneration = ClassFilter = "Any";
        _suspend = false;
        Refresh();
    }

    private StatisticsFilter Filter() => new()
    {
        MinGeneration = int.TryParse(MinGeneration, CultureInfo.InvariantCulture, out var lo) ? lo : null,
        MaxGeneration = int.TryParse(MaxGeneration, CultureInfo.InvariantCulture, out var hi) ? hi : null,
        Statuses = StatusFilters.All(f => f.IsChecked) ? null : StatusFilters.Where(f => f.IsChecked).Select(f => (CatStatus)f.Value).ToHashSet(),
        Sexes = SexFilters.All(f => f.IsChecked) ? null : SexFilters.Where(f => f.IsChecked).Select(f => (Sex)f.Value).ToHashSet(),
        Classes = ClassFilter == "Any" ? null : new HashSet<string>([ClassFilter], StringComparer.Ordinal),
    };

    private void Refresh()
    {
        if (_suspend)
        {
            return;
        }

        var colony = _colony.Colony;
        HasColony = colony is not null;
        Overview.Clear();
        Genetics.Clear();
        History.Clear();
        Unavailable.Clear();
        if (colony is null)
        {
            _result = null;
            Roles.Clear();
            return;
        }

        var r = _result = ColonyStatistics.Compute(colony, _colony.Kinship, Filter());
        Covered = $"{r.CatsCovered} of {colony.Cats.Count} cats match the filter.";
        var o = r.Overview;
        string N(double? v, string format = "0.0") => v is { } x ? x.ToString(format, CultureInfo.InvariantCulture) : "unknown";
        void Add(ObservableCollection<KeyValueRow> to, string k, string v) => to.Add(new KeyValueRow(k, v));

        Add(Overview, "Cats", o.Total.ToString(CultureInfo.InvariantCulture));
        Add(Overview, "Living (house + adventure)", $"{o.Living} ({o.InHouse} in the house, {o.OnAdventure} on an adventure)");
        Add(Overview, "Dead / departed / unknown", $"{o.Dead} / {o.Departed} / {o.UnknownWhereabouts}");
        Add(Overview, "Generations", o.Generations.ToString(CultureInfo.InvariantCulture));
        Add(Overview, "Litters", $"{o.Litters} (average size {N(o.AverageLitterSize, "0.00")}; same parents, same birth day)");
        Add(Overview, "Average age of living cats", o.AverageAgeDays is { } age ? $"{age:0.0} days" : "unknown");
        Add(Overview, "Average total base stats", N(o.AverageTotalBaseStats, "0.00"));
        Add(Overview, "Average base stats", string.Join("  ", o.AverageBaseStats.Select(kv => $"{Formatting.StatShort(kv.Key)} {kv.Value:0.00}")));

        Add(Genetics, "Average inbreeding (game value)", r.AverageInbreeding is { } ai ? Formatting.Percent(ai) : "unknown");
        Add(Genetics, "Highest inbreeding", r.HighestInbreeding is { } hi ? $"{Formatting.Percent(hi)} ({r.MostInbredCat})" : "unknown");
        Add(Genetics, "Distinct mutations", $"{r.UniqueMutations} ({r.RareMutations} carried by a single cat)");
        Add(Genetics, "Cats with a disorder", r.CatsWithDisorders.ToString(CultureInfo.InvariantCulture));
        if (r.Diversity is { } d)
        {
            Add(Genetics, "Founders behind the living cats", $"{d.Founders}; effective number {N(d.EffectiveFounders, "0.00")} (1 / Σ founder share²)");
            Add(Genetics, "Gene diversity of the living cats", $"{N(d.GeneDiversity, "0.000")} (1 − mean kinship; 1 = unrelated, lower = more related)");
            Add(Genetics, "Genes from unrecorded parents", Formatting.Percent(d.UnknownAncestryShare));
        }

        Add(History, "Death rate (dead / all cats)", r.DeathRate is { } dr ? Formatting.Percent(dr) : "unknown");
        Add(History, "Average lifespan (deaths in the house)", r.AverageLifespanDays is { } ls ? $"{ls:0.0} days ({r.LifespanSample} cats)" : "no deaths in the house recorded");
        Add(History, "Cats that cleared at least one zone", $"{r.CatsWithClearedZones} (from each cat's cleared-zone flags)");
        foreach (var u in r.Unavailable)
        {
            Unavailable.Add(u);
        }

        ByStatus = r.ByStatus;
        BySex = r.BySex;
        ByClass = r.ByClass;
        ByGeneration = r.ByGeneration;
        StatHistogram = r.StatHistograms.GetValueOrDefault(HistogramStat) ?? [];
        TotalHistogram = r.TotalBaseStatHistogram;
        TotalByGeneration = r.AverageTotalByGeneration;
        MutationFrequency = r.MutationFrequency.Take(15).ToList();
        MutationsPerCat = r.MutationsPerCat;
        MutationsByGeneration = r.MutationsByGeneration;
        InbreedingHistogram = r.InbreedingHistogram;
        InbreedingCategories = r.InbreedingCategories;
        DisorderFrequency = r.DisorderFrequency.Take(15).ToList();
        BirthsPerDay = r.BirthsPerDay;
        DeathsByCause = r.DeathsByCause;
        DeathsByClass = r.DeathsByClass;
        MostProlific = r.MostProlific;
        Bloodlines = r.LargestBloodlines;
        RefreshRoles();
    }

    private void RefreshRoles()
    {
        var keep = SelectedRole?.Id;
        Roles.Clear();
        if (_colony.Colony is not { } colony || _result is null)
        {
            return;
        }

        var filter = _result.Filter;
        var cats = colony.Cats.Values.Where(filter.Matches).ToList();
        var evaluator = new CatEvaluator(cats);
        foreach (var c in cats)
        {
            var scores = evaluator.ScoreAll(c, _profiles);
            var best = scores.MaxBy(s => s.Score)!;
            Roles.Add(new RoleRow(c.Id, c.Name, colony.Catalog.ClassName(c.Record.Collar) ?? c.Record.Collar, Formatting.StatusShort(c.Whereabouts.Status),
                scores.Select(s => s.Score.ToString("0", CultureInfo.InvariantCulture)).ToList(), scores.Select(s => s.Score).ToList(),
                best.Role.Name, ""));
        }

        var sorted = Roles.OrderByDescending(r => r.Values.Max()).ToList();
        Roles.Clear();
        foreach (var r in sorted)
        {
            Roles.Add(r);
        }

        SelectedRole = Roles.FirstOrDefault(r => r.Id == keep) ?? Roles.FirstOrDefault();
        UpdateExplanation();
    }

    private void UpdateExplanation()
    {
        if (_colony.Colony is not { } colony || SelectedRole is not { } row || _result is null || !colony.Cats.TryGetValue(row.Id, out var cat))
        {
            RoleExplanation = "";
            return;
        }

        var evaluator = new CatEvaluator(colony.Cats.Values.Where(_result.Filter.Matches));
        var profile = _profiles.First(p => p.Name == SelectedProfile);
        var s = evaluator.Score(cat, profile);
        RoleExplanation = $"{cat.Name} as {profile.Name}: {s.Score:0} / 100. {s.Explain()}. Stats are base stats plus mutation stat changes, scaled between the lowest and highest cat in the filter.";
    }
}
