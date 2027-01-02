using System.Collections.ObjectModel;
using CatManager.Analytics;
using CatManager.Core.Colony;
using CatManager.Core.Models;
using CatManager.WPF.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CatManager.WPF.ViewModels;

/// <summary>One inherited stat of a cat, as a small column.</summary>
public sealed record StatChip(string Name, int Value);

/// <summary>A cat on the Today page: its stats, one line of advice, and the reasons when it is opened.</summary>
public sealed partial class TodayCat(CatAdvice a) : ObservableObject
{
    public CatId Id { get; } = a.Cat.Id;
    public string Name { get; } = a.Cat.Name;
    public Sex? Sex { get; } = a.Cat.Record.Sex;
    public IReadOnlyList<StatChip> Stats { get; } = [.. Enum.GetValues<StatKind>().Select(k => new StatChip(ClassProfile.Abbreviation(k), a.Cat.Record.Stats.Heritable[k]))];
    public int Total { get; } = a.Keep.Total;
    public string Advice { get; } = a.Advice;
    public string? Label { get; } = a.Label;
    public IReadOnlyList<PairReason> Reasons { get; } = a.Keep.Reasons;

    /// <summary>The next best partners, e.g. "Good partners: Vianco (up to 45), Nephilim (up to 45, 15% risk)."</summary>
    public string Partners { get; } = TodaySheet.Partners(a);

    /// <summary>The reasons are shown.</summary>
    [ObservableProperty] public partial bool IsOpen { get; set; }

    [RelayCommand]
    private void Toggle() => IsOpen = !IsOpen;
}

/// <summary>A heading with the cats it is about. An empty list shows <paramref name="Note"/> alone.</summary>
public sealed record TodayGroup(string Title, string Note, bool IsWarning, IReadOnlyList<TodayCat> Cats);

/// <summary>The start page: the day's advice from <see cref="DayAdvisor"/>, one line for each cat.</summary>
public sealed partial class TodayViewModel : ObservableObject
{
    private readonly ColonyService _colony;
    private readonly SettingsService _settings;
    private object _wishes;
    private bool _loading;

    public TodayViewModel(ColonyService colony, SettingsService settings)
    {
        _colony = colony;
        _settings = settings;
        _wishes = Wishes;
        Goal = Goals.First(g => g.Kind == settings.Current.Goal);
        _colony.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ColonyService.Colony))
            {
                Refresh();
            }
        };
        _colony.MetadataChanged += (_, _) => Refresh();
        _settings.Changed += (_, _) =>
        {
            if (!_wishes.Equals(Wishes))
            {
                _wishes = Wishes;
                Refresh();
            }
        };
        Refresh();
    }

    public event EventHandler<CatId>? DetailsRequested;

    [ObservableProperty] public partial bool HasColony { get; private set; }
    [ObservableProperty] public partial string Title { get; private set; } = "Today";
    [ObservableProperty] public partial string Status { get; private set; } = "";
    [ObservableProperty] public partial DayHeadline? Headline { get; private set; }
    [ObservableProperty] public partial IReadOnlyList<TodayGroup> Groups { get; private set; } = [];

    public IReadOnlyList<GoalChoice> Goals { get; } = TodaySheet.Goals;

    /// <summary>What the player breeds for.</summary>
    [ObservableProperty] public partial GoalChoice? Goal { get; set; }

    /// <summary>The classes the player wants a good cat for.</summary>
    public ObservableCollection<CheckOption<string>> Classes { get; } = [];

    /// <summary>"Goal: strong all-round cats. Classes: Cleric and Tank."</summary>
    [ObservableProperty] public partial string GoalText { get; private set; } = "";

    /// <summary>How close the cats are to 7 in every stat; empty for the other goals.</summary>
    [ObservableProperty] public partial string Progress { get; private set; } = "";

    partial void OnGoalChanged(GoalChoice? value)
    {
        if (value is not null)
        {
            _settings.Update(s => s with { Goal = value.Kind });
        }
    }

    private object Wishes => (_settings.Current.TeamClasses, _settings.Current.TeamDifficulty,
        _settings.Current.TeamKeepBestPairs, _settings.Current.TeamWeighAbilities, AdviceGoal.Key(_settings.Current));

    /// <summary>One check box for each class the game data knows.</summary>
    private void LoadClasses(ColonyModel colony, IReadOnlyList<string> wanted)
    {
        var all = colony.Catalog.Classes.Where(c => !ClassAdvisor.IsCollarless(c.Id)).OrderBy(c => c.Advanced).ThenBy(c => c.Name, StringComparer.CurrentCulture).ToList();
        if (Classes.Select(c => c.Value).SequenceEqual(all.Select(c => c.Id)))
        {
            return;
        }

        _loading = true;
        Classes.Clear();
        foreach (var c in all)
        {
            var option = new CheckOption<string>(c.Id, c.Name) { IsChecked = wanted.Contains(c.Id, StringComparer.OrdinalIgnoreCase) };
            option.PropertyChanged += (_, _) =>
            {
                if (!_loading)
                {
                    _settings.Update(s => s with { WantedClasses = [.. Classes.Where(x => x.IsChecked).Select(x => x.Value)] });
                }
            };
            Classes.Add(option);
        }

        _loading = false;
    }

    [RelayCommand]
    private void OpenDetails(TodayCat? cat)
    {
        if (cat is not null)
        {
            DetailsRequested?.Invoke(this, cat.Id);
        }
    }

    private void Refresh()
    {
        var colony = _colony.Colony;
        HasColony = colony is not null;
        if (colony is null)
        {
            Title = "Today";
            Status = "";
            Headline = null;
            Groups = [];
            Classes.Clear();
            GoalText = "";
            Progress = "";
            return;
        }

        var open = Groups.SelectMany(g => g.Cats).Where(c => c.IsOpen).Select(c => c.Id).ToHashSet();
        var s = _settings.Current;
        var goal = AdviceGoal.Of(s, colony.Catalog);
        LoadClasses(colony, goal.Classes);
        var sheet = TodaySheet.Of(colony, _colony.Kinship, _colony.IsFavorite, new DayWishes(
            s.TeamClasses?.ToHashSet(StringComparer.OrdinalIgnoreCase), colony.Catalog.Difficulties.FirstOrDefault(d => d.Level == s.TeamDifficulty),
            s.TeamKeepBestPairs, s.CatsToKeep, s.TeamWeighAbilities) { Goal = goal });
        Title = sheet.Title;
        Status = string.Join("   ·   ", sheet.Status);
        Headline = sheet.Headline;
        GoalText = sheet.GoalText;
        Progress = sheet.Progress;
        Groups = [.. sheet.Parts.Select(p => new TodayGroup(p.Title, p.Note, p.IsWarning, [.. p.Cats.Select(c => new TodayCat(c) { IsOpen = open.Contains(c.Cat.Id) })]))];
    }
}
