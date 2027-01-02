using System.Collections.ObjectModel;
using System.Globalization;
using CatManager.Analytics;
using CatManager.Core.GameData;
using CatManager.Core.Models;
using CatManager.WPF.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CatManager.WPF.ViewModels;

/// <summary>A class the player may or may not have unlocked.</summary>
public sealed partial class TeamClassChoice(string id, string name, bool advanced, bool isChecked, Action changed) : ObservableObject
{
    public string Id { get; } = id;
    public string Name { get; } = name;
    public bool Advanced { get; } = advanced;

    [ObservableProperty] public partial bool IsChecked { get; set; } = isChecked;

    partial void OnIsCheckedChanged(bool value) => changed();
}

/// <summary>One cat in a suggested team.</summary>
public sealed record TeamMemberRow(CatId Id, string Name, string ClassId, string ClassName, string Score, string Rank, string Stats,
    IReadOnlyList<PairReason> Notes)
{
    public Sex? Sex { get; init; }
}

/// <summary>One retired cat suggested for (or held back from) a House Boss fight.</summary>
public sealed record HouseDefenderRow(CatId Id, string Name, string ClassId, string ClassName, string Score, string Rank, string Stats,
    IReadOnlyList<PairReason> Notes)
{
    public Sex? Sex { get; init; }
}

/// <summary>A suggested team.</summary>
public sealed record TeamCard(string Title, string Summary, IReadOnlyList<TeamMemberRow> Members, IReadOnlyList<PairReason> Answers, IReadOnlyList<PairReason> Warnings)
{
    public bool HasAnswers => Answers.Count > 0;
}

/// <summary>
/// Team Builder: the team for the next adventure and the class each cat should take, from the collarless cats in the
/// house. Which classes are unlocked is not read from the save: the player ticks them (remembered).
/// </summary>
public sealed partial class TeamBuilderViewModel : ObservableObject
{
    private readonly ColonyService _colony;
    private readonly SettingsService _settings;
    private IReadOnlySet<CatId> _breeders = new HashSet<CatId>();
    private IReadOnlySet<CatId> _keepHome = new HashSet<CatId>();
    private bool _loading;

    public TeamBuilderViewModel(ColonyService colony, SettingsService settings)
    {
        _colony = colony;
        _settings = settings;
        PathGuide = new PathGuideViewModel(settings);
        SelectedTab = settings.Current.TeamBuilderTab is "PathGuide" or "HouseBoss" ? settings.Current.TeamBuilderTab : "Adventure";
        Size = Math.Clamp(settings.Current.TeamSize, 1, TeamPlanner.MaxTeamSize);
        LeaveBreeders = settings.Current.TeamKeepBestPairs;
        TeamWeighAbilities = settings.Current.TeamWeighAbilities;
        WeighAbilities = settings.Current.HouseWeighAbilities;
        _loading = true;
        RebuildBossChoices();
        _loading = false;
        _colony.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ColonyService.Colony))
            {
                Load();
            }
        };
        _colony.MetadataChanged += (_, _) => Load();
        var key = AdviceGoal.Key(_settings.Current);
        _settings.Changed += (_, _) =>
        {
            if (AdviceGoal.Key(_settings.Current) != key)
            {
                key = AdviceGoal.Key(_settings.Current);
                Load(); // other cats stay home
            }
        };
        Load();
    }

    public event EventHandler<CatId>? DetailsRequested;

    /// <summary>The Path Guide tab: a route on the game's map and the team for it.</summary>
    public PathGuideViewModel PathGuide { get; }

    /// <summary>The open tab: Adventure, PathGuide or HouseBoss (remembered).</summary>
    [ObservableProperty] public partial string SelectedTab { get; set; }

    partial void OnSelectedTabChanged(string value) => _settings.Update(s => s with { TeamBuilderTab = value });

    /// <summary>The House Boss tab warns (a boss is announced in the save).</summary>
    public bool BossWarning => Urgency != "None";

    /// <summary>The House Boss tab header: "House Boss" with the days left while a boss is coming.</summary>
    public string BossTabText => Urgency switch
    {
        "Due" => "House Boss · HERE",
        "Soon" or "Coming" => Schedule.DaysLeft is { } d ? Inv($"House Boss · {d} day{(d == 1 ? "" : "s")}") : "House Boss · coming",
        _ => "House Boss",
    };

    public IReadOnlyList<int> Sizes { get; } = [1, 2, 3, 4];
    public ObservableCollection<TeamClassChoice> Classes { get; } = [];
    public ObservableCollection<TeamCard> Teams { get; } = [];

    [ObservableProperty] public partial int Size { get; set; }

    /// <summary>The game's difficulties; empty without game data.</summary>
    public ObservableCollection<DifficultyInfo> Difficulties { get; } = [];

    /// <summary>The difficulty the adventure is played on (remembered); null without game data.</summary>
    [ObservableProperty] public partial DifficultyInfo? SelectedDifficulty { get; set; }

    partial void OnSelectedDifficultyChanged(DifficultyInfo? value)
    {
        if (!_loading && value is not null)
        {
            _settings.Update(s => s with { TeamDifficulty = value.Level });
            Compute();
        }
    }

    /// <summary>Leave the cats Keep or Give Away suggests keeping for breeding at home.</summary>
    [ObservableProperty] public partial bool LeaveBreeders { get; set; }

    /// <summary>Team: weigh each cat's own abilities and passives when choosing its class (true) or stats alone.</summary>
    [ObservableProperty] public partial bool TeamWeighAbilities { get; set; }

    partial void OnTeamWeighAbilitiesChanged(bool value)
    {
        _settings.Update(s => s with { TeamWeighAbilities = value });
        Compute();
    }

    [ObservableProperty] public partial string Summary { get; private set; } = "";

    /// <summary>The House Boss team card's choices: "Any boss", then every fight; the coming one is marked.</summary>
    public ObservableCollection<BossChoice> Bosses { get; } = [];

    /// <summary>The choice the House Boss team card shows: the coming boss unless the user picks another.</summary>
    [ObservableProperty] public partial BossChoice? SelectedChoice { get; set; }

    partial void OnSelectedChoiceChanged(BossChoice? value)
    {
        if (value is null)
        {
            return;
        }

        _settings.Update(s => s with { HouseBoss = value.Profile.Id });
        OnPropertyChanged(nameof(SelectedBoss));
        Compute();
    }

    /// <summary>The boss the team card weighs against (<see cref="HouseBosses.Any"/> for none in particular).</summary>
    public HouseBossProfile? SelectedBoss
    {
        get => SelectedChoice?.Profile;
        set => SelectedChoice = Bosses.FirstOrDefault(c => c.Profile.Id == value?.Id) ?? SelectedChoice;
    }

    /// <summary>The team card's title, e.g. "Who to send against Guillotina".</summary>
    [ObservableProperty] public partial string TeamTitle { get; private set; } = "";

    /// <summary>How the team card relates to the coming boss, e.g. "This is the coming boss…".</summary>
    [ObservableProperty] public partial string TeamStatus { get; private set; } = "";

    /// <summary>The team card shows the coming boss.</summary>
    [ObservableProperty] public partial bool ComingBossSelected { get; private set; }

    /// <summary>The team card describes the boss itself (portrait, what it does): not when the warning above already does, nor for "Any boss".</summary>
    [ObservableProperty] public partial bool ShowBossDetails { get; private set; }

    /// <summary>A real boss is chosen (not "Any boss"): its counters can be listed.</summary>
    [ObservableProperty] public partial bool BossChosen { get; private set; }

    /// <summary>The warning card's last line, pointing at the team card below (and saying when it shows another boss).</summary>
    [ObservableProperty] public partial string WarningPointer { get; private set; } = "";

    /// <summary>"Back to Guillotina": the button that returns the team card to the coming boss.</summary>
    [ObservableProperty] public partial string BackToComingText { get; private set; } = "";

    private void RebuildBossChoices()
    {
        var keep = SelectedChoice?.Profile.Id ?? _settings.Current.HouseBoss;
        var comingId = Schedule.Boss?.Id;
        Bosses.Clear();
        Bosses.Add(new BossChoice(HouseBosses.Any, "Any boss", "strongest team, no boss-specific weighing"));
        foreach (var b in HouseBosses.All)
        {
            Bosses.Add(new BossChoice(b, b.Name, b.Id == comingId ? "COMING · " + Schedule.When : Inv($"act {b.Act}")) { IsComing = b.Id == comingId });
        }

        SelectedChoice = Bosses.FirstOrDefault(c => c.Profile.Id == keep) ?? Bosses[1];
    }

    /// <summary>The boss the save says is coming, and when (HouseBossSchedule).</summary>
    [ObservableProperty] public partial HouseBossSchedule Schedule { get; private set; } = HouseBossSchedule.None;

    /// <summary>The boss card shows a boss other than the one coming.</summary>
    [ObservableProperty] public partial bool OtherBossSelected { get; private set; }

    /// <summary>"7" (days left), "!" when due, "?" when unknown.</summary>
    [ObservableProperty] public partial string CountdownNumber { get; private set; } = "";

    [ObservableProperty] public partial string CountdownUnit { get; private set; } = "";

    /// <summary>How close the boss is, for the warning card's look: None (no boss announced), Coming (more than 3 days), Soon (1–3 days), Due (the counter is at 0).</summary>
    [ObservableProperty] public partial string Urgency { get; private set; } = "None";

    /// <summary>The warning card's colour for <see cref="Urgency"/>: amber while there is time, red when it is close.</summary>
    public string UrgencyColor => Urgency switch { "Coming" => "#F0A030", "Soon" or "Due" => "#E8454A", _ => "#808080" };

    /// <summary>The same colour, faint, for the card's background.</summary>
    public string UrgencyTint => Urgency switch { "Coming" => "#26F0A030", "Soon" or "Due" => "#30E8454A", _ => "#00000000" };

    /// <summary>The warning strip's text, e.g. "WARNING · A HOUSE BOSS IS COMING".</summary>
    public string UrgencyHeader => Urgency switch
    {
        "Coming" => "WARNING  ·  A HOUSE BOSS IS COMING",
        "Soon" => Schedule.DaysLeft == 1 ? "DANGER  ·  THE HOUSE BOSS ARRIVES TOMORROW" : "DANGER  ·  THE HOUSE BOSS IS ALMOST HERE",
        "Due" => "ALERT  ·  THE HOUSE BOSS IS HERE",
        _ => "HOUSE BOSS  ·  ALL QUIET",
    };

    partial void OnScheduleChanged(HouseBossSchedule value)
    {
        OnPropertyChanged(nameof(UrgencyHeader));
        OnPropertyChanged(nameof(BossTabText));
    }

    partial void OnUrgencyChanged(string value)
    {
        OnPropertyChanged(nameof(BossWarning));
        OnPropertyChanged(nameof(BossTabText));
        OnPropertyChanged(nameof(UrgencyColor));
        OnPropertyChanged(nameof(UrgencyTint));
        OnPropertyChanged(nameof(UrgencyHeader));
    }

    [ObservableProperty] public partial string ScheduleTitle { get; private set; } = "";

    [ObservableProperty] public partial string ScheduleText { get; private set; } = "";

    /// <summary>Preparation tips for the coming boss.</summary>
    public ObservableCollection<PairReason> BossTips { get; } = [];

    /// <summary>Shows the coming boss in the boss card.</summary>
    [RelayCommand]
    private void ShowComingBoss()
    {
        if (Schedule.Boss is { } b)
        {
            SelectedBoss = b;
        }
    }

    // The save and boss the boss card was last switched to automatically: a reload of the same save keeps the user's pick.
    private string? _autoPicked;

    /// <summary>The best retired cats against <see cref="SelectedBoss"/>.</summary>
    public ObservableCollection<HouseDefenderRow> BossDefenders { get; } = [];

    /// <summary>The next best retired cats against <see cref="SelectedBoss"/>.</summary>
    public ObservableCollection<HouseDefenderRow> BossReserves { get; } = [];

    [ObservableProperty] public partial string BossSummary { get; private set; } = "";

    /// <summary>What the chosen boss is and does (shown when the warning card does not already).</summary>
    [ObservableProperty] public partial string BossDescription { get; private set; } = "";

    /// <summary>What the chosen boss does and what helps against it (wiki), one line each.</summary>
    public ObservableCollection<PairReason> BossCounters { get; } = [];

    /// <summary>House Boss: weigh abilities and the class mix (true) or stats alone.</summary>
    [ObservableProperty] public partial bool WeighAbilities { get; set; }

    partial void OnWeighAbilitiesChanged(bool value)
    {
        _settings.Update(s => s with { HouseWeighAbilities = value });
        Compute();
    }

    partial void OnSizeChanged(int value)
    {
        _settings.Update(s => s with { TeamSize = value });
        Compute();
    }

    partial void OnLeaveBreedersChanged(bool value)
    {
        _settings.Update(s => s with { TeamKeepBestPairs = value });
        Compute();
    }

    [RelayCommand]
    /// <summary>Opens Cat Details for a team member or a House Boss defender (both cards share one template).</summary>
    private void OpenDetails(object? row)
    {
        switch (row)
        {
            case TeamMemberRow m:
                DetailsRequested?.Invoke(this, m.Id);
                break;
            case HouseDefenderRow d:
                DetailsRequested?.Invoke(this, d.Id);
                break;
            case RouteCatRow r:
                DetailsRequested?.Invoke(this, r.Id);
                break;
        }
    }

    /// <summary>Opens a tab (the House Boss alert's button).</summary>
    [RelayCommand]
    private void OpenTab(string? tab)
    {
        if (tab is "Adventure" or "PathGuide" or "HouseBoss")
        {
            SelectedTab = tab;
        }
    }

    [RelayCommand]
    private void BasicClasses() => SetClasses(c => !c.Advanced);

    [RelayCommand]
    private void AllClasses() => SetClasses(_ => true);

    private void SetClasses(Func<TeamClassChoice, bool> on)
    {
        _loading = true;
        foreach (var c in Classes)
        {
            c.IsChecked = on(c);
        }

        _loading = false;
        ClassesChanged();
    }

    private void Load()
    {
        _loading = true;
        Classes.Clear();
        if (_colony.Colony is { } colony)
        {
            var saved = _settings.Current.TeamClasses?.ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var c in colony.Catalog.Classes.Where(c => !ClassAdvisor.IsCollarless(c.Id)).OrderBy(c => c.Advanced).ThenBy(c => c.Name, StringComparer.CurrentCulture))
            {
                Classes.Add(new TeamClassChoice(c.Id, c.Name, c.Advanced, saved?.Contains(c.Id) ?? !c.Advanced, ClassesChanged));
            }

            if (!Difficulties.SequenceEqual(colony.Catalog.Difficulties))
            {
                Difficulties.Clear();
                foreach (var d in colony.Catalog.Difficulties)
                {
                    Difficulties.Add(d);
                }
            }

            SelectedDifficulty = Difficulties.FirstOrDefault(d => d.Level == _settings.Current.TeamDifficulty) ?? Difficulties.FirstOrDefault();
            _keepHome = BreedingAdvisor.KeepHome(colony, _colony.Kinship, _colony.IsFavorite, AdviceGoal.Of(_settings.Current, colony.Catalog));
            _breeders = KeepOrGiveAdvisor.Breeders(colony, _colony.Kinship, _colony.IsFavorite, _settings.Current.CatsToKeep, AdviceGoal.Of(_settings.Current, colony.Catalog));
            PathGuide.Update(colony, TeamOptionsNow, compute: false);
            Schedule = HouseBossSchedule.Read(colony.Snapshot);
            RebuildBossChoices();
            var key = Schedule.Boss is { } coming ? colony.Snapshot.File.Path + "|" + coming.Id + "|" + Schedule.DaysLeft : null;
            if (key is not null && key != _autoPicked)
            {
                _autoPicked = key;
                SelectedBoss = Schedule.Boss;
            }
        }
        else
        {
            _breeders = _keepHome = new HashSet<CatId>();
            Schedule = HouseBossSchedule.None;
            PathGuide.Update(null, TeamOptionsNow, compute: false);
            RebuildBossChoices();
        }

        _loading = false;
        Compute();
    }

    private void ClassesChanged()
    {
        if (_loading)
        {
            return;
        }

        _settings.Update(s => s with { TeamClasses = [.. Classes.Where(c => c.IsChecked).Select(c => c.Id)] });
        Compute();
    }

    private void Compute()
    {
        if (_loading)
        {
            return;
        }

        Teams.Clear();
        BossDefenders.Clear();
        BossReserves.Clear();
        BossCounters.Clear();
        BossTips.Clear();
        if (_colony.Colony is not { } colony)
        {
            Urgency = "None";
            ScheduleTitle = "";
            ScheduleText = "";
            CountdownNumber = "";
            CountdownUnit = "";
            OtherBossSelected = false;
            ComingBossSelected = false;
            BossDescription = "";
            TeamTitle = "";
            TeamStatus = "";
            Summary = "";
            BossSummary = "";
            return;
        }

        var options = TeamOptionsNow();
        var result = AdventureGuide.Suggest(colony, options);
        PathGuide.Refresh();
        Summary = AdventureGuide.Summary(result, options);
        for (var i = 0; i < result.Teams.Count; i++)
        {
            var (t, answers, warnings) = result.Teams[i];
            Teams.Add(new TeamCard(i == 0 ? "Suggested adventure team" : Inv($"Alternative adventure team {i}"),
                AdventureGuide.Explain(t),
                [.. t.Members.Select(m => new TeamMemberRow(m.Cat.Id, m.Cat.Name, m.Class.Id, m.Class.Name,
                    m.Total.ToString("0.00", CultureInfo.CurrentCulture), Inv($"#{m.Rank} of {m.Candidates} for {m.Class.Name}"), m.Explain(), m.Notes) { Sex = m.Cat.Record.Sex })], answers, warnings));
        }

        var forSelected = ComputeBoss(colony);
        ComputeSchedule(colony, forSelected);
    }

    /// <summary>
    /// Fills the House Boss team card: the best retired cats against the chosen boss (HouseDefence with a
    /// HouseBossProfile; "Any boss" weighs no counters), and how that choice relates to the coming boss.
    /// </summary>
    private HouseDefenceResult? ComputeBoss(Core.Colony.ColonyModel colony)
    {
        var coming = Schedule.Boss;
        if (SelectedBoss is not { } boss)
        {
            BossSummary = "";
            BossDescription = "";
            TeamTitle = "";
            TeamStatus = "";
            return null;
        }

        var any = HouseBosses.IsAny(boss);
        ComingBossSelected = coming is not null && coming.Id == boss.Id;
        OtherBossSelected = coming is not null && !ComingBossSelected;
        BossChosen = !any;
        ShowBossDetails = !any && !ComingBossSelected;
        BackToComingText = coming is null ? "" : "Back to " + coming.Name;
        WarningPointer = coming is null ? ""
            : ComingBossSelected ? "↓  The cats to send against " + coming.Name + " are in the card below."
            : "↓  The card below shows " + (any ? "no particular boss" : boss.Name) + ". Press “Back to " + coming.Name + "” there for the cats to send against this boss.";
        TeamTitle = any ? "Who to send: the strongest retired cats" : "Who to send against " + boss.Name;
        TeamStatus = ComingBossSelected
            ? Inv($"This is the boss that is coming ({Schedule.When}). These are the cats to send.")
            : coming is not null
                ? Inv($"You are looking at {(any ? "no particular boss" : boss.Name)}. The boss that is coming is {coming.Name} ({Schedule.When}).")
                : "No boss is announced in your save: pick the one you will fight, or Any boss.";
        BossDescription = HouseBossGuide.Description(boss);

        foreach (var c in HouseBossGuide.Counters(boss))
        {
            BossCounters.Add(c);
        }

        var r = HouseDefence.Suggest(colony, _breeders, HouseWeights, boss);
        foreach (var d in r.Defenders)
        {
            BossDefenders.Add(DefenderRow(d));
        }

        foreach (var d in r.Reserves)
        {
            BossReserves.Add(DefenderRow(d));
        }

        BossSummary = HouseBossGuide.Summary(r, boss, WeighAbilities);
        return r;
    }

    /// <summary>The team settings as they are now (shared by the adventure team and the Path Guide).</summary>
    private TeamOptions TeamOptionsNow() => new(Classes.Where(c => c.IsChecked).Select(c => c.Id).ToHashSet(StringComparer.OrdinalIgnoreCase), Size, 2,
        LeaveBreeders ? _keepHome : null, _breeders, TeamAbilityWeights.Default with { WeighAbilities = TeamWeighAbilities })
    {
        Difficulty = SelectedDifficulty,
    };

    private HouseDefenceWeights HouseWeights => HouseDefenceWeights.Default with { WeighAbilities = WeighAbilities };

    /// <summary>The coming boss from the save: countdown, headline and preparation tips (HouseBossSchedule, HouseBossTips).</summary>
    private void ComputeSchedule(Core.Colony.ColonyModel colony, HouseDefenceResult? forSelected)
    {
        var s = Schedule;
        ScheduleTitle = HouseBossGuide.Title(s);
        ScheduleText = HouseBossGuide.Text(s);
        if (!s.Announced)
        {
            Urgency = "None";
            CountdownNumber = "–";
            CountdownUnit = "no boss";
            return;
        }

        Urgency = s.DaysLeft switch { <= 0 => "Due", <= 3 => "Soon", _ => "Coming" };
        CountdownNumber = s.DaysLeft switch { null => "?", <= 0 => "!", var d => d.Value.ToString(CultureInfo.CurrentCulture) };
        CountdownUnit = s.DaysLeft switch { null => "days left", <= 0 => "due now", 1 => "day left", _ => "days left" };
        var team = s.Boss is null ? null : !OtherBossSelected ? forSelected : HouseDefence.Suggest(colony, _breeders, HouseWeights, s.Boss);
        foreach (var t in HouseBossGuide.Tips(s, team))
        {
            BossTips.Add(t);
        }
    }

    private static HouseDefenderRow DefenderRow(HouseDefender d) =>
        new(d.Cat.Id, d.Cat.Name, d.Class?.Id ?? d.Cat.Record.Collar, d.Class?.Name ?? "Collarless",
            d.Score.ToString("0.#", CultureInfo.CurrentCulture), Inv($"#{d.Rank} of the retired cats, level {d.Cat.Record.Level}"), d.Explain(), d.Notes) { Sex = d.Cat.Record.Sex };

    private static string Inv(FormattableString s) => s.ToString(CultureInfo.CurrentCulture);
}

/// <summary>One entry of the House Boss team card's boss list.</summary>
/// <param name="Note">Shown after the name: "COMING · in 7 days (around day 41)" for the coming boss, else the act.</param>
public sealed record BossChoice(HouseBossProfile Profile, string Label, string Note)
{
    public bool IsComing { get; init; }

    public IReadOnlyList<string> Portraits => Profile.Portraits;
}
