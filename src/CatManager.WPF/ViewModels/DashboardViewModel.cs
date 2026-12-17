using CatManager.Core.Colony;
using CatManager.Core.Save;
using CatManager.WPF.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CatManager.WPF.ViewModels;

public sealed record CountItem(string Label, string Value);

/// <summary>Overview of the loaded save. Full colony statistics are on the Colony Statistics page.</summary>
public sealed partial class DashboardViewModel : ObservableObject
{
    private readonly ColonyService _colony;

    public DashboardViewModel(ColonyService colony)
    {
        _colony = colony;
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
    public partial IReadOnlyList<ParseIssue> Issues { get; private set; } = [];

    [ObservableProperty]
    public partial bool HasColony { get; private set; }

    [ObservableProperty]
    public partial string GameDataStatus { get; private set; } = "";

    private void Refresh()
    {
        var c = _colony.Colony;
        HasColony = c is not null;
        if (c is null)
        {
            Counts = [];
            Issues = [];
            return;
        }

        var cats = c.Cats.Values.ToList();
        string Count(CatStatus s) => cats.Count(x => x.Whereabouts.Status == s).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var gens = cats.Where(x => x.Generation is not null).Select(x => x.Generation!.Value).ToList();
        Counts =
        [
            new("Day", c.Snapshot.CurrentDay?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "unknown"),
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
        Issues = c.Snapshot.Issues;
        GameDataStatus = c.Catalog.IsAvailable
            ? $"Game names and descriptions loaded from your installation ({c.Catalog.Language})."
            : c.Catalog.UnavailableReason ?? "Game data unavailable.";
    }
}
