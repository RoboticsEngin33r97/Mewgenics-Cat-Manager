using CatManager.Core.Colony;
using CatManager.Core.Save;
using CatManager.WPF.Services;
using CatManager.Analytics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CatManager.WPF.ViewModels;

public sealed record CountItem(string Label, string Value);

/// <summary>Overview of the loaded save. Full colony statistics are on the Colony Statistics page.</summary>
public sealed partial class DashboardViewModel : ObservableObject
{
    private readonly ColonyService _colony;
    private readonly SettingsService _settings;
    private readonly Random _rng = new();
    private bool _humorOn;

    public DashboardViewModel(ColonyService colony, SettingsService settings)
    {
        _colony = colony;
        _settings = settings;
        _humorOn = _settings.Current.Humor;
        _settings.Changed += (_, _) =>
        {
            if (_settings.Current.Humor != _humorOn)
            {
                _humorOn = _settings.Current.Humor;
                RefreshHumor();
            }
        };
        _colony.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ColonyService.Colony))
            {
                Refresh();
            }
        };
        Refresh();
    }

    [ObservableProperty]
    public partial IReadOnlyList<CountItem> Counts { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<ParseIssueGroup> Issues { get; private set; } = [];

    [ObservableProperty]
    public partial bool HasColony { get; private set; }

    [ObservableProperty]
    public partial string GameDataStatus { get; private set; } = "";

    /// <summary>A tip of an NPC of the game; null when humour is off or the game data has none.</summary>
    [ObservableProperty]
    public partial HumorLine? Tip { get; private set; }

    /// <summary>The app's own comment on the colony; null when humour is off.</summary>
    [ObservableProperty]
    public partial string? Joke { get; private set; }

    [RelayCommand]
    private void NextTip() => RefreshHumor();

    private void RefreshHumor()
    {
        var c = _colony.Colony;
        if (c is null || !_settings.Current.Humor)
        {
            Tip = null;
            Joke = null;
            return;
        }

        Tip = ColonyHumor.Tip(c.Catalog, _rng);
        var jokes = ColonyHumor.ColonyJokes([.. c.Cats.Values]);
        Joke = jokes.Count == 0 ? null : jokes[_rng.Next(jokes.Count)];
    }

    private void Refresh()
    {
        var c = _colony.Colony;
        HasColony = c is not null;
        if (c is null)
        {
            Counts = [];
            Issues = [];
            RefreshHumor();
            return;
        }

        var cats = c.Cats.Values.ToList();
        string Count(CatStatus s) => cats.Count(x => x.Whereabouts.Status == s).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var gens = cats.Where(x => x.Generation is not null).Select(x => x.Generation!.Value).ToList();
        Counts =
        [
            new("Day", c.Snapshot.CurrentDay?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "unknown"),
            new("Next house boss", NextBoss(CatManager.Analytics.HouseBossSchedule.Read(c.Snapshot))),
            new("Cats in save", cats.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            new("In house", Count(CatStatus.InHouse)),
            new("On adventure", Count(CatStatus.OnAdventure)),
            new("Dead", Count(CatStatus.Dead)),
            new("Departed", Count(CatStatus.Departed)),
            new("Whereabouts unknown", Count(CatStatus.Unknown)),
            new("Generations", gens.Count == 0 ? "unknown" : $"0 – {gens.Max()}"),
            new("Highest inbreeding", cats.Count == 0 ? "–" : Formatting.Percent(cats.Max(x => x.CoefficientOfInbreeding))),
            new("Cats with disorders", cats.Count(x => x.Disorders.Count > 0).ToString(System.Globalization.CultureInfo.InvariantCulture)),
            new("Game version", c.Snapshot.Version.GameVersionString ?? "unknown"),
            new("Save format supported", c.Snapshot.Version.IsSupported ? "Yes" : "No – some data may be missing"),
        ];
        RefreshHumor();
        Issues = ParseIssueGroup.Of(c.Snapshot.Issues);
        GameDataStatus = c.Catalog.IsAvailable
            ? $"Game names and descriptions loaded from your installation ({c.Catalog.Language})."
            : c.Catalog.UnavailableReason ?? "Game data unavailable.";
    }

    /// <summary>"Guillotina: 7 days" or "none announced": the save's next_house_boss and house_boss_countdown (see Team Builder).</summary>
    private static string NextBoss(CatManager.Analytics.HouseBossSchedule s) =>
        !s.Announced ? "none announced" : (s.Boss?.Name ?? s.NextId) + s.DaysLeft switch
        {
            null => "",
            <= 0 => ": now",
            1 => ": 1 day",
            var d => ": " + d.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) + " days",
        };
}
