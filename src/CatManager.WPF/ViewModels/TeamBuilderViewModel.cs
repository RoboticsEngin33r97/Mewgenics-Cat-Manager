using System.Collections.ObjectModel;
using System.Globalization;
using CatManager.Analytics;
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
public sealed record TeamCard(string Title, string Summary, IReadOnlyList<TeamMemberRow> Members);

/// <summary>
/// Team Builder: the team for the next adventure and the class each cat should take, from the collarless cats in the
/// house. Which classes are unlocked is not read from the save: the player ticks them (remembered).
/// </summary>
public sealed partial class TeamBuilderViewModel : ObservableObject
{
    private readonly ColonyService _colony;
    private readonly SettingsService _settings;
    private IReadOnlySet<CatId> _breeders = new HashSet<CatId>();
    private bool _loading;

    public TeamBuilderViewModel(ColonyService colony, SettingsService settings)
    {
        _colony = colony;
        _settings = settings;
        Size = Math.Clamp(settings.Current.TeamSize, 1, TeamPlanner.MaxTeamSize);
        LeaveBreeders = settings.Current.TeamLeaveBreeders;
        TeamWeighAbilities = settings.Current.TeamWeighAbilities;
        WeighAbilities = settings.Current.HouseWeighAbilities;
        _colony.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ColonyService.Colony))
            {
                Load();
            }
        };
        _colony.MetadataChanged += (_, _) => Load();
        Load();
    }

    public event EventHandler<CatId>? DetailsRequested;

    public IReadOnlyList<int> Sizes { get; } = [1, 2, 3, 4];
    public ObservableCollection<TeamClassChoice> Classes { get; } = [];
    public ObservableCollection<TeamCard> Teams { get; } = [];

    /// <summary>The four strongest retired cats for a House Boss fight.</summary>
    public ObservableCollection<HouseDefenderRow> Defenders { get; } = [];

    /// <summary>The next strongest retired cats.</summary>
    public ObservableCollection<HouseDefenderRow> Reserves { get; } = [];

    [ObservableProperty] public partial int Size { get; set; }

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

    [ObservableProperty] public partial string HouseSummary { get; private set; } = "";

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
        _settings.Update(s => s with { TeamLeaveBreeders = value });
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

            _breeders = KeepOrGiveAdvisor.Advise(colony, _colony.Kinship, _colony.IsFavorite).Cats
                .Where(a => a.Verdict == KeepVerdict.Keep).Select(a => a.Cat.Id).ToHashSet();
        }
        else
        {
            _breeders = new HashSet<CatId>();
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
        Defenders.Clear();
        Reserves.Clear();
        if (_colony.Colony is not { } colony)
        {
            Summary = "";
            HouseSummary = "";
            return;
        }

        var chosen = Classes.Where(c => c.IsChecked).Select(c => c.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var result = TeamPlanner.Suggest(colony, new TeamOptions(chosen, Size, 2, LeaveBreeders ? _breeders : null, _breeders,
            TeamAbilityWeights.Default with { WeighAbilities = TeamWeighAbilities }));
        var can = result.Candidates.Count + result.LeftHome;
        var summary = Inv($"{can} cat{(can == 1 ? "" : "s")} can take a class now (collarless, in the house, not retired)");
        summary += result.LeftHome > 0 ? Inv($", {result.LeftHome} left home as breeders.") : ".";
        if (chosen.Count == 0)
        {
            summary += " Tick the classes you have unlocked.";
        }
        else if (result.Teams.Count > 0 && result.Teams[0] is { } best && best.Members.Count < Size)
        {
            summary += Inv($" A team of {Size} needs {Size} cats and {Size} classes; this one has {best.Members.Count}.");
        }

        Summary = summary;
        for (var i = 0; i < result.Teams.Count; i++)
        {
            var t = result.Teams[i];
            Teams.Add(new TeamCard(i == 0 ? "Suggested team" : Inv($"Alternative {i}"),
                Inv($"Class score {t.Score:0.00} in all, {t.Mean:0.00} per cat"),
                [.. t.Members.Select(m => new TeamMemberRow(m.Cat.Id, m.Cat.Name, m.Class.Id, m.Class.Name,
                    m.Total.ToString("0.00", CultureInfo.CurrentCulture), Inv($"#{m.Rank} of {m.Candidates} for {m.Class.Name}"), m.Explain(), m.Notes) { Sex = m.Cat.Record.Sex })]));
        }

        ComputeHouseDefence(colony);
    }

    /// <summary>Fills the House Boss suggestion: the strongest retired cats in the house (HouseDefence).</summary>
    private void ComputeHouseDefence(Core.Colony.ColonyModel colony)
    {
        var house = HouseDefence.Suggest(colony, _breeders, HouseDefenceWeights.Default with { WeighAbilities = WeighAbilities });
        foreach (var d in house.Defenders)
        {
            Defenders.Add(DefenderRow(d));
        }

        foreach (var d in house.Reserves)
        {
            Reserves.Add(DefenderRow(d));
        }

        HouseSummary = house.Candidates switch
        {
            0 => "No retired cats in the house. A cat retires when it comes back from an adventure.",
            < HouseDefence.PartySize => Inv($"Only {house.Candidates} retired cat{(house.Candidates == 1 ? "" : "s")} in the house; the fight is meant for four."),
            _ => Inv($"{house.Candidates} retired cats in the house. Team score {house.Score:0.#} for the four below."),
        };
        if (WeighAbilities && house.Candidates > 0)
        {
            HouseSummary += house.Covered == TeamRole.None
                ? " Nobody covers front line, healer or ranged damage."
                : Inv($" Covers {HouseDefence.RoleNames(house.Covered)} (+{house.RoleBonus:0.#}).");
            if (house.Missing != TeamRole.None)
            {
                HouseSummary += $" No {HouseDefence.RoleNames(house.Missing)} among the retired cats chosen.";
            }

            if (house.Score > house.StrongestFourScore + 1e-9)
            {
                HouseSummary += Inv($" The class mix beats simply the four highest scores ({house.StrongestFourScore:0.#}).");
            }
        }
    }

    private static HouseDefenderRow DefenderRow(HouseDefender d) =>
        new(d.Cat.Id, d.Cat.Name, d.Class?.Id ?? d.Cat.Record.Collar, d.Class?.Name ?? "Collarless",
            d.Score.ToString("0.#", CultureInfo.CurrentCulture), Inv($"#{d.Rank} of the retired cats, level {d.Cat.Record.Level}"), d.Explain(), d.Notes) { Sex = d.Cat.Record.Sex };

    private static string Inv(FormattableString s) => s.ToString(CultureInfo.CurrentCulture);
}
