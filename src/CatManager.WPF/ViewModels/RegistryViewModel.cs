using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using CatManager.Core.Colony;
using CatManager.Core.Models;
using CatManager.Infrastructure;
using CatManager.WPF.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CatManager.WPF.ViewModels;

/// <summary>A checkable filter option.</summary>
public sealed partial class CheckOption<T>(T value, string label) : ObservableObject
{
    public T Value { get; } = value;
    public string Label { get; } = label;

    [ObservableProperty]
    public partial bool IsChecked { get; set; }
}

/// <summary>A registry column the user can show or hide. Key = the column's SortMemberPath.</summary>
public sealed partial class ColumnOption(string key, string header, bool isVisible) : ObservableObject
{
    public string Key { get; } = key;
    public string Header { get; } = header;

    [ObservableProperty]
    public partial bool IsVisible { get; set; } = isVisible;
}

public sealed record CatChoice(CatId Id, string Label)
{
    /// <summary>Drawn as the game's sex icon after the label; null draws none.</summary>
    public CatManager.Core.Models.Sex? Sex { get; init; }

    public override string ToString() => Label;
}

public sealed record RelationChoice(RelationKind Kind, string Label);

public sealed record TriOption(bool? Value, string Label);

public sealed partial class RegistryViewModel : ObservableObject
{
    private readonly ColonyService _colony;
    private readonly SettingsService _settings;
    private readonly DialogService _dialogs;
    private readonly Action<CatId> _openDetails;
    private readonly Portraits.PortraitService _portraits;
    private int _portraitGeneration;
    private bool _suspendRefresh;

    public RegistryViewModel(ColonyService colony, SettingsService settings, DialogService dialogs, Portraits.PortraitService portraits, Action<CatId> openDetails)
    {
        _portraits = portraits;
        _colony = colony;
        _settings = settings;
        _dialogs = dialogs;
        _openDetails = openDetails;
        RowsView = CollectionViewSource.GetDefaultView(Rows);
        RowsView.Filter = o => o is CatRowViewModel row && Matches(row);

        foreach (var s in Enum.GetValues<Sex>())
        {
            Hook(SexOptions, new CheckOption<Sex>(s, Formatting.Sex(s)));
        }

        foreach (var s in Enum.GetValues<CatStatus>())
        {
            Hook(StatusOptions, new CheckOption<CatStatus>(s, Formatting.StatusShort(s)));
        }

        var hidden = settings.Current.HiddenColumns.ToHashSet(StringComparer.Ordinal);
        foreach (var (key, header) in ColumnDefinitions)
        {
            var col = new ColumnOption(key, header, !hidden.Contains(key));
            col.PropertyChanged += (_, _) => SaveColumns();
            Columns.Add(col);
        }

        foreach (var p in settings.Current.FilterPresets)
        {
            Presets.Add(p);
        }

        _colony.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ColonyService.Colony))
            {
                Rebuild();
            }
        };
        _colony.MetadataChanged += (_, id) =>
        {
            var row = Rows.FirstOrDefault(r => r.Overview.Id == id);
            if (row is not null)
            {
                row.IsFavorite = _colony.IsFavorite(id);
                row.Tags = string.Join(", ", _colony.TagsOf(id));
                Refresh();
            }
        };
        ShowAdvanced = settings.Current.ShowAdvanced;
        settings.Changed += (_, _) => ShowAdvanced = settings.Current.ShowAdvanced;
        if (!ShowAdvanced)
        {
            ShowLivingOnly();
        }

        Rebuild();
    }

    /// <summary>Columns shown without advanced information.</summary>
    public static IReadOnlySet<string> SimpleColumns { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "IsFavorite", "Name", "ClassName", "Sex", "Age", "Strength", "Dexterity", "Constitution", "Intelligence", "Speed", "Charisma", "Luck", "TotalBase",
    };

    /// <summary>All filters and columns; off: a short list of both, and the living cats to start with.</summary>
    [ObservableProperty] public partial bool ShowAdvanced { get; private set; }

    partial void OnShowAdvancedChanged(bool value)
    {
        ClearFilters(); // a filter must not go on working out of sight
        if (!value)
        {
            ShowLivingOnly();
        }
    }

    private void ShowLivingOnly()
    {
        foreach (var o in StatusOptions)
        {
            o.IsChecked = o.Value is CatStatus.InHouse or CatStatus.OnAdventure;
        }
    }

    /// <summary>Column key (SortMemberPath) and header, in display order.</summary>
    public static IReadOnlyList<(string Key, string Header)> ColumnDefinitions { get; } =
    [
        ("IsFavorite", "★"), ("Id", "ID"), ("Name", "Name"), ("ClassName", "Class"), ("Generation", "Gen"), ("Sex", "Sex"),
        ("Status", "Status"), ("Retirement", "Retirement"), ("Room", "Room"), ("Level", "Level"), ("Age", "Age"),
        ("Strength", "STR"), ("Dexterity", "DEX"), ("Constitution", "CON"), ("Intelligence", "INT"),
        ("Speed", "SPD"), ("Charisma", "CHA"), ("Luck", "LCK"), ("TotalBase", "Total"),
        ("MutationCount", "Mutations"), ("DefectCount", "Defects"), ("AbilityCount", "Actives"),
        ("PassiveCount", "Passives"), ("DisorderCount", "Disorders"), ("Inbreeding", "Inbreeding"), ("Tags", "Tags"),
    ];

    public ObservableCollection<CatRowViewModel> Rows { get; } = [];
    public ICollectionView RowsView { get; }
    public ObservableCollection<CheckOption<string>> ClassOptions { get; } = [];
    public ObservableCollection<CheckOption<Sex>> SexOptions { get; } = [];
    public ObservableCollection<CheckOption<CatStatus>> StatusOptions { get; } = [];
    public ObservableCollection<ColumnOption> Columns { get; } = [];
    public ObservableCollection<FilterPreset> Presets { get; } = [];
    public ObservableCollection<CatChoice> CatChoices { get; } = [];
    public ObservableCollection<string> KnownTags { get; } = [];

    public IReadOnlyList<RelationChoice> RelationKinds { get; } =
    [
        new(RelationKind.AncestorOf, "Ancestors of"), new(RelationKind.DescendantOf, "Descendants of"),
        new(RelationKind.ParentOf, "Parents of"), new(RelationKind.ChildOf, "Children of"),
    ];

    public static IReadOnlyList<TriOption> TriStates { get; } = [new(null, "Any"), new(true, "Yes"), new(false, "No")];

    [ObservableProperty] public partial CatRowViewModel? SelectedRow { get; set; }
    [ObservableProperty] public partial string ShownText { get; private set; } = "";
    [ObservableProperty] public partial bool FiltersExpanded { get; set; } = true;

    [ObservableProperty] public partial string? NameText { get; set; }
    [ObservableProperty] public partial int? MinGeneration { get; set; }
    [ObservableProperty] public partial int? MaxGeneration { get; set; }
    [ObservableProperty] public partial int? MinStr { get; set; }
    [ObservableProperty] public partial int? MinDex { get; set; }
    [ObservableProperty] public partial int? MinCon { get; set; }
    [ObservableProperty] public partial int? MinInt { get; set; }
    [ObservableProperty] public partial int? MinSpd { get; set; }
    [ObservableProperty] public partial int? MinCha { get; set; }
    [ObservableProperty] public partial int? MinLck { get; set; }
    [ObservableProperty] public partial int? MinTotal { get; set; }
    [ObservableProperty] public partial double? MinInbreedingPercent { get; set; }
    [ObservableProperty] public partial double? MaxInbreedingPercent { get; set; }
    [ObservableProperty] public partial TriOption MutationChoice { get; set; } = TriStates[0];
    [ObservableProperty] public partial TriOption DisorderChoice { get; set; } = TriStates[0];
    [ObservableProperty] public partial string? MutationText { get; set; }
    [ObservableProperty] public partial string? DisorderText { get; set; }
    [ObservableProperty] public partial string? AbilityText { get; set; }
    [ObservableProperty] public partial string? PassiveText { get; set; }
    [ObservableProperty] public partial RelationChoice? RelationKindChoice { get; set; }
    [ObservableProperty] public partial CatChoice? RelationCat { get; set; }
    [ObservableProperty] public partial bool FavoritesOnly { get; set; }
    [ObservableProperty] public partial string? TagText { get; set; }
    [ObservableProperty] public partial FilterPreset? SelectedPreset { get; set; }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPropertyChanged(e);
        if (e.PropertyName is not (nameof(SelectedRow) or nameof(ShownText) or nameof(FiltersExpanded) or nameof(SelectedPreset)))
        {
            Refresh();
        }

        if (e.PropertyName == nameof(SelectedPreset) && SelectedPreset is { } p)
        {
            ApplyCriteria(p.Criteria);
        }
    }

    public CatFilterCriteria BuildCriteria()
    {
        var mins = new Dictionary<StatKind, int>();
        void Min(StatKind k, int? v)
        {
            if (v is { } x)
            {
                mins[k] = x;
            }
        }

        Min(StatKind.Strength, MinStr);
        Min(StatKind.Dexterity, MinDex);
        Min(StatKind.Constitution, MinCon);
        Min(StatKind.Intelligence, MinInt);
        Min(StatKind.Speed, MinSpd);
        Min(StatKind.Charisma, MinCha);
        Min(StatKind.Luck, MinLck);
        return new CatFilterCriteria
        {
            NameContains = NameText,
            Classes = Checked(ClassOptions),
            Sexes = Checked(SexOptions),
            Statuses = Checked(StatusOptions),
            MinGeneration = MinGeneration,
            MaxGeneration = MaxGeneration,
            MinBaseStats = mins.Count > 0 ? mins : null,
            MinTotalBaseStats = MinTotal,
            MinInbreeding = MinInbreedingPercent / 100,
            MaxInbreeding = MaxInbreedingPercent / 100,
            HasMutation = MutationChoice.Value,
            HasDisorder = DisorderChoice.Value,
            MutationContains = MutationText,
            DisorderContains = DisorderText,
            AbilityContains = AbilityText,
            PassiveContains = PassiveText,
            Relation = RelationKindChoice is { } rk && RelationCat is { } rc ? new CatRelationFilter(rk.Kind, rc.Id) : null,
            FavoritesOnly = FavoritesOnly,
            Tag = TagText,
        };
    }

    private void ApplyCriteria(CatFilterCriteria c)
    {
        _suspendRefresh = true;
        try
        {
            NameText = c.NameContains;
            foreach (var o in ClassOptions)
            {
                o.IsChecked = c.Classes?.Contains(o.Value) == true;
            }

            foreach (var o in SexOptions)
            {
                o.IsChecked = c.Sexes?.Contains(o.Value) == true;
            }

            foreach (var o in StatusOptions)
            {
                o.IsChecked = c.Statuses?.Contains(o.Value) == true;
            }

            MinGeneration = c.MinGeneration;
            MaxGeneration = c.MaxGeneration;
            int? M(StatKind k) => c.MinBaseStats is { } d && d.TryGetValue(k, out var v) ? v : null;
            MinStr = M(StatKind.Strength);
            MinDex = M(StatKind.Dexterity);
            MinCon = M(StatKind.Constitution);
            MinInt = M(StatKind.Intelligence);
            MinSpd = M(StatKind.Speed);
            MinCha = M(StatKind.Charisma);
            MinLck = M(StatKind.Luck);
            MinTotal = c.MinTotalBaseStats;
            MinInbreedingPercent = c.MinInbreeding * 100;
            MaxInbreedingPercent = c.MaxInbreeding * 100;
            MutationChoice = TriStates.First(t => t.Value == c.HasMutation);
            DisorderChoice = TriStates.First(t => t.Value == c.HasDisorder);
            MutationText = c.MutationContains;
            DisorderText = c.DisorderContains;
            AbilityText = c.AbilityContains;
            PassiveText = c.PassiveContains;
            RelationKindChoice = c.Relation is { } r ? RelationKinds.FirstOrDefault(k => k.Kind == r.Kind) : null;
            RelationCat = c.Relation is { } r2 ? CatChoices.FirstOrDefault(x => x.Id == r2.Cat) : null;
            FavoritesOnly = c.FavoritesOnly;
            TagText = c.Tag;
        }
        finally
        {
            _suspendRefresh = false;
        }

        Refresh();
    }

    public event EventHandler? SearchFocusRequested;

    public void RequestSearchFocus() => SearchFocusRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void ClearFilters()
    {
        SelectedPreset = null;
        ApplyCriteria(CatFilterCriteria.None);
    }

    [RelayCommand]
    private void SavePreset()
    {
        var name = _dialogs.AskText("Save filter preset", "Name of the preset:");
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        var existing = Presets.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            Presets.Remove(existing);
        }

        var preset = new FilterPreset(name.Trim(), BuildCriteria());
        Presets.Add(preset);
        _settings.Update(s => s with { FilterPresets = Presets.ToList() });
    }

    [RelayCommand]
    private void DeletePreset()
    {
        if (SelectedPreset is { } p)
        {
            Presets.Remove(p);
            SelectedPreset = null;
            _settings.Update(s => s with { FilterPresets = Presets.ToList() });
        }
    }

    [RelayCommand]
    private void OpenDetails(CatRowViewModel? row)
    {
        if ((row ?? SelectedRow) is { } r)
        {
            _openDetails(r.Overview.Id);
        }
    }

    [RelayCommand]
    private async Task ToggleFavorite(CatRowViewModel? row)
    {
        if ((row ?? SelectedRow) is { } r)
        {
            var m = _colony.MetadataOf(r.Overview.Id);
            await _colony.UpdateMetadataAsync(m with { IsFavorite = !m.IsFavorite });
        }
    }

    [RelayCommand]
    private void ShowAllColumns()
    {
        foreach (var c in Columns)
        {
            c.IsVisible = true;
        }
    }

    private void Rebuild()
    {
        _suspendRefresh = true;
        try
        {
            Rows.Clear();
            CatChoices.Clear();
            var colony = _colony.Colony;
            if (colony is not null)
            {
                foreach (var cat in colony.Cats.Values.OrderBy(c => c.Id))
                {
                    Rows.Add(new CatRowViewModel(cat, colony.Catalog, _colony.IsFavorite(cat.Id), _colony.TagsOf(cat.Id)));
                    CatChoices.Add(new CatChoice(cat.Id, $"{cat.Name} (#{cat.Id})") { Sex = cat.Record.Sex });
                }

                var checkedClasses = Checked(ClassOptions) ?? new HashSet<string>();
                ClassOptions.Clear();
                foreach (var cls in colony.Cats.Values.Select(c => c.Record.Collar).Distinct().Order(StringComparer.Ordinal))
                {
                    Hook(ClassOptions, new CheckOption<string>(cls, colony.Catalog.ClassName(cls) ?? cls) { IsChecked = checkedClasses.Contains(cls) });
                }
            }

            _ = LoadPortraitsAsync(Rows.ToList(), ++_portraitGeneration);

            KnownTags.Clear();
            foreach (var t in _colony.AllTags)
            {
                KnownTags.Add(t);
            }
        }
        finally
        {
            _suspendRefresh = false;
        }

        Refresh();
    }

    /// <summary>Draws the face of every row in the background; a newer reload cancels older work.</summary>
    private async Task LoadPortraitsAsync(List<CatRowViewModel> rows, int generation)
    {
        foreach (var row in rows)
        {
            if (generation != _portraitGeneration)
            {
                return;
            }

            row.Portrait = await _portraits.GetAsync(row.Overview, wholeBody: false);
        }
    }

    private void Refresh()
    {
        if (_suspendRefresh)
        {
            return;
        }

        _criteria = BuildCriteria();
        RowsView.Refresh();
        var shown = RowsView.Cast<object>().Count();
        ShownText = Rows.Count == 0 ? "No save loaded" : $"Showing {shown} of {Rows.Count} cats";
    }

    private CatFilterCriteria _criteria = CatFilterCriteria.None;

    private bool Matches(CatRowViewModel row) =>
        _colony.Colony is { } colony && CatFilter.Matches(row.Overview, _criteria, colony, _colony);

    private void Hook<T>(ObservableCollection<CheckOption<T>> list, CheckOption<T> option)
    {
        option.PropertyChanged += (_, _) => Refresh();
        list.Add(option);
    }

    private static HashSet<T>? Checked<T>(IEnumerable<CheckOption<T>> options)
    {
        var set = options.Where(o => o.IsChecked).Select(o => o.Value).ToHashSet();
        return set.Count == 0 ? null : set;
    }

    private void SaveColumns() =>
        _settings.Update(s => s with { HiddenColumns = Columns.Where(c => !c.IsVisible).Select(c => c.Key).ToList() });
}
