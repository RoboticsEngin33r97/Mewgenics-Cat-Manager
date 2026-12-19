using System.Collections.ObjectModel;
using CatManager.Core.Models;
using CatManager.SaveParser.Discovery;
using CatManager.WPF.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CatManager.WPF.ViewModels;

public sealed record SaveChoice(string Path, string Label);

public sealed partial class MainViewModel : ObservableObject
{
    private readonly ColonyService _colony;
    private readonly SettingsService _settings;
    private readonly DialogService _dialogs;
    private readonly SaveWatcher _watcher;
    private readonly Dictionary<string, object> _pages;
    private readonly Portraits.PortraitService _pictures;
    private readonly Random _rng = new();

    public MainViewModel(ColonyService colony, SettingsService settings, DialogService dialogs, SaveWatcher watcher,
        Portraits.PortraitService portraits, DashboardViewModel dashboard, CatDetailsViewModel details, FamilyTreeViewModel tree,
        GeneticAnalysisViewModel genetics, BreedingPlannerViewModel breeding, PairRankingViewModel ranking,
        ClassAdvisorViewModel classAdvisor, ColonyStatisticsViewModel statistics, SettingsViewModel settingsPage, RadioViewModel radio,
        PhotoStudioViewModel photos, LifecycleViewModel lifecycle, KeepOrGiveViewModel keepOrGive, TeamBuilderViewModel team)
    {
        _colony = colony;
        _settings = settings;
        _dialogs = dialogs;
        _watcher = watcher;
        _pictures = portraits;
        ClassColours = settings.Current.ClassColours;
        ShowItems = settings.Current.ShowItems;
        lifecycle.DetailsRequested += (_, id) => OpenDetails(id);
        details.LifeRequested += (_, id) =>
        {
            lifecycle.ShowCat(id);
            SelectedNav = NavItems!.First(n => n.Key == "life");
        };
        Details = details;
        Radio = radio;
        Registry = new RegistryViewModel(colony, settings, dialogs, portraits, OpenDetails);
        details.NavigateRequested += (_, id) => OpenDetails(id);
        details.ShowTreeRequested += (_, id) => OpenTree(id);
        Tree = tree;
        tree.DetailsRequested += (_, id) => OpenDetails(id);
        genetics.TreeRequested += (_, id) => OpenTree(id);
        Breeding = breeding;
        tree.BreedingRequested += (_, pair) => OpenBreeding(pair.A, pair.B);
        ranking.PlannerRequested += (_, pair) => OpenBreeding(pair.A, pair.B);
        classAdvisor.PlannerRequested += (_, pair) => OpenBreeding(pair.A, pair.B);
        classAdvisor.DetailsRequested += (_, id) => OpenDetails(id);
        keepOrGive.DetailsRequested += (_, id) => OpenDetails(id);
        team.DetailsRequested += (_, id) => OpenDetails(id);
        details.PhotoRequested += (_, id) =>
        {
            photos.ShowPortrait(id);
            SelectedNav = NavItems!.First(n => n.Key == "photo");
        };

        _pages = new Dictionary<string, object>
        {
            ["dashboard"] = dashboard,
            ["registry"] = Registry,
            ["details"] = details,
            ["tree"] = tree,
            ["breeding"] = breeding,
            ["ranking"] = ranking,
            ["class"] = classAdvisor,
            ["team"] = team,
            ["keep"] = keepOrGive,
            ["genetics"] = genetics,
            ["stats"] = statistics,
            ["photo"] = photos,
            ["life"] = lifecycle,
            ["settings"] = settingsPage,
        };

        NavItems =
        [
            new("dashboard", "Dashboard", "\uE80F", "Ctrl+1"),
            new("registry", "Cat Registry", "\uE8FD", "Ctrl+2"),
            new("details", "Cat Details", "\uE77B", "Ctrl+3"),
            new("tree", "Family Tree", "\uE8D4", "Ctrl+4"),
            new("breeding", "Breeding Planner", "\uE8C9", "Ctrl+5"),
            new("ranking", "Pair Ranking", "\uE8CB", "Ctrl+6"),
            new("class", "Class Advisor", "\uE734", "Ctrl+7"),
            new("team", "Team Builder", "\uE716", "Ctrl+T"),
            new("keep", "Keep or Give Away", "\uE8F7", "Ctrl+G"),
            new("genetics", "Genetic Analysis", "\uE9D9", "Ctrl+8"),
            new("stats", "Colony Statistics", "\uE9D2", "Ctrl+9"),
            new("photo", "Photo Studio", "\uE722", "Ctrl+P"),
            new("life", "Life Cycle", "\uE823", "Ctrl+L"),
            new("settings", "Settings", "\uE713", "Ctrl+0"),
        ];
        SelectedNav = NavItems[0];

        _colony.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(ColonyService.SavePath) or nameof(ColonyService.Colony) or nameof(ColonyService.IsLoading) or nameof(ColonyService.LoadError) or nameof(ColonyService.MetadataError))
            {
                if (e.PropertyName == nameof(ColonyService.Colony))
                {
                    _ = NewMascotAsync();
                }

                OnPropertyChanged(nameof(IsLoading));
                OnPropertyChanged(nameof(LoadError));
                OnPropertyChanged(nameof(MetadataError));
                UpdateTitle();
            }
        };
        _watcher.Changed += (_, _) => SaveChangedOnDisk = true;
        UpdateTitle();
    }

    public IReadOnlyList<NavItem> NavItems { get; }
    public RegistryViewModel Registry { get; }
    public CatDetailsViewModel Details { get; }
    public FamilyTreeViewModel Tree { get; }

    public BreedingPlannerViewModel Breeding { get; }

    /// <summary>The radio bar at the bottom of the window.</summary>
    public RadioViewModel Radio { get; }
    public ObservableCollection<SaveChoice> DiscoveredSaves { get; } = [];

    public bool IsLoading => _colony.IsLoading;
    public string? LoadError => _colony.LoadError;
    public string? MetadataError => _colony.MetadataError;

    [ObservableProperty] public partial NavItem SelectedNav { get; set; }
    [ObservableProperty] public partial object? CurrentPage { get; private set; }
    [ObservableProperty] public partial string WindowTitle { get; private set; } = "Mewgenics Cat Manager";
    [ObservableProperty] public partial string SaveText { get; private set; } = "";
    [ObservableProperty] public partial bool SaveChangedOnDisk { get; private set; }
    [ObservableProperty] public partial bool HasSave { get; private set; }

    partial void OnSelectedNavChanged(NavItem value) => CurrentPage = _pages[value.Key];

    /// <summary>True: cats are drawn in their class colours; false: in their own (standard) colours.</summary>
    [ObservableProperty] public partial bool ClassColours { get; set; }

    /// <summary>The cat in the corner of the side bar: a random cat of the colony, picked anew on every load.</summary>
    [ObservableProperty] public partial CatAppearance? MascotAppearance { get; private set; }
    [ObservableProperty] public partial System.Windows.Media.ImageSource? Mascot { get; private set; }
    [ObservableProperty] public partial string MascotName { get; private set; } = "";

    /// <summary>True: cats are drawn with the items they wear.</summary>
    [ObservableProperty] public partial bool ShowItems { get; set; }

    partial void OnShowItemsChanged(bool value)
    {
        if (_settings.Current.ShowItems != value)
        {
            _settings.Update(s => s with { ShowItems = value });
            _colony.Refresh();
        }
    }

    partial void OnClassColoursChanged(bool value)
    {
        if (_settings.Current.ClassColours != value)
        {
            _settings.Update(s => s with { ClassColours = value });
            _colony.Refresh();
        }
    }

    /// <summary>Picks another random cat for the corner.</summary>
    [RelayCommand]
    private async Task NewMascotAsync()
    {
        var colony = _colony.Colony;
        if (colony is null || colony.Cats.Count == 0)
        {
            Mascot = null;
            MascotAppearance = null;
            MascotName = "";
            return;
        }

        var cats = colony.Cats.Values.ToList();
        var cat = cats[_rng.Next(cats.Count)];
        MascotName = cat.Name;
        MascotAppearance = Portraits.CatColours.Of(cat.Record);
        Mascot = await _pictures.GetAsync(MascotAppearance, wholeBody: false);
    }

    /// <summary>On start: discover saves and reopen the last one (or the newest found).</summary>
    public async Task InitializeAsync()
    {
        var report = await Task.Run(SaveLocator.Discover);
        DiscoveredSaves.Clear();
        foreach (var s in report.Saves)
        {
            DiscoveredSaves.Add(new SaveChoice(s.Path, $"{Path.GetFileName(s.Path)} – {s.AccountName ?? s.SteamId} ({s.LastWriteUtc.LocalDateTime:g})"));
        }

        var last = _settings.Current.LastSavePath;
        var start = last is not null && File.Exists(last) ? last : report.Saves.FirstOrDefault(s => !s.IsTest)?.Path;
        if (start is not null)
        {
            await LoadAsync(start);
        }
        else
        {
            SelectedNav = NavItems[0];
        }
    }

    [RelayCommand]
    private async Task OpenFile()
    {
        var dir = _colony.SavePath is { } p ? Path.GetDirectoryName(p) : (SaveLocator.SaveRoots() is { Count: > 0 } roots ? roots[0] : null);
        if (_dialogs.PickSaveFile(dir) is { } file)
        {
            await LoadAsync(file);
        }
    }

    [RelayCommand]
    private async Task OpenDiscovered(SaveChoice? choice)
    {
        if (choice is not null)
        {
            await LoadAsync(choice.Path);
        }
    }

    [RelayCommand]
    private async Task Reload()
    {
        if (_colony.SavePath is { } path)
        {
            await LoadAsync(path);
        }
    }

    [RelayCommand]
    private void DismissReload() => SaveChangedOnDisk = false;

    [RelayCommand]
    private void Navigate(string? key)
    {
        if (NavItems.FirstOrDefault(n => n.Key == key) is { } item)
        {
            SelectedNav = item;
        }
    }

    [RelayCommand]
    private void FocusSearch()
    {
        SelectedNav = NavItems[1];
        Registry.RequestSearchFocus();
    }

    private async Task LoadAsync(string path)
    {
        SaveChangedOnDisk = false;
        var keepCat = Details.CurrentId;
        if (await _colony.LoadAsync(path))
        {
            _watcher.Watch(path);
            Details.Show(keepCat);
            if (SelectedNav.Key == "settings")
            {
                SelectedNav = NavItems[0];
            }
        }
    }

    private void OpenTree(CatId id)
    {
        Tree.ShowCat(id);
        SelectedNav = NavItems[3];
    }

    private void OpenBreeding(CatId a, CatId b)
    {
        Breeding.SetParents(a, b);
        SelectedNav = NavItems[4];
    }

    private void OpenDetails(CatId id)
    {
        Details.Show(id);
        SelectedNav = NavItems[2];
    }

    private void UpdateTitle()
    {
        HasSave = _colony.Colony is not null;
        if (_colony.Colony is { } c && _colony.SavePath is { } path)
        {
            SaveText = $"{Path.GetFileName(path)} · day {c.Snapshot.CurrentDay?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "?"} · {c.Cats.Count} cats · read {c.Snapshot.ReadAtUtc.LocalDateTime:T}";
            WindowTitle = $"Mewgenics Cat Manager – {Path.GetFileName(path)}";
        }
        else
        {
            SaveText = _colony.IsLoading
                ? _settings.Current.Humor ? Analytics.ColonyHumor.LoadingLines[Random.Shared.Next(Analytics.ColonyHumor.LoadingLines.Count)] : "Loading…"
                : "No save loaded";
            WindowTitle = "Mewgenics Cat Manager";
        }
    }
}
