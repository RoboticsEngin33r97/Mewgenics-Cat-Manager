using System.Collections.ObjectModel;
using System.Globalization;
using CatManager.Breeding.Genetics;
using CatManager.Core.Models;
using CatManager.WPF.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CatManager.WPF.ViewModels;

/// <summary>One cat's inbreeding: our recomputation next to the game's stored value, with how much pedigree backs it.</summary>
public sealed record InbreedingRow(
    CatId Id,
    string Name,
    string Status,
    CatStatus StatusKind,
    int? Generation,
    double? Wright,
    double Game,
    string Risk,
    string Confidence,
    int Depth,
    int CompleteDepth,
    int FounderLines,
    int UnknownLines,
    int Ancestors,
    int Descendants)
{
    public string WrightText => Wright is { } w ? Formatting.Percent(w) : "unknown";
    public string GameText => Formatting.Percent(Game);
    public bool Matches => Wright is { } w && Math.Abs(w - Game) < 1e-9;
    public string MatchText => Wright is null ? "–" : Matches ? "✓" : "✗";
}

/// <summary>
/// Inbreeding of every cat, recomputed with Wright's method and checked against the values the game stored
/// (per cat, per pedigree entry and per parent pair). Colony-wide diversity statistics are on the Colony Statistics page.
/// </summary>
public sealed partial class GeneticAnalysisViewModel : ObservableObject
{
    private readonly ColonyService _colony;

    public GeneticAnalysisViewModel(ColonyService colony)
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

    /// <summary>Double-click on a row: show the cat's family tree.</summary>
    public event EventHandler<CatId>? TreeRequested;

    public ObservableCollection<InbreedingRow> Rows { get; } = [];
    public ObservableCollection<KeyValueRow> Summary { get; } = [];

    [ObservableProperty] public partial string ValidationText { get; private set; } = "";
    [ObservableProperty] public partial bool ValidationOk { get; private set; }
    [ObservableProperty] public partial InbreedingRow? Selected { get; set; }

    [RelayCommand]
    private void ShowTree(InbreedingRow? row)
    {
        if ((row ?? Selected) is { } r)
        {
            TreeRequested?.Invoke(this, r.Id);
        }
    }

    private void Refresh()
    {
        Rows.Clear();
        Summary.Clear();
        var colony = _colony.Colony;
        var kin = _colony.Kinship;
        if (colony is null || kin is null)
        {
            ValidationText = "No save loaded.";
            ValidationOk = false;
            return;
        }

        foreach (var c in colony.Cats.Values.OrderByDescending(c => kin.InbreedingOf(c.Id) ?? -1).ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            var comp = PedigreeCompleteness.Of(kin, c.Id);
            var w = kin.InbreedingOf(c.Id);
            Rows.Add(new InbreedingRow(
                c.Id, c.Name, Formatting.Status(c.Whereabouts), c.Whereabouts.Status, c.Generation, w, c.CoefficientOfInbreeding,
                w is { } v ? InbreedingRiskScale.Label(InbreedingRiskScale.Of(v)) : "unknown",
                comp.Confidence switch
                {
                    PedigreeConfidence.Complete => "Complete",
                    PedigreeConfidence.Partial => "Partial",
                    _ => "No entry",
                },
                comp.Depth, comp.CompleteDepth, comp.FounderLines, comp.UnknownLines,
                colony.Graph.AncestorsOf(c.Id).Count, colony.Graph.DescendantsOf(c.Id).Count));
        }

        var v2 = kin.Validate(colony.Cats.Values.Select(c => c.Record));
        ValidationOk = v2.AllMatch && kin.Issues.Count == 0;
        ValidationText = v2.AllMatch
            ? $"All {v2.Compared} stored values match: {v2.CatRecords} cats, {v2.PedigreeEntries} pedigree entries and {v2.PairMemos} parent pairs the game had already scored."
            : $"{v2.Mismatches.Count} of {v2.Compared} stored values differ from the recomputation. The save may come from a game version with other rules; the game's own values are shown next to ours.";
        if (kin.Issues.Count > 0)
        {
            ValidationText += " " + string.Join(" ", kin.Issues);
        }

        var known = Rows.Where(r => r.Wright is not null).ToList();
        string Inv(double d) => d.ToString("0.##", CultureInfo.InvariantCulture);
        Summary.Add(new("Cats", Rows.Count.ToString(CultureInfo.InvariantCulture)));
        Summary.Add(new("Inbred (COI > 0)", known.Count(r => r.Wright > 0).ToString(CultureInfo.InvariantCulture)));
        Summary.Add(new("Average COI", known.Count == 0 ? "–" : Formatting.Percent(known.Average(r => r.Wright!.Value))));
        Summary.Add(new("Highest COI", known.Count == 0 ? "–" : Formatting.Percent(known.Max(r => r.Wright!.Value))));
        Summary.Add(new("Complete pedigrees", $"{Rows.Count(r => r.Confidence == "Complete")} of {Rows.Count}"));
        Summary.Add(new("Deepest pedigree", Rows.Count == 0 ? "–" : Inv(Rows.Max(r => r.Depth)) + " generation(s)"));
    }
}
